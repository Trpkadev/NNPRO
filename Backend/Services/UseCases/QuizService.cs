using System.Data;
using Backend.Configuration;
using Backend.Data;
using Backend.Exceptions;
using Backend.Extensions;
using Backend.Logging;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;
using Backend.Services.Collaborators;
using Backend.Services.Collaborators.Interfaces;
using Backend.Services.UseCases.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Backend.Services.UseCases;

public sealed class QuizService(AppDbContext db, ICurrentUser currentUser, IPaginationPolicy paginationPolicy, IOptions<Config> config, TimeProvider timeProvider, ILogger<QuizService> logger, ICourseAuthorization courseAuthorization, IQuizShuffler quizShuffler) : IQuizService {
    public async Task<(QuestionWithOptionsResponseDto[] Questions, Metadata Metadata)> GetQuestionsAsync(uint quizId, RequestQuery requestQuery, CancellationToken ct)
    {
        var quizInfo = await db.Quizzes.AsNoTracking()
                           .Where(quiz => quiz.Id == quizId)
                           .Select(quiz => new { quiz.Section.CourseId, quiz.TimeLimitSeconds, quiz.RandomizeQuestions, quiz.RandomizeAnswers })
                           .FirstOrDefaultAsync(ct)
                       ?? throw ServiceException.NotFound(Resources.ErrorQuizNotFound);

        var manageAuth = await courseAuthorization.CheckManageAsync(quizInfo.CourseId, ct);
        uint? activeAttemptId = null;
        if (manageAuth != CourseAuthorizationResult.Allowed)
        {
            await courseAuthorization.EnsureCanAccessAsync(quizInfo.CourseId, ct);
            activeAttemptId = await GetActiveAttemptIdAsync(quizId, quizInfo.TimeLimitSeconds, ct)
                              ?? throw ServiceException.Forbidden(Resources.ErrorQuizActiveAttemptRequired);
        }

        var query = db.Questions.AsNoTracking()
            .Where(question => question.QuizId == quizId)
            .Select(question => new QuizQuestionRow {
                Id = question.Id,
                Text = question.Text,
                ImageId = question.ImageId,
                Type = question.Type,
                Points = question.Points,
                QuizId = question.QuizId
            })
            .Filter(requestQuery.Filters);

        bool useRandomOrder = string.IsNullOrWhiteSpace(requestQuery.SortBy);
        uint shuffleKey = activeAttemptId ?? currentUser.Id;
        if (quizInfo.RandomizeQuestions && useRandomOrder)
            query = quizShuffler.OrderQuestions(query, question => question.Id, shuffleKey);
        else
            query = query.OrderByProperty(requestQuery.Sorting);

        var (rawQuestions, metadata) = await query.ToPagedResultAsync(requestQuery, paginationPolicy.MaxUnpagedItems, ct);

        uint[] questionIds = [.. rawQuestions.Select(question => question.Id)];
        var optionsByQuestion = questionIds.Length == 0
            ? new Dictionary<uint, AnswerOptionResponseDto[]>()
            : (await db.AnswerOptions.AsNoTracking()
                .Where(option => questionIds.Contains(option.QuestionId))
                .OrderBy(option => option.Id)
                .Select(option => new AnswerOptionResponseDto(option.Id, option.Text, option.ImageId, option.QuestionId))
                .ToListAsync(ct))
            .GroupBy(option => option.QuestionId)
            .ToDictionary(group => group.Key, group =>
                quizInfo.RandomizeAnswers && useRandomOrder
                    ? [.. quizShuffler.OrderOptions(group, option => option.Id, shuffleKey, group.Key)]
                    : group.ToArray());

        QuestionWithOptionsResponseDto[] questions = [
            .. rawQuestions.Select(question => new QuestionWithOptionsResponseDto(
                question.Id,
                question.Text,
                question.ImageId,
                question.Type,
                question.Points,
                question.QuizId,
                optionsByQuestion.GetValueOrDefault(question.Id, [])))
        ];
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
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var data = await db.Quizzes.Where(candidate => candidate.Id == quizId)
                       .Select(candidate => new {
                           Quiz = candidate,
                           candidate.Section.CourseId
                       })
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorQuizNotFound);

        await courseAuthorization.EnsureCanManageAsync(data.CourseId, ct);
        await EnsureQuizHasNoActiveAttemptsAsync(quizId, ct);

