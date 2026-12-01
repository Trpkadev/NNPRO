using Backend.Exceptions;
using Backend.Extensions;
using Backend.Logging;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;
using Backend.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Backend.Services;

public class LessonService(ServiceContext<LessonService> ctx) : ILessonService {
    public async Task<LessonResponseDto> GetByIdAsync(uint id, CancellationToken ct)
    {
        var data = await ctx.Db.Lessons.AsNoTracking()
                       .Where(l => l.Id == id)
                       .Select(l => new {
                           l.Section.CourseId,
                           Dto = new LessonResponseDto(l.Id, l.Title, l.Content, l.VideoUrl, l.Order, l.SectionId)
                       })
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorLessonNotFound);

        await CourseAuthorization.EnsureCanAccessCourseAsync(ctx.Db, data.CourseId, ctx.AuthUserId, ctx.Logger, ct);
        return data.Dto;
    }

    public async Task<(AttachmentResponseDto[] Attachments, Metadata Metadata)> GetAttachmentsAsync(uint lessonId, RequestQuery request, CancellationToken ct)
    {
        uint courseId = await ctx.Db.Lessons.AsNoTracking()
                            .Where(l => l.Id == lessonId)
                            .Select(l => (uint?)l.Section.CourseId)
                            .FirstOrDefaultAsync(ct)
                        ?? throw ServiceException.NotFound(Resources.ErrorLessonNotFound);

        await CourseAuthorization.EnsureCanAccessCourseAsync(ctx.Db, courseId, ctx.AuthUserId, ctx.Logger, ct);

        var (attachments, metadata) = await ctx.Db.LessonAttachments.AsNoTracking()
            .Where(attachment => attachment.LessonId == lessonId)
            .OrderBy(attachment => attachment.Id)
            .Select(attachment => new AttachmentResponseDto(
                attachment.Id,
                attachment.FileName,
                attachment.Url,
                attachment.ContentType,
                attachment.SizeBytes,
                attachment.LessonId))
            .ToPagedResultAsync(request, ctx.MaxUnpagedItems, ct);

        return (attachments, new Metadata(metadata, request));
    }

    public async Task<uint> CreateAsync(CreateLessonRequestDto request, CancellationToken ct)
    {
        await EnsureCanManageSectionAsync(request.SectionId, ct);

        Lesson lesson = new() {
            Title = request.Title,
            Content = request.Content,
            VideoUrl = request.VideoUrl,
            Order = request.Order,
            SectionId = request.SectionId
        };
        ctx.Db.Lessons.Add(lesson);
        await ctx.Db.SaveChangesAsync(ct);

        ctx.Logger.LessonCreated(ctx.AuthUserId, lesson.Id, lesson.SectionId);
        return lesson.Id;
    }

    public async Task UpdateAsync(uint lessonId, CreateLessonRequestDto request, CancellationToken ct)
    {
        var lesson = await ctx.Db.Lessons
                         .Include(candidate => candidate.Section)
                         .FirstOrDefaultAsync(candidate => candidate.Id == lessonId, ct)
                     ?? throw ServiceException.NotFound(Resources.ErrorLessonNotFound);

        await CourseAuthorization.EnsureCanManageCourseAsync(ctx.Db, lesson.Section.CourseId, ctx.AuthUserId, ctx.Logger, ct);

        if (lesson.SectionId != request.SectionId)
        {
            bool targetSectionInSameCourse = await ctx.Db.Sections.AsNoTracking()
                .AnyAsync(section => section.Id == request.SectionId && section.CourseId == lesson.Section.CourseId, ct);
            if (!targetSectionInSameCourse)
                throw ServiceException.NotFound(Resources.ErrorSectionNotFound);
        }

        lesson.Title = request.Title;
        lesson.Content = request.Content;
        lesson.VideoUrl = request.VideoUrl;
        lesson.Order = request.Order;
        lesson.SectionId = request.SectionId;
        await ctx.Db.SaveChangesAsync(ct);

        ctx.Logger.LessonUpdated(ctx.AuthUserId, lesson.Id, lesson.SectionId);
    }

    public async Task DeleteAsync(uint lessonId, CancellationToken ct)
    {
        await EnsureCanManageLessonAsync(lessonId, ct);
        await ctx.Db.Lessons.Where(lesson => lesson.Id == lessonId).ExecuteDeleteAsync(ct);

        ctx.Logger.LessonDeleted(ctx.AuthUserId, lessonId);
    }

    public async Task UpdateProgressAsync(uint lessonId, UpdateProgressDto request, CancellationToken ct)
    {
        var lesson = await ctx.Db.Lessons.AsNoTracking()
                         .Where(candidate => candidate.Id == lessonId)
                         .Select(candidate => new { candidate.Id, candidate.Section.CourseId })
                         .FirstOrDefaultAsync(ct)
                     ?? throw ServiceException.NotFound(Resources.ErrorLessonNotFound);

        bool isEnrolled = await ctx.Db.Enrollments.AsNoTracking()
            .AnyAsync(enrollment => enrollment.StudentId == ctx.AuthUserId && enrollment.CourseId == lesson.CourseId, ct);
        if (!isEnrolled)
            throw ServiceException.Forbidden(Resources.ErrorCourseEnrollmentRequiredForProgress);

        var progress = await ctx.Db.StudentLessonProgresses
            .FirstOrDefaultAsync(candidate => candidate.StudentId == ctx.AuthUserId && candidate.LessonId == lessonId, ct);
        DateTime? completedAtUtc = request.IsCompleted ? ctx.TimeProvider.GetUtcNow().UtcDateTime : null;
        if (progress is null)
        {
            ctx.Db.StudentLessonProgresses.Add(new StudentLessonProgress {
                StudentId = ctx.AuthUserId,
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

        await ctx.Db.SaveChangesAsync(ct);
        ctx.Logger.LessonProgressUpdated(ctx.AuthUserId, lessonId, request.IsCompleted);
    }

    public async Task<uint> AddAttachmentAsync(AttachmentRequestDto request, CancellationToken ct)
    {
        await EnsureCanManageLessonAsync(request.LessonId, ct);
        LessonAttachment attachment = new() {
            FileName = request.FileName,
            Url = request.Url,
            ContentType = request.ContentType,
            SizeBytes = request.SizeBytes,
            LessonId = request.LessonId
        };
        ctx.Db.LessonAttachments.Add(attachment);
        await ctx.Db.SaveChangesAsync(ct);

        ctx.Logger.AttachmentAdded(ctx.AuthUserId, attachment.Id, request.LessonId);
        return attachment.Id;
    }

    public async Task DeleteAttachmentAsync(uint lessonId, uint attachmentId, CancellationToken ct)
    {
        await EnsureCanManageLessonAsync(lessonId, ct);
        int deleted = await ctx.Db.LessonAttachments
            .Where(attachment => attachment.Id == attachmentId && attachment.LessonId == lessonId)
            .ExecuteDeleteAsync(ct);
        if (deleted == 0)
            throw ServiceException.NotFound(Resources.ErrorLessonAttachmentNotFound);

        ctx.Logger.AttachmentDeleted(ctx.AuthUserId, attachmentId, lessonId);
    }

    private async Task EnsureCanManageLessonAsync(uint lessonId, CancellationToken ct)
    {
        uint courseId = await ctx.Db.Lessons.AsNoTracking()
                            .Where(lesson => lesson.Id == lessonId)
                            .Select(lesson => (uint?)lesson.Section.CourseId)
                            .FirstOrDefaultAsync(ct)
                        ?? throw ServiceException.NotFound(Resources.ErrorLessonNotFound);

        await CourseAuthorization.EnsureCanManageCourseAsync(ctx.Db, courseId, ctx.AuthUserId, ctx.Logger, ct);
    }

    private async Task EnsureCanManageSectionAsync(uint sectionId, CancellationToken ct)
    {
        uint courseId = await ctx.Db.Sections.AsNoTracking()
                            .Where(section => section.Id == sectionId)
                            .Select(section => (uint?)section.CourseId)
                            .FirstOrDefaultAsync(ct)
                        ?? throw ServiceException.NotFound(Resources.ErrorSectionNotFound);

        await CourseAuthorization.EnsureCanManageCourseAsync(ctx.Db, courseId, ctx.AuthUserId, ctx.Logger, ct);
    }
}