using Backend.Data;
using Backend.Exceptions;
using Backend.Extensions;
using Backend.Logging;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;
using Backend.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Backend.Services;

public class QuizService(
    AppDbContext db,
    ICurrentUser currentUser,
    IPaginationPolicy paginationPolicy,
    ILogger<QuizService> logger,
    IQuizAttemptService quizAttemptService) : IQuizService {

    public async Task<(QuestionResponseDto[] Questions, Metadata Metadata)> GetQuestionsAsync(
        uint quizId,
        RequestQuery requestQuery,
        CancellationToken ct)
    {
        var quizInfo = await db.Quizzes.AsNoTracking()
                           .Where(quiz => quiz.Id == quizId)
                           .Select(quiz => new { quiz.Section.CourseId, quiz.RandomizeQuestions })
                           .FirstOrDefaultAsync(ct)
                       ?? throw ServiceException.NotFound(Resources.ErrorQuizNotFound);

        await CourseAuthorization.EnsureCanAccessCourseAsync(db, quizInfo.CourseId, currentUser.Id, logger, ct);
        var query = db.Questions.AsNoTracking().Where(question => question.QuizId == quizId);
        query = quizInfo.RandomizeQuestions
            ? query.OrderBy(question => question.Id * 2654435761u ^ currentUser.Id)
            : query.OrderBy(question => question.Id);

        var (questions, metadata) = await query
            .Select(question => new QuestionResponseDto(
                question.Id,
                question.Text,
                question.ImageUrl,
                question.Type,
                question.Points,
                question.QuizId))
            .ToPagedResultAsync(requestQuery, paginationPolicy.MaxUnpagedItems, ct);

        return (questions, new Metadata(metadata, requestQuery));
    }

    public async Task<uint> CreateAsync(CreateQuizRequestDto request, CancellationToken ct)
    {
        await EnsureCanManageSectionAsync(request.SectionId, ct);
        Quiz quiz = new() {
            Title = request.Title,
            SectionId = request.SectionId,
            MaxAttempts = request.MaxAttempts,
            TimeLimitSeconds = request.TimeLimitSeconds,
            PassingThresholdPercent = request.PassingThresholdPercent,
            RandomizeQuestions = request.RandomizeQuestions,
            RandomizeAnswers = request.RandomizeAnswers
        };
        db.Quizzes.Add(quiz);
        await db.SaveChangesAsync(ct);
        logger.QuizCreated(currentUser.Id, quiz.Id, quiz.SectionId);
        return quiz.Id;
    }

    public async Task UpdateAsync(uint quizId, CreateQuizRequestDto request, CancellationToken ct)
    {
        var quiz = await db.Quizzes
                       .Include(candidate => candidate.Section)
                       .FirstOrDefaultAsync(candidate => candidate.Id == quizId, ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorQuizNotFound);

        await CourseAuthorization.EnsureCanManageCourseAsync(
            db,
            quiz.Section.CourseId,
            currentUser.Id,
            logger,
            ct);

        if (quiz.SectionId != request.SectionId)
        {
            bool targetSectionInSameCourse = await db.Sections.AsNoTracking()
                .AnyAsync(section =>
                        section.Id == request.SectionId
                        && section.CourseId == quiz.Section.CourseId,
                    ct);
            if (!targetSectionInSameCourse)
                throw ServiceException.NotFound(Resources.ErrorSectionNotFound);
        }

        quiz.Title = request.Title;
        quiz.SectionId = request.SectionId;
        quiz.MaxAttempts = request.MaxAttempts;
        quiz.TimeLimitSeconds = request.TimeLimitSeconds;
        quiz.PassingThresholdPercent = request.PassingThresholdPercent;
        quiz.RandomizeQuestions = request.RandomizeQuestions;
        quiz.RandomizeAnswers = request.RandomizeAnswers;
        await db.SaveChangesAsync(ct);
        logger.QuizUpdated(currentUser.Id, quiz.Id, quiz.SectionId);
    }

    public async Task DeleteAsync(uint quizId, CancellationToken ct)
    {
        await EnsureCanManageQuizAsync(quizId, ct);
        await db.Quizzes.Where(quiz => quiz.Id == quizId).ExecuteDeleteAsync(ct);
        logger.QuizDeleted(currentUser.Id, quizId);
    }

    public async Task<QuizResponseDto> GetForEditorAsync(uint quizId, CancellationToken ct)
    {
        var result = await db.Quizzes.AsNoTracking()
                         .Where(quiz => quiz.Id == quizId)
                         .Select(quiz => new {
                             Dto = new QuizResponseDto(
                                 quiz.Id,
                                 quiz.Title,
                                 quiz.MaxAttempts,
                                 quiz.TimeLimitSeconds,
                                 quiz.PassingThresholdPercent,
                                 quiz.SectionId),
                             quiz.Section.CourseId
                         })
                         .FirstOrDefaultAsync(ct)
                     ?? throw ServiceException.NotFound(Resources.ErrorQuizNotFound);

        await CourseAuthorization.EnsureCanManageCourseAsync(
            db,
            result.CourseId,
            currentUser.Id,
            logger,
            ct);
        return result.Dto;
    }

    public async Task<QuizResponseDto> GetByIdAsync(uint quizId, CancellationToken ct)
    {
        var result = await db.Quizzes.AsNoTracking()
                         .Where(quiz => quiz.Id == quizId)
                         .Select(quiz => new {
                             Dto = new QuizResponseDto(
                                 quiz.Id,
                                 quiz.Title,
                                 quiz.MaxAttempts,
                                 quiz.TimeLimitSeconds,
                                 quiz.PassingThresholdPercent,
                                 quiz.SectionId),
                             quiz.Section.CourseId
                         })
                         .FirstOrDefaultAsync(ct)
                     ?? throw ServiceException.NotFound(Resources.ErrorQuizNotFound);

        await CourseAuthorization.EnsureCanAccessCourseAsync(
            db,
            result.CourseId,
            currentUser.Id,
            logger,
            ct);
        return result.Dto;
    }

    public Task<(QuizAttemptResponseDto[] Attempts, Metadata Metadata)> GetAttemptsAsync(
        uint quizId,
        RequestQuery request,
        CancellationToken ct) =>
        quizAttemptService.GetAttemptsAsync(quizId, request, ct);

    public Task<(MyQuizAttemptResponseDto[] Attempts, Metadata Metadata)> GetMyAttemptsAsync(
        uint quizId,
        RequestQuery request,
        CancellationToken ct) =>
        quizAttemptService.GetMyAttemptsAsync(quizId, request, ct);

    public Task<QuizAttemptDetailResponseDto> GetAttemptByAttemptIdAsync(
        uint attemptId,
        CancellationToken ct) =>
        quizAttemptService.GetAttemptByAttemptIdAsync(attemptId, ct);

    public Task<uint> StartAttemptAsync(
        StartAttemptRequestDto request,
        CancellationToken ct) =>
        quizAttemptService.StartAttemptAsync(request, ct);

    public Task<QuizAttemptResponseDto> EndAttemptAsync(
        EndAttemptRequestDto request,
        CancellationToken ct) =>
        quizAttemptService.EndAttemptAsync(request, ct);

    private async Task EnsureCanManageQuizAsync(uint quizId, CancellationToken ct)
    {
        uint courseId = await db.Quizzes.AsNoTracking()
                            .Where(quiz => quiz.Id == quizId)
                            .Select(quiz => (uint?)quiz.Section.CourseId)
                            .FirstOrDefaultAsync(ct)
                        ?? throw ServiceException.NotFound(Resources.ErrorQuizNotFound);

        await CourseAuthorization.EnsureCanManageCourseAsync(
            db,
            courseId,
            currentUser.Id,
            logger,
            ct);
    }

    private async Task EnsureCanManageSectionAsync(uint sectionId, CancellationToken ct)
    {
        uint courseId = await db.Sections.AsNoTracking()
                            .Where(section => section.Id == sectionId)
                            .Select(section => (uint?)section.CourseId)
                            .FirstOrDefaultAsync(ct)
                        ?? throw ServiceException.NotFound(Resources.ErrorSectionNotFound);

        await CourseAuthorization.EnsureCanManageCourseAsync(
            db,
            courseId,
            currentUser.Id,
            logger,
            ct);
    }
}