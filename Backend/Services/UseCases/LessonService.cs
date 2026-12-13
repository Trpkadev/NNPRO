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
using Microsoft.EntityFrameworkCore.Storage;
using MySqlConnector;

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
                           SectionOrder = lesson.Section.Order,
                           SectionTitle = lesson.Section.Title,
                           lesson.Section.CourseId,
                           CourseTitle = lesson.Section.Course.Title
                       })
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorLessonNotFound);

        await courseAuthorization.EnsureCanAccessAsync(data.CourseId, ct);

        var attachments = await db.Lessons.AsNoTracking()
            .Where(lesson => lesson.Id == id)
            .SelectMany(lesson => lesson.Attachments.Where(file => file.DeletedAtUtc == null))
            .OrderBy(file => file.Id)
            .Select(file => new AttachmentResponseDto {
                Id = file.Id,
                FileName = file.FileName,
                ContentType = file.ContentType,
                SizeBytes = file.SizeBytes,
                LessonId = id
            })
            .ToArrayAsync(ct);

        var progress = await db.StudentLessonProgresses.AsNoTracking()
            .Where(candidate => candidate.StudentId == currentUser.Id && candidate.LessonId == id)
            .Select(candidate => new { candidate.IsCompleted, candidate.CompletedAtUtc })
            .FirstOrDefaultAsync(ct);

        var previousLesson = await db.Lessons.AsNoTracking()
            .Where(lesson => lesson.Section.CourseId == data.CourseId
                             && (lesson.Section.Order < data.SectionOrder
                                 || lesson.Section.Order == data.SectionOrder && lesson.SectionId < data.SectionId
                                 || lesson.SectionId == data.SectionId && (lesson.Order < data.Order || lesson.Order == data.Order && lesson.Id < data.Id)))
            .OrderByDescending(lesson => lesson.Section.Order)
            .ThenByDescending(lesson => lesson.SectionId)
            .ThenByDescending(lesson => lesson.Order)
            .ThenByDescending(lesson => lesson.Id)
            .Select(lesson => new LessonNeighborDto {
                Id = lesson.Id,
                Title = lesson.Title,
                SectionId = lesson.SectionId
            })
            .FirstOrDefaultAsync(ct);

        var nextLesson = await db.Lessons.AsNoTracking()
            .Where(lesson => lesson.Section.CourseId == data.CourseId
                             && (lesson.Section.Order > data.SectionOrder
                                 || lesson.Section.Order == data.SectionOrder && lesson.SectionId > data.SectionId
                                 || lesson.SectionId == data.SectionId && (lesson.Order > data.Order || lesson.Order == data.Order && lesson.Id > data.Id)))
            .OrderBy(lesson => lesson.Section.Order)
            .ThenBy(lesson => lesson.SectionId)
            .ThenBy(lesson => lesson.Order)
            .ThenBy(lesson => lesson.Id)
            .Select(lesson => new LessonNeighborDto {
                Id = lesson.Id,
                Title = lesson.Title,
                SectionId = lesson.SectionId
            })
            .FirstOrDefaultAsync(ct);

        return new LessonResponseDto {
            Id = data.Id,
            Title = data.Title,
            Content = data.Content,
            VideoId = data.VideoId,
            Order = data.Order,
            SectionId = data.SectionId,
            SectionTitle = data.SectionTitle,
            CourseId = data.CourseId,
            CourseTitle = data.CourseTitle,
            IsCompleted = progress?.IsCompleted ?? false,
            CompletedAtUtc = progress?.CompletedAtUtc,
            Attachments = attachments,
            PreviousLesson = previousLesson,
            NextLesson = nextLesson
        };
    }

    public async Task<(AttachmentResponseDto[] Attachments, Metadata Metadata)> GetAttachmentsAsync(uint lessonId, RequestQuery request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanAccessLessonAsync(lessonId, ct);

        var (attachments, metadata) = await db.Lessons.AsNoTracking()
            .Where(lesson => lesson.Id == lessonId)
            .SelectMany(lesson => lesson.Attachments.Where(file => file.DeletedAtUtc == null))
            .Select(file => new AttachmentResponseDto {
                Id = file.Id,
                FileName = file.FileName,
                ContentType = file.ContentType,
                SizeBytes = file.SizeBytes,
                LessonId = lessonId
            })
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        return (attachments, new Metadata(metadata, request));
    }

    public async Task<uint> CreateAsync(CreateLessonRequestDto request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageSectionAsync(request.SectionId, ct);

        if (request.VideoId is {} videoId)
            await EnsureAuthorizedVideoFileAsync(videoId, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        if (request.VideoId is {} attachedVideoId)
            await EnsureFileStillActiveAsync(attachedVideoId, transaction, ct);

        Lesson lesson = new() {
            Title = request.Title,
            Content = request.Content,
            VideoId = request.VideoId,
            Order = request.Order,
            SectionId = request.SectionId
        };
        db.Lessons.Add(lesson);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is MySqlException { Number: 1062 })
        {
            throw ServiceException.BadRequest(Resources.ErrorLessonOrderAlreadyExists);
        }

        await transaction.CommitAsync(ct);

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

        bool videoChanged = request.VideoId is {} newVideoId && newVideoId != data.Lesson.VideoId;
        if (videoChanged)
            await EnsureAuthorizedVideoFileAsync(request.VideoId!.Value, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (videoChanged)
            await EnsureFileStillActiveAsync(request.VideoId!.Value, transaction, ct);

        data.Lesson.Title = request.Title;
        data.Lesson.Content = request.Content;
        data.Lesson.VideoId = request.VideoId;
        data.Lesson.Order = request.Order;
        data.Lesson.SectionId = request.SectionId;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is MySqlException { Number: 1062 })
        {
            throw ServiceException.BadRequest(Resources.ErrorLessonOrderAlreadyExists);
        }

        await transaction.CommitAsync(ct);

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

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var progress = await db.StudentLessonProgresses.FirstOrDefaultAsync(candidate => candidate.StudentId == currentUser.Id && candidate.LessonId == lessonId, ct);
        if (progress is null)
        {
            db.StudentLessonProgresses.Add(new StudentLessonProgress {
                StudentId = currentUser.Id,
                LessonId = lessonId,
                IsCompleted = request.IsCompleted,
                CompletedAtUtc = request.IsCompleted ? nowUtc : null
            });

            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (ex.InnerException is MySqlException { Number: 1062 })
            {
                db.ChangeTracker.Clear();
                await db.StudentLessonProgresses
                    .Where(candidate => candidate.StudentId == currentUser.Id && candidate.LessonId == lessonId && candidate.IsCompleted != request.IsCompleted)
                    .ExecuteUpdateAsync(setters => setters
                            .SetProperty(candidate => candidate.IsCompleted, request.IsCompleted)
                            .SetProperty(candidate => candidate.CompletedAtUtc, request.IsCompleted ? nowUtc : null),
                        ct);
            }
        }
        else if (progress.IsCompleted != request.IsCompleted)
        {
            progress.IsCompleted = request.IsCompleted;
            progress.CompletedAtUtc = request.IsCompleted ? nowUtc : null;
            await db.SaveChangesAsync(ct);
        }

        logger.LessonProgressUpdated(currentUser.Id, lessonId, request.IsCompleted);
    }

    public async Task<uint> AddAttachmentAsync(AttachmentRequestDto request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageLessonAsync(request.LessonId, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await EnsureFileStillActiveAsync(request.FileId, transaction, ct);

        bool lessonExists = await db.Lessons.FromSqlInterpolated($"SELECT * FROM Lessons WHERE Id = {request.LessonId} FOR UPDATE")
            .AsNoTracking()
            .AnyAsync(ct);
        if (!lessonExists)
            throw ServiceException.NotFound(Resources.ErrorLessonNotFound);

        var fileInfo = await db.StoredFiles.AsNoTracking()
                           .Where(file => file.Id == request.FileId && file.DeletedAtUtc == null)
                           .Select(file => new {
                               file.OwnerId,
                               IsAdmin = db.Users.Any(user => user.Id == currentUser.Id && user.Role == UserRole.Admin)
                           })
                           .FirstOrDefaultAsync(ct)
                       ?? throw ServiceException.NotFound(Resources.ErrorStoredFileNotFound);

        if (fileInfo.OwnerId != currentUser.Id && !fileInfo.IsAdmin)
            throw ServiceException.Forbidden(Resources.ErrorStoredFileForbidden);

        var attachmentState = await db.Lessons.AsNoTracking()
                                  .Where(candidate => candidate.Id == request.LessonId)
                                  .Select(candidate => new {
                                      AlreadyAttached = candidate.Attachments.Any(file => file.Id == request.FileId),
                                      AttachmentsCount = candidate.Attachments.Count
                                  })
                                  .FirstOrDefaultAsync(ct)
                              ?? throw ServiceException.NotFound(Resources.ErrorLessonNotFound);

        if (!attachmentState.AlreadyAttached)
        {
            if (attachmentState.AttachmentsCount >= Lesson.MaxAttachmentsCount)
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

        await transaction.CommitAsync(ct);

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

    private async Task EnsureAuthorizedVideoFileAsync(uint fileId, CancellationToken ct)
    {
        var file = await db.StoredFiles.AsNoTracking()
                       .Where(candidate => candidate.Id == fileId && candidate.DeletedAtUtc == null)
                       .Select(candidate => new {
                           candidate.ContentType,
                           candidate.OwnerId,
                           IsAdmin = db.Users.Any(user => user.Id == currentUser.Id && user.Role == UserRole.Admin)
                       })
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorStoredFileNotFound);

        if (file.OwnerId != currentUser.Id && !file.IsAdmin)
            throw ServiceException.Forbidden(Resources.ErrorStoredFileForbidden);

        if (!file.ContentType.StartsWith("video/", StringComparison.OrdinalIgnoreCase))
            throw ServiceException.BadRequest(Resources.ErrorLessonVideoInvalidType);
    }

    private async Task EnsureFileStillActiveAsync(uint fileId, IDbContextTransaction transaction, CancellationToken ct)
    {
        bool isActive = await db.StoredFiles.FromSqlInterpolated($"SELECT * FROM StoredFiles WHERE Id = {fileId} AND DeletedAtUtc IS NULL FOR UPDATE")
            .AsNoTracking()
            .AnyAsync(ct);

        if (!isActive)
        {
            await transaction.RollbackAsync(ct);
            throw ServiceException.NotFound(Resources.ErrorStoredFileNotFound);
        }
    }
}