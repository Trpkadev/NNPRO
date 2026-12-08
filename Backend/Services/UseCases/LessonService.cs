using Backend.Data;
using Backend.Exceptions;
using Backend.Extensions;
using Backend.Logging;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;
using Backend.Services.Collaborators.Interfaces;
using Backend.Services.UseCases.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Backend.Services.UseCases;

public sealed class LessonService(AppDbContext db, ICurrentUser currentUser, IPaginationPolicy paginationPolicy, ILogger<LessonService> logger, TimeProvider timeProvider, ICourseAuthorization courseAuthorization) : ILessonService {
    public async Task<LessonResponseDto> GetByIdAsync(uint id, CancellationToken ct)
    {
        var data = await db.Lessons.AsNoTracking()
                       .Where(lesson => lesson.Id == id)
                       .Select(lesson => new {
                           lesson.Id,
                           lesson.Title,
                           lesson.Content,
                           lesson.VideoId,
                           lesson.Order,
                           lesson.SectionId,
                           SectionTitle = lesson.Section.Title,
                           lesson.Section.CourseId,
                           CourseTitle = lesson.Section.Course.Title
                       })
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorLessonNotFound);

        await courseAuthorization.EnsureCanAccessAsync(data.CourseId, ct);

        var attachments = await db.Lessons.AsNoTracking()
            .Where(lesson => lesson.Id == id)
            .SelectMany(lesson => lesson.Attachments)
            .OrderBy(file => file.Id)
            .Select(file => new AttachmentResponseDto(file.Id, file.FileName, file.ContentType, file.SizeBytes, id))
            .ToArrayAsync(ct);

        var progress = await db.StudentLessonProgresses.AsNoTracking()
            .Where(candidate => candidate.StudentId == currentUser.Id && candidate.LessonId == id)
            .Select(candidate => new { candidate.IsCompleted, candidate.CompletedAtUtc })
            .FirstOrDefaultAsync(ct);

        var orderedCourseLessons = await db.Lessons.AsNoTracking()
            .Where(lesson => lesson.Section.CourseId == data.CourseId)
            .OrderBy(lesson => lesson.Section.Order)
            .ThenBy(lesson => lesson.Section.Id)
            .ThenBy(lesson => lesson.Order)
            .ThenBy(lesson => lesson.Id)
            .Select(lesson => new LessonNeighborDto(lesson.Id, lesson.Title, lesson.SectionId))
            .ToListAsync(ct);

        int currentIndex = orderedCourseLessons.FindIndex(lesson => lesson.Id == id);
        var previousLesson = currentIndex > 0 ? orderedCourseLessons[currentIndex - 1] : null;
        var nextLesson = currentIndex >= 0 && currentIndex < orderedCourseLessons.Count - 1 ? orderedCourseLessons[currentIndex + 1] : null;

