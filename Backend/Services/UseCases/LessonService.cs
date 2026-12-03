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

public class LessonService(AppDbContext db, ICurrentUser currentUser, IPaginationPolicy paginationPolicy, ILogger<LessonService> logger, TimeProvider timeProvider, ICourseAuthorization courseAuthorization) : ILessonService {
    public async Task<LessonResponseDto> GetByIdAsync(uint id, CancellationToken ct)
    {
        var data = await db.Lessons.AsNoTracking()
                       .Where(l => l.Id == id)
                       .Select(l => new {
                           l.Section.CourseId,
                           Dto = new LessonResponseDto(l.Id, l.Title, l.Content, l.VideoUrl, l.Order, l.SectionId)
                       })
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorLessonNotFound);

        await courseAuthorization.EnsureCanAccessAsync(data.CourseId, ct);
        return data.Dto;
    }

    public async Task<(AttachmentResponseDto[] Attachments, Metadata Metadata)> GetAttachmentsAsync(uint lessonId, RequestQuery request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanAccessLessonAsync(lessonId, ct);

        var (rawAttachments, metadata) = await db.LessonAttachments.AsNoTracking()
            .Where(attachment => attachment.LessonId == lessonId)
            .Select(attachment => new {
                attachment.Id,
                attachment.FileName,
                attachment.Url,
                attachment.ContentType,
                attachment.SizeBytes,
                attachment.LessonId
            })
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        AttachmentResponseDto[] attachments = [.. rawAttachments.Select(attachment => new AttachmentResponseDto(attachment.Id, attachment.FileName, attachment.Url, attachment.ContentType, attachment.SizeBytes, attachment.LessonId))];
        return (attachments, new Metadata(metadata, request));
    }

    public async Task<uint> CreateAsync(CreateLessonRequestDto request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageSectionAsync(request.SectionId, ct);

        Lesson lesson = new() {
            Title = request.Title,
            Content = request.Content,
            VideoUrl = request.VideoUrl,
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
        var lesson = await db.Lessons.Include(candidate => candidate.Section)
                         .FirstOrDefaultAsync(candidate => candidate.Id == lessonId, ct)
                     ?? throw ServiceException.NotFound(Resources.ErrorLessonNotFound);

        await courseAuthorization.EnsureCanManageAsync(lesson.Section.CourseId, ct);

        if (lesson.SectionId != request.SectionId)
            await courseAuthorization.EnsureSectionBelongsToCourseAsync(request.SectionId, lesson.Section.CourseId, ct);

        lesson.Title = request.Title;
        lesson.Content = request.Content;
        lesson.VideoUrl = request.VideoUrl;
        lesson.Order = request.Order;
        lesson.SectionId = request.SectionId;
        await db.SaveChangesAsync(ct);

        logger.LessonUpdated(currentUser.Id, lesson.Id, lesson.SectionId);
    }

    public async Task DeleteAsync(uint lessonId, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageLessonAsync(lessonId, ct);
        await db.Lessons.Where(lesson => lesson.Id == lessonId).ExecuteDeleteAsync(ct);

        logger.LessonDeleted(currentUser.Id, lessonId);
    }

    public async Task UpdateProgressAsync(uint lessonId, UpdateProgressDto request, CancellationToken ct)
    {
        var lesson = await db.Lessons.AsNoTracking()
                         .Where(candidate => candidate.Id == lessonId)
                         .Select(candidate => new { candidate.Id, candidate.Section.CourseId })
                         .FirstOrDefaultAsync(ct)
                     ?? throw ServiceException.NotFound(Resources.ErrorLessonNotFound);

        bool isEnrolled = await db.Enrollments.AsNoTracking()
            .AnyAsync(enrollment => enrollment.StudentId == currentUser.Id && enrollment.CourseId == lesson.CourseId, ct);
        if (!isEnrolled)
            throw ServiceException.Forbidden(Resources.ErrorCourseEnrollmentRequiredForProgress);

        var progress = await db.StudentLessonProgresses
            .FirstOrDefaultAsync(candidate => candidate.StudentId == currentUser.Id && candidate.LessonId == lessonId, ct);
        DateTime? completedAtUtc = request.IsCompleted ? timeProvider.GetUtcNow().UtcDateTime : null;
        if (progress is null)
        {
            db.StudentLessonProgresses.Add(new StudentLessonProgress {
                StudentId = currentUser.Id,
                LessonId = lessonId,
                IsCompleted = request.IsCompleted,
                CompletedAtUtc = completedAtUtc
            });
        }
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
        LessonAttachment attachment = new() {
            FileName = request.FileName,
            Url = request.Url,
            ContentType = request.ContentType,
            SizeBytes = request.SizeBytes,
            LessonId = request.LessonId
        };
        db.LessonAttachments.Add(attachment);
        await db.SaveChangesAsync(ct);

        logger.AttachmentAdded(currentUser.Id, attachment.Id, request.LessonId);
        return attachment.Id;
    }

    public async Task DeleteAttachmentAsync(uint lessonId, uint attachmentId, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageLessonAsync(lessonId, ct);
        int deleted = await db.LessonAttachments.Where(attachment => attachment.Id == attachmentId && attachment.LessonId == lessonId)
            .ExecuteDeleteAsync(ct);
        if (deleted == 0)
            throw ServiceException.NotFound(Resources.ErrorLessonAttachmentNotFound);

        logger.AttachmentDeleted(currentUser.Id, attachmentId, lessonId);
    }
}