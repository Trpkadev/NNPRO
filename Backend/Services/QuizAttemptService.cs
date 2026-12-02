using System.Data;
using Backend.Configuration;
using Backend.Data;
using Backend.Exceptions;
using Backend.Extensions;
using Backend.Logging;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;
using Backend.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Backend.Services;

public sealed class QuizAttemptService(AppDbContext db, ICurrentUser currentUser, IPaginationPolicy paginationPolicy, IOptions<Config> config, ILogger<QuizAttemptService> logger, TimeProvider timeProvider, IAttemptConcurrencyGate attemptConcurrencyGate, ICourseAuthorization courseAuthorization) : IQuizAttemptService {
    public async Task<(QuizAttemptResponseDto[] Attempts, Metadata Metadata)> GetAttemptsAsync(uint quizId, RequestQuery request, CancellationToken ct)
    {
        await EnsureCanManageQuizAsync(quizId, ct);
        var (attempts, metadata) = await db.QuizAttempts.AsNoTracking()
            .Where(attempt => attempt.QuizId == quizId)
            .OrderByDescending(attempt => attempt.StartedAtUtc)
            .Select(attempt => new QuizAttemptResponseDto(attempt.Id, attempt.QuizId, attempt.AttempterId, attempt.StartedAtUtc, attempt.SubmittedAtUtc, attempt.ScorePercent, attempt.IsPassed))
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);
        return (attempts, new Metadata(metadata, request));
    }

    public async Task<(MyQuizAttemptResponseDto[] Attempts, Metadata Metadata)> GetMyAttemptsAsync(uint quizId, RequestQuery request, CancellationToken ct)
    {
        if (!await db.Quizzes.AsNoTracking().AnyAsync(quiz => quiz.Id == quizId, ct))
            throw ServiceException.NotFound(Resources.ErrorQuizNotFound);

        var (attempts, metadata) = await db.QuizAttempts.AsNoTracking()
            .Where(attempt => attempt.QuizId == quizId && attempt.AttempterId == currentUser.Id)
            .OrderByDescending(attempt => attempt.StartedAtUtc)
            .Select(attempt => new MyQuizAttemptResponseDto(
                attempt.Id,
                attempt.StartedAtUtc,
                attempt.SubmittedAtUtc,
                attempt.ScorePercent,
                attempt.IsPassed))
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);
        return (attempts, new Metadata(metadata, request));
    }

    public async Task<QuizAttemptDetailResponseDto> GetAttemptByAttemptIdAsync(uint attemptId, CancellationToken ct)
    {
        var attempt = await db.QuizAttempts.AsNoTracking()
                          .Where(candidate => candidate.Id == attemptId)
                          .Select(candidate => new {
                              candidate.Id,
                              candidate.QuizId,
                              candidate.AttempterId,
                              candidate.StartedAtUtc,
                              candidate.SubmittedAtUtc,
                              candidate.ScorePercent,
                              candidate.IsPassed,
                              candidate.Quiz.Section.CourseId
                          })
                          .FirstOrDefaultAsync(ct)
                      ?? throw ServiceException.NotFound(Resources.ErrorQuizAttemptNotFound);

        if (attempt.AttempterId != currentUser.Id)
            await courseAuthorization.EnsureCanManageAsync(attempt.CourseId, ct);

        var answers = (await db.AttempterAnswers.AsNoTracking()
                .Where(candidate => candidate.QuizAttemptId == attemptId)
                .Select(candidate => new { candidate.QuestionId, candidate.SelectedOptionIds })
                .ToListAsync(ct))
            .ToDictionary(answer => answer.QuestionId, answer => answer.SelectedOptionIds);

        return new QuizAttemptDetailResponseDto(attempt.Id, attempt.QuizId, attempt.AttempterId, attempt.StartedAtUtc, attempt.SubmittedAtUtc, attempt.ScorePercent, attempt.IsPassed, answers);
    }

    public async Task<uint> StartAttemptAsync(StartAttemptRequestDto request, CancellationToken ct)
    {
        var quiz = await db.Quizzes.AsNoTracking()
                       .Where(candidate => candidate.Id == request.QuizId)
                       .Select(candidate => new {
                           candidate.Id,
                           candidate.MaxAttempts,
                           candidate.TimeLimitSeconds,
                           candidate.Section.CourseId
                       })
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorQuizNotFound);

        var role = await db.Users.AsNoTracking()
                       .Where(user => user.Id == currentUser.Id)
                       .Select(user => (UserRole?)user.Role)
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        switch (role)
        {
            case UserRole.Student:
                await courseAuthorization.EnsureCanAccessAsync(quiz.CourseId, ct);
                break;

            case UserRole.Instructor:
                await courseAuthorization.EnsureCanManageAsync(quiz.CourseId, ct);
                break;

            case UserRole.Admin:
                break;

            default:
                throw ServiceException.Forbidden(Resources.ErrorInvalidUserRole);
        }

        await using var attemptLock = await attemptConcurrencyGate.EnterAsync(currentUser.Id, quiz.Id, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        var unsubmittedAttempts = await db.QuizAttempts.Where(attempt => attempt.QuizId == quiz.Id
                                                                         && attempt.AttempterId == currentUser.Id
                                                                         && attempt.SubmittedAtUtc == null)
            .ToListAsync(ct);

        foreach (var openAttempt in unsubmittedAttempts)
        {
            if (!QuizAttemptPolicy.IsExpired(openAttempt.StartedAtUtc, quiz.TimeLimitSeconds, nowUtc, config.Value))
            {
                logger.ActiveAttemptConflict(currentUser.Id, quiz.Id);
                throw ServiceException.Conflict(Resources.ErrorActiveAttempt);
            }

            QuizAttemptPolicy.CloseAsExpired(openAttempt, nowUtc);
            logger.ExpiredAttemptAutoClosed(openAttempt.Id, currentUser.Id, quiz.Id);
        }

        int attemptsCount = await db.QuizAttempts.AsNoTracking()
            .CountAsync(attempt => attempt.QuizId == quiz.Id && attempt.AttempterId == currentUser.Id, ct);
        if (quiz.MaxAttempts.HasValue && attemptsCount >= quiz.MaxAttempts.Value)
        {
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            logger.MaxAttemptsReached(currentUser.Id, quiz.Id, quiz.MaxAttempts.Value);
            throw ServiceException.Conflict(Resources.ErrorQuizMaxAttemptsReached);
        }

        QuizAttempt attempt = new() { QuizId = quiz.Id, AttempterId = currentUser.Id };
        QuizAttemptPolicy.Start(attempt, nowUtc);
        db.QuizAttempts.Add(attempt);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        logger.AttemptStarted(currentUser.Id, attempt.Id, quiz.Id);
        return attempt.Id;
    }

    public async Task<QuizAttemptResponseDto> EndAttemptAsync(EndAttemptRequestDto request, CancellationToken ct)
    {
        var attemptMeta = await db.QuizAttempts
                              .Where(attempt => attempt.Id == request.AttemptId && attempt.AttempterId == currentUser.Id)
                              .Select(attempt => new { attempt.Id, attempt.QuizId })
                              .FirstOrDefaultAsync(ct)
                          ?? throw ServiceException.NotFound(Resources.ErrorQuizAttemptNotFound);

        await using var attemptLock = await attemptConcurrencyGate.EnterAsync(currentUser.Id, attemptMeta.QuizId, ct);
        var attempt = await db.QuizAttempts
                          .Include(candidate => candidate.Quiz)
                          .FirstOrDefaultAsync(candidate =>
                                  candidate.Id == request.AttemptId && candidate.AttempterId == currentUser.Id,
                              ct)
                      ?? throw ServiceException.NotFound(Resources.ErrorQuizAttemptNotFound);

        if (attempt.SubmittedAtUtc.HasValue)
            throw ServiceException.Conflict(Resources.ErrorAttemptAlreadySubmitted);

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        if (QuizAttemptPolicy.IsExpired(attempt.StartedAtUtc, attempt.Quiz.TimeLimitSeconds, nowUtc, config.Value))
        {
            QuizAttemptPolicy.CloseAsExpired(attempt, nowUtc);
            await db.SaveChangesAsync(ct);
            logger.AttemptTimeLimitExceeded(attempt.Id, currentUser.Id, attempt.QuizId);
            throw ServiceException.Forbidden(Resources.ErrorAttemptTimeLimitReached);
        }

        var questions = await db.Questions.AsNoTracking()
            .Where(question => question.QuizId == attempt.QuizId)
            .Include(question => question.AnswerOptions)
            .ToListAsync(ct);

        QuizSubmissionScore score;
        try
        {
            var submittedAnswers = QuizSubmissionEvaluator.ParseAnswersJson(request.AnswersJson);
            score = QuizSubmissionEvaluator.Evaluate(questions, submittedAnswers, attempt.Quiz.PassingThresholdPercent);
        }
        catch (QuizSubmissionException exception)
        {
            var serviceException = MapSubmissionException(attempt, exception);
            if (serviceException is not null)
                throw serviceException;

            throw;
        }

        AddAttemptAnswers(attempt.Id, questions, score);

        attempt.SubmittedAtUtc = nowUtc;
        attempt.ScorePercent = score.ScorePercent;
        attempt.IsPassed = score.IsPassed;
        await db.SaveChangesAsync(ct);

        logger.AttemptSubmitted(currentUser.Id, attempt.Id, attempt.QuizId, score.ScorePercent, score.IsPassed);
        return new QuizAttemptResponseDto(
            attempt.Id,
            attempt.QuizId,
            attempt.AttempterId,
            attempt.StartedAtUtc,
            attempt.SubmittedAtUtc,
            attempt.ScorePercent,
            attempt.IsPassed);
    }

    private ServiceException? MapSubmissionException(QuizAttempt attempt, QuizSubmissionException exception) => exception.Error switch {
        QuizSubmissionError.InvalidJson => SubmitLogAndBadRequest(attempt, "Malformed JSON payload", Resources.ErrorAnswersMustBeValidJsonObject),
        QuizSubmissionError.JsonObjectRequired => SubmitLogAndBadRequest(attempt, "Answers payload deserialized to null", Resources.ErrorAnswersMustBeJsonObject),
        QuizSubmissionError.NullOptionArray => SubmitLogAndBadRequest(attempt, "Contains null option array", Resources.ErrorAnswersContainUnknownQuestion),
        QuizSubmissionError.UnknownQuestion => SubmitLogAndBadRequest(attempt, "Contains unknown question ID", Resources.ErrorAnswersContainUnknownQuestion),
        QuizSubmissionError.DuplicateOption when exception.QuestionId.HasValue => QuestionLogAndBadRequest(attempt, exception.QuestionId.Value, "Duplicate option IDs", Resources.ErrorAnswersContainDuplicateOptions),
        QuizSubmissionError.OptionFromAnotherQuestion when exception.QuestionId.HasValue => QuestionLogAndBadRequest(attempt, exception.QuestionId.Value, "Option does not belong to question", Resources.ErrorAnswerOptionDoesNotBelongToQuestion),
        _ => null
    };

    private void AddAttemptAnswers(uint attemptId, IEnumerable<Question> questions, QuizSubmissionScore score)
    {
        foreach (var question in questions)
        {
            var answer = score.Answers[question.Id];
            db.AttempterAnswers.Add(new AttempterAnswer {
                QuizAttemptId = attemptId,
                QuestionId = question.Id,
                SelectedOptionIds = answer.SelectedOptionIds,
                IsFullyCorrect = answer.IsFullyCorrect,
                AwardedPoints = answer.AwardedPoints
            });
        }
    }

    private ServiceException SubmitLogAndBadRequest(QuizAttempt attempt, string reason, string message)
    {
        logger.InvalidAttemptSubmission(attempt.Id, currentUser.Id, reason);
        return ServiceException.BadRequest(message);
    }

    private ServiceException QuestionLogAndBadRequest(QuizAttempt attempt, uint questionId, string reason, string message)
    {
        logger.InvalidQuestionSubmission(attempt.Id, currentUser.Id, questionId, reason);
        return ServiceException.BadRequest(message);
    }

    private async Task EnsureCanManageQuizAsync(uint quizId, CancellationToken ct)
    {
        uint courseId = await db.Quizzes.AsNoTracking()
                            .Where(quiz => quiz.Id == quizId)
                            .Select(quiz => (uint?)quiz.Section.CourseId)
                            .FirstOrDefaultAsync(ct)
                        ?? throw ServiceException.NotFound(Resources.ErrorQuizNotFound);
        await courseAuthorization.EnsureCanManageAsync(courseId, ct);
    }
}