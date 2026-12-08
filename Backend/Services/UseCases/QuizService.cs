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

public sealed class QuizService(AppDbContext db, ICurrentUser currentUser, IPaginationPolicy paginationPolicy, IAnswerShuffler answerShuffler, ILogger<QuizService> logger, ICourseAuthorization courseAuthorization) : IQuizService {
    public async Task<(QuestionWithOptionsResponseDto[] Questions, Metadata Metadata)> GetQuestionsAsync(uint quizId, RequestQuery requestQuery, CancellationToken ct)
    {
        var quizInfo = await db.Quizzes.AsNoTracking()
                           .Where(quiz => quiz.Id == quizId)
                           .Select(quiz => new { quiz.Section.CourseId, quiz.RandomizeQuestions, quiz.RandomizeAnswers })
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
            ? query.OrderBy(question => (question.Id * 2654435761L ^ currentUser.Id) % 2147483647L)
            : query.OrderByProperty(requestQuery.Sorting);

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
            .ToDictionary(group => group.Key, group => {
                var items = group.ToArray();
                if (quizInfo.RandomizeAnswers)
                    answerShuffler.Shuffle(items);
                return items;
            });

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

        await courseAuthorization.EnsureCanAccessAsync(quiz.CourseId, ct);

        var questionQuery = db.Questions.AsNoTracking()
            .Where(question => question.QuizId == quizId)
            .Select(question => new {
                question.Id,
                question.Text,
                question.ImageId,
                question.Type,
                question.Points,
                question.QuizId
            });

        var rawQuestions = await (quiz.RandomizeQuestions
                ? questionQuery.OrderBy(question => (question.Id * 2654435761L ^ currentUser.Id) % 2147483647L)
                : questionQuery.OrderBy(question => question.Id))
            .ToListAsync(ct);

        uint[] questionIds = [.. rawQuestions.Select(question => question.Id)];
        var optionsByQuestion = questionIds.Length == 0
            ? new Dictionary<uint, AnswerOptionResponseDto[]>()
            : (await db.AnswerOptions.AsNoTracking()
                .Where(option => questionIds.Contains(option.QuestionId))
                .OrderBy(option => option.Id)
                .Select(option => new AnswerOptionResponseDto(option.Id, option.Text, option.ImageId, option.QuestionId))
                .ToListAsync(ct))
            .GroupBy(option => option.QuestionId)
            .ToDictionary(group => group.Key, group => {
                var items = group.ToArray();
                if (quiz.RandomizeAnswers)
                    answerShuffler.Shuffle(items);
                return items;
            });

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
}