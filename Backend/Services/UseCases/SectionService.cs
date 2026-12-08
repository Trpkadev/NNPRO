using System.Data;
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

public sealed class SectionService(AppDbContext db, ICurrentUser currentUser, IPaginationPolicy paginationPolicy, ILogger<SectionService> logger, ICourseAuthorization courseAuthorization) : ISectionService {
    public async Task<SectionResponseDto> GetByIdAsync(uint sectionId, CancellationToken ct)
    {
        var section = await db.Sections.AsNoTracking()
                          .Where(candidate => candidate.Id == sectionId)
                          .Select(candidate => new {
                              candidate.Id,
                              candidate.Title,
                              candidate.Order,
                              candidate.CourseId,
                              TotalLessons = (uint)candidate.Lessons.Count,
                              CompletedLessons = (uint)db.StudentLessonProgresses.Count(progress => progress.StudentId == currentUser.Id && progress.IsCompleted && progress.Lesson.SectionId == sectionId)
                          })
                          .FirstOrDefaultAsync(ct)
                      ?? throw ServiceException.NotFound(Resources.ErrorSectionNotFound);

        await courseAuthorization.EnsureCanAccessAsync(section.CourseId, ct);
        return new SectionResponseDto(
            section.Id,
            section.Title,
            section.Order,
            section.CourseId,
            section.TotalLessons,
            section.CompletedLessons);
    }

    public async Task<(LessonResponseWrapperDto Lessons, Metadata Metadata)> GetLessonsAsync(uint sectionId, RequestQuery request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanAccessSectionAsync(sectionId, ct);

        var (rawLessons, metadata) = await db.Lessons.AsNoTracking()
            .Where(lesson => lesson.SectionId == sectionId)
            .Select(lesson => new {
                lesson.Id,
                lesson.Title,
                lesson.Order,
                lesson.SectionId,
                HasVideo = lesson.VideoId != null,
                AttachmentsCount = lesson.Attachments.Count(file => file.DeletedAtUtc == null),
                IsCompleted = db.StudentLessonProgresses.Any(progress => progress.StudentId == currentUser.Id && progress.LessonId == lesson.Id && progress.IsCompleted),
                CompletedAtUtc = db.StudentLessonProgresses.Where(progress => progress.StudentId == currentUser.Id && progress.LessonId == lesson.Id)
                    .Select(progress => progress.CompletedAtUtc)
                    .FirstOrDefault()
            })
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        LessonSummaryResponseDto[] lessons = [
            .. rawLessons.Select(lesson => new LessonSummaryResponseDto(
                lesson.Id,
                lesson.Title,
                lesson.Order,
                lesson.SectionId,
                lesson.HasVideo,
                lesson.AttachmentsCount,
                lesson.IsCompleted,
                lesson.CompletedAtUtc))
        ];

        var counts = await db.Sections.AsNoTracking()
            .Where(section => section.Id == sectionId)
            .Select(section => new {
                TotalLessons = (uint)section.Lessons.Count,
                CompletedLessons = (uint)db.StudentLessonProgresses.Count(progress => progress.StudentId == currentUser.Id && progress.IsCompleted && progress.Lesson.SectionId == sectionId)
            })
            .FirstOrDefaultAsync(ct);

        return (new LessonResponseWrapperDto(lessons, counts?.TotalLessons ?? 0, counts?.CompletedLessons ?? 0), new Metadata(metadata, request));
    }

    public async Task<(QuizSummaryResponseDto[] Quizzes, Metadata Metadata)> GetQuizzesAsync(uint sectionId, RequestQuery request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanAccessSectionAsync(sectionId, ct);

        var (rawQuizzes, metadata) = await db.Quizzes.AsNoTracking()
            .Where(quiz => quiz.SectionId == sectionId)
            .Select(quiz => new {
                quiz.Id,
                quiz.Title,
                quiz.MaxAttempts,
                quiz.TimeLimitSeconds,
                quiz.PassingThresholdPercent,
                quiz.SectionId,
                QuestionsCount = quiz.Questions.Count,
                MyAttemptsCount = db.QuizAttempts.Count(attempt => attempt.QuizId == quiz.Id && attempt.AttempterId == currentUser.Id),
                BestScorePercent = db.QuizAttempts.Where(attempt => attempt.QuizId == quiz.Id && attempt.AttempterId == currentUser.Id && attempt.SubmittedAtUtc != null)
                    .Select(attempt => (decimal?)attempt.ScorePercent)
                    .Max(),
                IsPassed = db.QuizAttempts.Any(attempt => attempt.QuizId == quiz.Id && attempt.AttempterId == currentUser.Id && attempt.IsPassed)
            })
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        QuizSummaryResponseDto[] quizzes = [
            .. rawQuizzes.Select(quiz => new QuizSummaryResponseDto(
                quiz.Id,
                quiz.Title,
                quiz.MaxAttempts,
                quiz.TimeLimitSeconds,
                quiz.PassingThresholdPercent,
                quiz.SectionId,
                quiz.QuestionsCount,
                quiz.MyAttemptsCount,
                quiz.BestScorePercent,
                quiz.IsPassed))
        ];
        return (quizzes, new Metadata(metadata, request));
    }

    public async Task<uint> CreateAsync(CreateSectionRequestDto request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageAsync(request.CourseId, ct);
        Section section = new() {
            Title = request.Title,
            Order = request.Order,
            CourseId = request.CourseId
        };
        db.Sections.Add(section);
        await db.SaveChangesAsync(ct);

        logger.SectionCreated(currentUser.Id, section.Id, section.CourseId);
        return section.Id;
    }

    public async Task UpdateAsync(uint sectionId, UpdateSectionRequestDto request, CancellationToken ct)
    {
        var section = await db.Sections.FirstOrDefaultAsync(candidate => candidate.Id == sectionId, ct)
                      ?? throw ServiceException.NotFound(Resources.ErrorSectionNotFound);

        await courseAuthorization.EnsureCanManageAsync(section.CourseId, ct);

        section.Title = request.Title;
        section.Order = request.Order;
        await db.SaveChangesAsync(ct);

        logger.SectionUpdated(currentUser.Id, section.Id, section.CourseId);
    }

    public async Task DeleteAsync(uint sectionId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var section = await db.Sections.AsNoTracking()
                          .Where(candidate => candidate.Id == sectionId)
                          .Select(candidate => new { candidate.Id, candidate.CourseId })
                          .FirstOrDefaultAsync(ct)
                      ?? throw ServiceException.NotFound(Resources.ErrorSectionNotFound);

        await courseAuthorization.EnsureCanManageAsync(section.CourseId, ct);

        if (await db.QuizAttempts.AsNoTracking().AnyAsync(attempt => attempt.Quiz.SectionId == sectionId && attempt.Attempter.Role == UserRole.Student, ct))
            throw ServiceException.Conflict(Resources.ErrorSectionHasQuizAttempts);

        await db.Sections.Where(candidate => candidate.Id == sectionId).ExecuteDeleteAsync(ct);
        await transaction.CommitAsync(ct);

        logger.SectionDeleted(currentUser.Id, section.Id, section.CourseId);
    }
}