        return new LessonResponseDto(
            data.Id,
            data.Title,
            data.Content,
            data.VideoId,
            data.Order,
            data.SectionId,
            data.SectionTitle,
            data.CourseId,
            data.CourseTitle,
            progress?.IsCompleted ?? false,
            progress?.CompletedAtUtc,
            attachments,
            previousLesson,
            nextLesson);
    }

    public async Task<(AttachmentResponseDto[] Attachments, Metadata Metadata)> GetAttachmentsAsync(uint lessonId, RequestQuery request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanAccessLessonAsync(lessonId, ct);

        var (rawAttachments, metadata) = await db.Lessons.AsNoTracking()
            .Where(lesson => lesson.Id == lessonId)
            .SelectMany(lesson => lesson.Attachments)
            .Select(file => new {
                file.Id,
                file.FileName,
                file.ContentType,
                file.SizeBytes,
                LessonId = lessonId
            })
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        AttachmentResponseDto[] attachments = [.. rawAttachments.Select(attachment => new AttachmentResponseDto(attachment.Id, attachment.FileName, attachment.ContentType, attachment.SizeBytes, attachment.LessonId))];
        return (attachments, new Metadata(metadata, request));
    }

    public async Task<uint> CreateAsync(CreateLessonRequestDto request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageSectionAsync(request.SectionId, ct);

        if (request.VideoId is {} videoId)
            await EnsureValidVideoFileAsync(videoId, ct);

        Lesson lesson = new() {
            Title = request.Title,
            Content = request.Content,
            VideoId = request.VideoId,
            Order = request.Order,
            SectionId = request.SectionId
        };
        db.Lessons.Add(lesson);
        await db.SaveChangesAsync(ct);

        logger.LessonCreated(currentUser.Id, lesson.Id, lesson.SectionId);
        return lesson.Id;
    }

    public async Task UpdateAsync(uint lessonId, CreateLessonRequestDto request, CancellationToken ct)
    {
        var data = await db.Lessons.Where(candidate => candidate.Id == lessonId)
                       .Select(candidate => new {
                           Lesson = candidate,
                           candidate.Section.CourseId
                       })
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorLessonNotFound);

        await courseAuthorization.EnsureCanManageAsync(data.CourseId, ct);

        if (data.Lesson.SectionId != request.SectionId)
            await courseAuthorization.EnsureSectionBelongsToCourseAsync(request.SectionId, data.CourseId, ct);

        if (request.VideoId is {} videoId && request.VideoId != data.Lesson.VideoId)
            await EnsureValidVideoFileAsync(videoId, ct);

        data.Lesson.Title = request.Title;
        data.Lesson.Content = request.Content;
        data.Lesson.VideoId = request.VideoId;
        data.Lesson.Order = request.Order;
        data.Lesson.SectionId = request.SectionId;
        await db.SaveChangesAsync(ct);

        logger.LessonUpdated(currentUser.Id, data.Lesson.Id, data.Lesson.SectionId);
    }

    public async Task DeleteAsync(uint lessonId, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageLessonAsync(lessonId, ct);
        await db.Lessons.Where(lesson => lesson.Id == lessonId).ExecuteDeleteAsync(ct);

        logger.LessonDeleted(currentUser.Id, lessonId);
    }

    public async Task UpdateProgressAsync(uint lessonId, UpdateProgressDto request, CancellationToken ct)
    {
        var lessonInfo = await db.Lessons.AsNoTracking()
                             .Where(candidate => candidate.Id == lessonId)
                             .Select(candidate => new {
                                 IsEnrolled = db.Enrollments.Any(enrollment => enrollment.StudentId == currentUser.Id && enrollment.CourseId == candidate.Section.CourseId)
                             })
                             .FirstOrDefaultAsync(ct)
                         ?? throw ServiceException.NotFound(Resources.ErrorLessonNotFound);

        if (!lessonInfo.IsEnrolled)
            throw ServiceException.Forbidden(Resources.ErrorCourseEnrollmentRequiredForProgress);

        var progress = await db.StudentLessonProgresses.FirstOrDefaultAsync(candidate => candidate.StudentId == currentUser.Id && candidate.LessonId == lessonId, ct);
        DateTime? completedAtUtc = request.IsCompleted ? timeProvider.GetUtcNow().UtcDateTime : null;
        if (progress is null)
            db.StudentLessonProgresses.Add(new StudentLessonProgress {
                StudentId = currentUser.Id,
                LessonId = lessonId,
                IsCompleted = request.IsCompleted,
                CompletedAtUtc = completedAtUtc
            });
        else
        {
            progress.IsCompleted = request.IsCompleted;
            progress.CompletedAtUtc = completedAtUtc;
        }

        await db.SaveChangesAsync(ct);
        logger.LessonProgressUpdated(currentUser.Id, lessonId, request.IsCompleted);
    }

    public async Task<uint> AddAttachmentAsync(AttachmentRequestDto request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageLessonAsync(request.LessonId, ct);

        var state = await db.Lessons.AsNoTracking()
                        .Where(candidate => candidate.Id == request.LessonId)
                        .Select(candidate => new {
                            FileExists = db.StoredFiles.Any(file => file.Id == request.FileId),
                            AlreadyAttached = candidate.Attachments.Select(file => file.Id).Contains(request.FileId),
                            AttachmentsCount = candidate.Attachments.Count
                        })
                        .FirstOrDefaultAsync(ct)
                    ?? throw ServiceException.NotFound(Resources.ErrorLessonNotFound);

        if (!state.FileExists)
            throw ServiceException.NotFound(Resources.ErrorStoredFileNotFound);

        if (!state.AlreadyAttached)
        {
            if (state.AttachmentsCount >= Lesson.MaxAttachmentsCount)
                throw ServiceException.BadRequest(Resources.ErrorLessonMaxAttachmentsExceeded);

            var lesson = db.Lessons.Local.FirstOrDefault(candidate => candidate.Id == request.LessonId);
            if (lesson is null)
            {
                lesson = new Lesson { Id = request.LessonId };
                db.Attach(lesson);
            }

            var file = db.StoredFiles.Local.FirstOrDefault(candidate => candidate.Id == request.FileId);
            if (file is null)
            {
                file = new StoredFile { Id = request.FileId };
                db.Attach(file);
            }

            lesson.Attachments.Add(file);
            await db.SaveChangesAsync(ct);
        }

        logger.AttachmentAdded(currentUser.Id, request.FileId, request.LessonId);
        return request.FileId;
    }

    public async Task DeleteAttachmentAsync(uint lessonId, uint attachmentId, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageLessonAsync(lessonId, ct);

        var lesson = await db.Lessons.Include(candidate => candidate.Attachments.Where(file => file.Id == attachmentId))
                         .FirstOrDefaultAsync(candidate => candidate.Id == lessonId, ct)
                     ?? throw ServiceException.NotFound(Resources.ErrorLessonNotFound);

        var attachment = lesson.Attachments.FirstOrDefault() ?? throw ServiceException.NotFound(Resources.ErrorLessonAttachmentNotFound);

        lesson.Attachments.Remove(attachment);
        await db.SaveChangesAsync(ct);

        logger.AttachmentDeleted(currentUser.Id, attachmentId, lessonId);
    }

    private async Task EnsureValidVideoFileAsync(uint fileId, CancellationToken ct)
    {
        var file = await db.StoredFiles.AsNoTracking()
                       .Where(candidate => candidate.Id == fileId)
                       .Select(candidate => new { candidate.ContentType })
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorStoredFileNotFound);

        if (!file.ContentType.StartsWith("video/", StringComparison.OrdinalIgnoreCase))
            throw ServiceException.BadRequest(Resources.ErrorLessonVideoInvalidType);
    }
}