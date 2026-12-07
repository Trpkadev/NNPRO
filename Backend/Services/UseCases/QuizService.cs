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

public class QuizService(AppDbContext db, ICurrentUser currentUser, IPaginationPolicy paginationPolicy, ILogger<QuizService> logger, ICourseAuthorization courseAuthorization) : IQuizService {
    public async Task<(QuestionResponseDto[] Questions, Metadata Metadata)> GetQuestionsAsync(uint quizId, RequestQuery requestQuery, CancellationToken ct)
    {
        var quizInfo = await db.Quizzes.AsNoTracking()
                           .Where(quiz => quiz.Id == quizId)
                           .Select(quiz => new { quiz.Section.CourseId, quiz.RandomizeQuestions })
                           .FirstOrDefaultAsync(ct)
                       ?? throw ServiceException.NotFound(Resources.ErrorQuizNotFound);

        await courseAuthorization.EnsureCanAccessAsync(quizInfo.CourseId, ct);
        var query = db.Questions.AsNoTracking()
            .Where(question => question.QuizId == quizId)
            .Select(question => new {
                question.Id,
                question.Text,
                question.ImageId,
                question.Type,
                question.Points,
                question.QuizId
            })
            .Filter(requestQuery.Filters);

        query = quizInfo.RandomizeQuestions && string.IsNullOrWhiteSpace(requestQuery.SortBy)
            ? query.OrderBy(question => question.Id * 2654435761u ^ currentUser.Id)
            : query.OrderByProperty(requestQuery.Sorting);

        var (rawQuestions, metadata) = await query.ToPagedResultAsync(requestQuery, paginationPolicy.MaxUnpagedItems, ct);

        QuestionResponseDto[] questions = [.. rawQuestions.Select(question => new QuestionResponseDto(question.Id, question.Text, question.ImageId, question.Type, question.Points, question.QuizId))];
        return (questions, new Metadata(metadata, requestQuery));
    }

    public async Task<uint> CreateAsync(CreateQuizRequestDto request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageSectionAsync(request.SectionId, ct);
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
        var data = await db.Quizzes.Where(candidate => candidate.Id == quizId)
                       .Select(candidate => new {
                           Quiz = candidate,
                           candidate.Section.CourseId
                       })
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorQuizNotFound);

        await courseAuthorization.EnsureCanManageAsync(data.CourseId, ct);

        if (data.Quiz.SectionId != request.SectionId)
            await courseAuthorization.EnsureSectionBelongsToCourseAsync(request.SectionId, data.CourseId, ct);

        data.Quiz.Title = request.Title;
        data.Quiz.SectionId = request.SectionId;
        data.Quiz.MaxAttempts = request.MaxAttempts;
        data.Quiz.TimeLimitSeconds = request.TimeLimitSeconds;
        data.Quiz.PassingThresholdPercent = request.PassingThresholdPercent;
        data.Quiz.RandomizeQuestions = request.RandomizeQuestions;
        data.Quiz.RandomizeAnswers = request.RandomizeAnswers;
        await db.SaveChangesAsync(ct);
        logger.QuizUpdated(currentUser.Id, data.Quiz.Id, data.Quiz.SectionId);
    }

    public async Task DeleteAsync(uint quizId, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageQuizAsync(quizId, ct);
        await db.Quizzes.Where(quiz => quiz.Id == quizId).ExecuteDeleteAsync(ct);
        logger.QuizDeleted(currentUser.Id, quizId);
    }

    public Task<QuizResponseDto> GetForEditorAsync(uint quizId, CancellationToken ct) => GetAuthorizedQuizAsync(quizId, true, ct);

    public Task<QuizResponseDto> GetByIdAsync(uint quizId, CancellationToken ct) => GetAuthorizedQuizAsync(quizId, false, ct);

    private async Task<QuizResponseDto> GetAuthorizedQuizAsync(uint quizId, bool canManage, CancellationToken ct)
    {
        var result = await db.Quizzes.AsNoTracking()
                         .Where(quiz => quiz.Id == quizId)
                         .Select(quiz => new {
                             Dto = new QuizResponseDto(quiz.Id, quiz.Title, quiz.MaxAttempts, quiz.TimeLimitSeconds, quiz.PassingThresholdPercent, quiz.SectionId),
                             quiz.Section.CourseId
                         })
                         .FirstOrDefaultAsync(ct)
                     ?? throw ServiceException.NotFound(Resources.ErrorQuizNotFound);

        if (canManage)
            await courseAuthorization.EnsureCanManageAsync(result.CourseId, ct);
        else
            await courseAuthorization.EnsureCanAccessAsync(result.CourseId, ct);

        return result.Dto;
    }
}