        if (data.Quiz.PassingThresholdPercent != request.PassingThresholdPercent
            && await db.QuizAttempts.AsNoTracking().AnyAsync(attempt => attempt.QuizId == quizId && attempt.SubmittedAtUtc != null && attempt.Attempter.Role == UserRole.Student, ct))
            throw ServiceException.Conflict(Resources.ErrorQuizHasAttempts);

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
        await transaction.CommitAsync(ct);

        logger.QuizUpdated(currentUser.Id, data.Quiz.Id, data.Quiz.SectionId);
    }

    public async Task DeleteAsync(uint quizId, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageQuizAsync(quizId, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        if (await db.QuizAttempts.AsNoTracking().AnyAsync(attempt => attempt.QuizId == quizId && attempt.Attempter.Role == UserRole.Student, ct))
            throw ServiceException.Conflict(Resources.ErrorQuizHasAttempts);

        await db.Quizzes.Where(quiz => quiz.Id == quizId).ExecuteDeleteAsync(ct);
        await transaction.CommitAsync(ct);

        logger.QuizDeleted(currentUser.Id, quizId);
    }

    public async Task<QuizEditorResponseDto> GetForEditorAsync(uint quizId, CancellationToken ct)
    {
        var quiz = await db.Quizzes.AsNoTracking()
                       .Where(candidate => candidate.Id == quizId)
                       .Select(candidate => new {
                           candidate.Id,
                           candidate.Title,
                           candidate.MaxAttempts,
                           candidate.TimeLimitSeconds,
                           candidate.PassingThresholdPercent,
                           candidate.RandomizeQuestions,
                           candidate.RandomizeAnswers,
                           candidate.SectionId,
                           candidate.Section.CourseId
                       })
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorQuizNotFound);

        await courseAuthorization.EnsureCanManageAsync(quiz.CourseId, ct);

        var rawQuestions = await db.Questions.AsNoTracking()
            .Where(question => question.QuizId == quizId)
            .OrderBy(question => question.Id)
            .Select(question => new {
                question.Id,
                question.Text,
                question.ImageId,
                question.Type,
                question.Points,
                question.QuizId
            })
            .ToListAsync(ct);

        uint[] questionIds = [.. rawQuestions.Select(question => question.Id)];
        var optionsByQuestion = questionIds.Length == 0
            ? new Dictionary<uint, AnswerOptionEditorResponseDto[]>()
            : (await db.AnswerOptions.AsNoTracking()
                .Where(option => questionIds.Contains(option.QuestionId))
                .OrderBy(option => option.Id)
                .Select(option => new AnswerOptionEditorResponseDto(
                    option.Id,
                    option.Text,
                    option.ImageId,
                    option.IsCorrect,
                    option.QuestionId))
                .ToListAsync(ct))
            .GroupBy(option => option.QuestionId)
            .ToDictionary(group => group.Key, group => group.ToArray());

        QuestionEditorResponseDto[] questions = [
            .. rawQuestions.Select(question => new QuestionEditorResponseDto(
                question.Id,
                question.Text,
                question.ImageId,
                question.Type,
                question.Points,
                question.QuizId,
                optionsByQuestion.GetValueOrDefault(question.Id, [])))
        ];

        return new QuizEditorResponseDto(
            quiz.Id,
            quiz.Title,
            quiz.MaxAttempts,
            quiz.TimeLimitSeconds,
            quiz.PassingThresholdPercent,
            quiz.RandomizeQuestions,
            quiz.RandomizeAnswers,
            quiz.SectionId,
            questions);
    }

    public async Task<QuizResponseDto> GetByIdAsync(uint quizId, CancellationToken ct)
    {
        var quiz = await db.Quizzes.AsNoTracking()
                       .Where(candidate => candidate.Id == quizId)
                       .Select(candidate => new {
                           candidate.Id,
                           candidate.Title,
                           candidate.MaxAttempts,
                           candidate.TimeLimitSeconds,
                           candidate.PassingThresholdPercent,
                           candidate.RandomizeQuestions,
                           candidate.RandomizeAnswers,
                           candidate.SectionId,
                           SectionTitle = candidate.Section.Title,
                           candidate.Section.CourseId
                       })
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorQuizNotFound);

        bool canManage = await courseAuthorization.CheckManageAsync(quiz.CourseId, ct) == CourseAuthorizationResult.Allowed;
        if (!canManage)
            await courseAuthorization.EnsureCanAccessAsync(quiz.CourseId, ct);

        uint? activeAttemptId = canManage ? null : await GetActiveAttemptIdAsync(quizId, quiz.TimeLimitSeconds, ct);
        bool canViewQuestions = canManage || activeAttemptId.HasValue;

        QuestionWithOptionsResponseDto[] questions = [];
        if (canViewQuestions)
        {
            var rawQuestions = await db.Questions.AsNoTracking()
                .Where(question => question.QuizId == quizId)
                .OrderBy(question => question.Id)
                .Select(question => new {
                    question.Id,
                    question.Text,
                    question.ImageId,
                    question.Type,
                    question.Points,
                    question.QuizId
                })
                .ToListAsync(ct);

            uint shuffleKey = activeAttemptId ?? currentUser.Id;
            if (quiz.RandomizeQuestions)
                rawQuestions = [.. quizShuffler.OrderQuestions(rawQuestions, question => question.Id, shuffleKey)];

            uint[] questionIds = [.. rawQuestions.Select(question => question.Id)];
            var optionsByQuestion = questionIds.Length == 0
                ? new Dictionary<uint, AnswerOptionResponseDto[]>()
                : (await db.AnswerOptions.AsNoTracking()
                    .Where(option => questionIds.Contains(option.QuestionId))
                    .OrderBy(option => option.Id)
                    .Select(option => new AnswerOptionResponseDto(option.Id, option.Text, option.ImageId, option.QuestionId))
                    .ToListAsync(ct))
                .GroupBy(option => option.QuestionId)
                .ToDictionary(group => group.Key, group =>
                    quiz.RandomizeAnswers
                        ? [.. quizShuffler.OrderOptions(group, option => option.Id, shuffleKey, group.Key)]
                        : group.ToArray());

            questions = [
                .. rawQuestions.Select(question => new QuestionWithOptionsResponseDto(
                    question.Id,
                    question.Text,
                    question.ImageId,
                    question.Type,
                    question.Points,
                    question.QuizId,
                    optionsByQuestion.GetValueOrDefault(question.Id, [])))
            ];
        }

        var myAttempts = await db.QuizAttempts.AsNoTracking()
            .Where(attempt => attempt.QuizId == quizId && attempt.AttempterId == currentUser.Id)
            .OrderBy(attempt => attempt.Id)
            .Select(attempt => new MyQuizAttemptResponseDto(
                attempt.Id,
                attempt.StartedAtUtc,
                attempt.SubmittedAtUtc,
                attempt.ScorePercent,
                attempt.IsPassed))
            .ToArrayAsync(ct);

        return new QuizResponseDto(
            quiz.Id,
            quiz.Title,
            quiz.MaxAttempts,
            quiz.TimeLimitSeconds,
            quiz.PassingThresholdPercent,
            quiz.RandomizeQuestions,
            quiz.RandomizeAnswers,
            quiz.SectionId,
            quiz.SectionTitle,
            quiz.CourseId,
            questions,
            myAttempts);
    }

    private async Task EnsureQuizHasNoActiveAttemptsAsync(uint quizId, CancellationToken ct)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var openAttempts = await db.QuizAttempts.AsNoTracking()
            .Where(attempt => attempt.QuizId == quizId && attempt.SubmittedAtUtc == null && attempt.Attempter.Role == UserRole.Student)
            .Select(attempt => new { attempt.StartedAtUtc, attempt.Quiz.TimeLimitSeconds })
            .ToArrayAsync(ct);

        if (openAttempts.Any(attempt => !QuizAttemptPolicy.IsExpired(attempt.StartedAtUtc, attempt.TimeLimitSeconds, nowUtc, config.Value)))
            throw ServiceException.Conflict(Resources.ErrorActiveAttempt);
    }

    private async Task<uint?> GetActiveAttemptIdAsync(uint quizId, uint? timeLimitSeconds, CancellationToken ct)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var openAttempts = await db.QuizAttempts.AsNoTracking()
            .Where(attempt => attempt.QuizId == quizId && attempt.AttempterId == currentUser.Id && attempt.SubmittedAtUtc == null)
            .OrderByDescending(attempt => attempt.Id)
            .Select(attempt => new { attempt.Id, attempt.StartedAtUtc })
            .ToArrayAsync(ct);

        return openAttempts.FirstOrDefault(attempt => !QuizAttemptPolicy.IsExpired(attempt.StartedAtUtc, timeLimitSeconds, nowUtc, config.Value))?.Id;
    }

    private sealed class QuizQuestionRow {
        [Filterable] [Sortable] public uint Id { get; init; }
        [Filterable] public string Text { get; init; } = string.Empty;
        [Filterable] [Sortable] public uint? ImageId { get; init; }
        [Filterable] [Sortable] public QuestionType Type { get; init; }
        [Filterable] [Sortable] public ushort Points { get; init; }
        [Filterable] [Sortable] public uint QuizId { get; init; }
    }
}