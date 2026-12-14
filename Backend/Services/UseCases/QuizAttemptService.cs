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

public sealed class QuizAttemptService(AppDbContext db, ICurrentUser currentUser, IPaginationPolicy paginationPolicy, IOptions<BackgroundJobsOptions> config, ILogger<QuizAttemptService> logger, TimeProvider timeProvider, IAttemptConcurrencyGate attemptConcurrencyGate, ICourseAuthorization courseAuthorization, IQuizShuffler quizShuffler) : IQuizAttemptService {
    public async Task<(QuizAttemptResponseDto[] Attempts, Metadata Metadata)> GetAttemptsAsync(uint quizId, RequestQuery request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageQuizAsync(quizId, ct);
        var (attempts, metadata) = await db.QuizAttempts.AsNoTracking()
            .Where(attempt => attempt.QuizId == quizId && attempt.Attempter.Role == UserRole.Student)
            .Select(attempt => new QuizAttemptResponseDto {
                Id = attempt.Id,
                QuizId = attempt.QuizId,
                AttempterId = attempt.AttempterId,
                AttempterUsername = attempt.Attempter.Username,
                AttempterEmail = attempt.Attempter.Email,
                StartedAtUtc = attempt.StartedAtUtc,
                SubmittedAtUtc = attempt.SubmittedAtUtc,
                ScorePercent = attempt.ScorePercent,
                IsPassed = attempt.IsPassed
            })
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        return (attempts, new Metadata(metadata, request));
    }

    public async Task<(MyQuizAttemptResponseDto[] Attempts, Metadata Metadata)> GetMyAttemptsAsync(uint quizId, RequestQuery request, CancellationToken ct)
    {
        uint courseId = await db.Quizzes.AsNoTracking()
                            .Where(quiz => quiz.Id == quizId)
                            .Select(quiz => (uint?)quiz.Section.CourseId)
                            .FirstOrDefaultAsync(ct)
                        ?? throw ServiceException.NotFound(Resources.ErrorQuizNotFound);

        await courseAuthorization.EnsureCanAccessAsync(courseId, ct);

        var (attempts, metadata) = await db.QuizAttempts.AsNoTracking()
            .Where(attempt => attempt.QuizId == quizId && attempt.AttempterId == currentUser.Id)
            .Select(attempt => new MyQuizAttemptResponseDto {
                Id = attempt.Id,
                StartedAtUtc = attempt.StartedAtUtc,
                SubmittedAtUtc = attempt.SubmittedAtUtc,
                ScorePercent = attempt.ScorePercent,
                IsPassed = attempt.IsPassed
            })
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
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
                              QuizTitle = candidate.Quiz.Title,
                              candidate.Quiz.PassingThresholdPercent,
                              candidate.Quiz.RandomizeQuestions,
                              candidate.Quiz.RandomizeAnswers,
                              candidate.AttempterId,
                              candidate.StartedAtUtc,
                              candidate.SubmittedAtUtc,
                              candidate.ScorePercent,
                              candidate.IsPassed,
                              candidate.Quiz.Section.CourseId
                          })
                          .FirstOrDefaultAsync(ct)
                      ?? throw ServiceException.NotFound(Resources.ErrorQuizAttemptNotFound);

        bool isOwner = attempt.AttempterId == currentUser.Id;
        if (isOwner)
            await courseAuthorization.EnsureCanAccessAsync(attempt.CourseId, ct);
        else
            await courseAuthorization.EnsureCanManageAsync(attempt.CourseId, ct);

        IReadOnlyList<Question> questions = await db.Questions.AsNoTracking()
            .AsSplitQuery()
            .Where(question => question.QuizId == attempt.QuizId)
            .OrderBy(question => question.Id)
            .Include(question => question.AnswerOptions)
            .ToListAsync(ct);

        if (attempt.RandomizeQuestions)
            questions = quizShuffler.OrderQuestions(questions, question => question.Id, attempt.Id);

        bool isSubmitted = attempt.SubmittedAtUtc.HasValue;

        var answersByQuestionId = isSubmitted
            ? (await db.AttempterAnswers.AsNoTracking()
                .Where(candidate => candidate.QuizAttemptId == attemptId)
                .Select(candidate => new {
                    candidate.QuestionId,
                    candidate.SelectedOptionIds,
                    candidate.IsFullyCorrect,
                    candidate.AwardedPoints
                })
                .ToListAsync(ct))
            .ToDictionary(answer => answer.QuestionId)
            : [];

        bool canRevealAnswerKeys = isSubmitted && (!isOwner || answersByQuestionId.Count > 0);

        var answerIdsByQuestionId = canRevealAnswerKeys
            ? questions.ToDictionary(question => question.Id, uint[]? (question) => answersByQuestionId.GetValueOrDefault(question.Id)?.SelectedOptionIds ?? [])
            : [];

        QuizAttemptQuestionResultDto[] questionResults = [
            .. questions.Select(question => {
                var answer = canRevealAnswerKeys ? answersByQuestionId.GetValueOrDefault(question.Id) : null;
                uint[]? selectedOptionIds = canRevealAnswerKeys ? answer?.SelectedOptionIds ?? [] : null;

                var orderedOptions = attempt.RandomizeAnswers
                    ? quizShuffler.OrderOptions(question.AnswerOptions, option => option.Id, attempt.Id, question.Id)
                    : [.. question.AnswerOptions.OrderBy(option => option.Id)];

                QuizAttemptOptionResponseDto[] options = [
                    .. orderedOptions.Select(option => new QuizAttemptOptionResponseDto {
                        Id = option.Id,
                        Text = option.Text,
                        ImageId = option.ImageId,
                        IsCorrect = canRevealAnswerKeys ? option.IsCorrect : null,
                        QuestionId = question.Id
                    })
                ];

                return new QuizAttemptQuestionResultDto {
                    Id = question.Id,
                    Text = question.Text,
                    ImageId = question.ImageId,
                    Type = question.Type,
                    Points = question.Points,
                    AwardedPoints = canRevealAnswerKeys ? answer?.AwardedPoints ?? 0 : (ushort)0,
                    IsFullyCorrect = canRevealAnswerKeys && (answer?.IsFullyCorrect ?? false),
                    SelectedOptionIds = selectedOptionIds,
                    Options = options
                };
            })
        ];

        return new QuizAttemptDetailResponseDto {
            Id = attempt.Id,
            QuizId = attempt.QuizId,
            QuizTitle = attempt.QuizTitle,
            PassingThresholdPercent = attempt.PassingThresholdPercent,
            AttempterId = attempt.AttempterId,
            StartedAtUtc = attempt.StartedAtUtc,
            SubmittedAtUtc = attempt.SubmittedAtUtc,
            ScorePercent = attempt.ScorePercent,
            IsPassed = attempt.IsPassed,
            AnswerIdsByQuestionId = answerIdsByQuestionId,
            Questions = questionResults
        };
    }

    public async Task<uint> StartAttemptAsync(StartAttemptRequestDto request, CancellationToken ct)
    {
        var startInfo = await db.Quizzes.AsNoTracking()
                            .Where(candidate => candidate.Id == request.QuizId)
                            .Select(candidate => new {
                                candidate.Id,
                                candidate.MaxAttempts,
                                candidate.TimeLimitSeconds,
                                candidate.Section.CourseId,
                                UserRole = db.Users.Where(user => user.Id == currentUser.Id)
                                    .Select(user => (UserRole?)user.Role)
                                    .FirstOrDefault()
                            })
                            .FirstOrDefaultAsync(ct)
                        ?? throw ServiceException.NotFound(Resources.ErrorQuizNotFound);

        var role = startInfo.UserRole ?? throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        switch (role)
        {
            case UserRole.Student:
                await courseAuthorization.EnsureCanAccessAsync(startInfo.CourseId, ct);
                break;

            case UserRole.Instructor:
                await courseAuthorization.EnsureCanManageAsync(startInfo.CourseId, ct);
                break;

            case UserRole.Admin:
                break;

            default:
                throw ServiceException.Forbidden(Resources.ErrorInvalidUserRole);
        }

        await using var attemptLock = await attemptConcurrencyGate.EnterAsync(currentUser.Id, startInfo.Id, ct);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var quizQuestions = await db.Questions.AsNoTracking()
            .Where(q => q.QuizId == startInfo.Id)
            .Select(q => new {
                q.Type,
                Options = q.AnswerOptions.Select(o => new { o.Text, o.IsCorrect }).ToList()
            })
            .ToListAsync(ct);

        if (quizQuestions.Count == 0 || quizQuestions.Any(q => !IsQuestionValidForAttempt(q.Type, q.Options.Select(o => (o.Text, o.IsCorrect)).ToList())))
            throw ServiceException.Conflict(Resources.ErrorQuizNotReadyForAttempt);

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        var existingAttempts = await db.QuizAttempts.AsNoTracking()
            .Where(attempt => attempt.QuizId == startInfo.Id && attempt.AttempterId == currentUser.Id)
            .Select(attempt => new { attempt.SubmittedAtUtc, attempt.StartedAtUtc })
            .ToArrayAsync(ct);

        bool hasActiveAttempt = existingAttempts.Any(attempt => attempt.SubmittedAtUtc == null && !QuizAttemptPolicy.IsExpired(attempt.StartedAtUtc, startInfo.TimeLimitSeconds, nowUtc, config.Value));

        if (hasActiveAttempt)
        {
            logger.ActiveAttemptConflict(currentUser.Id, startInfo.Id);
            throw ServiceException.Conflict(Resources.ErrorActiveAttempt);
        }

        if (role == UserRole.Student && startInfo.MaxAttempts.HasValue && existingAttempts.Length >= startInfo.MaxAttempts.Value)
        {
            logger.MaxAttemptsReached(currentUser.Id, startInfo.Id, startInfo.MaxAttempts.Value);
            throw ServiceException.Conflict(Resources.ErrorQuizMaxAttemptsReached);
        }

        QuizAttempt attempt = new() { QuizId = startInfo.Id, AttempterId = currentUser.Id };
        QuizAttemptPolicy.Start(attempt, nowUtc);
        db.QuizAttempts.Add(attempt);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        logger.AttemptStarted(currentUser.Id, attempt.Id, startInfo.Id);
        return attempt.Id;
    }

    public async Task<QuizAttemptDetailResponseDto> EndAttemptAsync(EndAttemptRequestDto request, CancellationToken ct)
    {
        var attemptMeta = await db.QuizAttempts.AsNoTracking()
                              .Where(attempt => attempt.Id == request.AttemptId && attempt.AttempterId == currentUser.Id)
                              .Select(attempt => new { attempt.Id, attempt.QuizId })
                              .FirstOrDefaultAsync(ct)
                          ?? throw ServiceException.NotFound(Resources.ErrorQuizAttemptNotFound);

        await using var attemptLock = await attemptConcurrencyGate.EnterAsync(currentUser.Id, attemptMeta.QuizId, ct);
        var data = await db.QuizAttempts.Where(candidate => candidate.Id == request.AttemptId && candidate.AttempterId == currentUser.Id)
                       .Select(candidate => new {
                           Attempt = candidate,
                           candidate.Quiz.SectionId,
                           QuizTitle = candidate.Quiz.Title,
                           candidate.Quiz.TimeLimitSeconds,
                           candidate.Quiz.PassingThresholdPercent,
                           candidate.Quiz.RandomizeQuestions,
                           candidate.Quiz.RandomizeAnswers
                       })
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorQuizAttemptNotFound);

        await courseAuthorization.EnsureCanAccessSectionAsync(data.SectionId, ct);
        var attempt = data.Attempt;
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        if (attempt.SubmittedAtUtc.HasValue)
        {
            if (!QuizAttemptPolicy.IsExpired(attempt.StartedAtUtc, data.TimeLimitSeconds, nowUtc, config.Value) || await db.AttempterAnswers.AsNoTracking().AnyAsync(answer => answer.QuizAttemptId == attempt.Id, ct))
                throw ServiceException.Conflict(Resources.ErrorAttemptAlreadySubmitted);

            logger.AttemptTimeLimitExceeded(attempt.Id, currentUser.Id, attempt.QuizId);
            throw ServiceException.Forbidden(Resources.ErrorAttemptTimeLimitReached);
        }

        if (QuizAttemptPolicy.IsExpired(attempt.StartedAtUtc, data.TimeLimitSeconds, nowUtc, config.Value))
        {
            QuizAttemptPolicy.CloseAsExpired(attempt, nowUtc);
            await db.SaveChangesAsync(ct);
            logger.AttemptTimeLimitExceeded(attempt.Id, currentUser.Id, attempt.QuizId);
            throw ServiceException.Forbidden(Resources.ErrorAttemptTimeLimitReached);
        }

        var questions = await db.Questions.AsNoTracking()
            .AsSplitQuery()
            .Where(question => question.QuizId == attempt.QuizId)
            .OrderBy(question => question.Id)
            .Include(question => question.AnswerOptions)
            .ToListAsync(ct);

        QuizSubmissionScore score;
        try
        {
            var submittedAnswers = QuizSubmissionEvaluator.ParseAnswersJson(request.AnswersJson);
            score = QuizSubmissionEvaluator.Evaluate(questions, submittedAnswers, data.PassingThresholdPercent);
        }
        catch (QuizSubmissionException exception)
        {
            var serviceException = MapSubmissionException(attempt, exception);
            if (serviceException is not null)
                throw serviceException;

            throw;
        }

        nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        if (QuizAttemptPolicy.IsExpired(attempt.StartedAtUtc, data.TimeLimitSeconds, nowUtc, config.Value))
        {
            QuizAttemptPolicy.CloseAsExpired(attempt, nowUtc);
            await db.SaveChangesAsync(ct);
            logger.AttemptTimeLimitExceeded(attempt.Id, currentUser.Id, attempt.QuizId);
            throw ServiceException.Forbidden(Resources.ErrorAttemptTimeLimitReached);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.Entry(attempt).State = EntityState.Detached;
        int updatedCount = await db.QuizAttempts.Where(candidate => candidate.Id == attempt.Id && candidate.AttempterId == currentUser.Id && candidate.SubmittedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters
                    .SetProperty(candidate => candidate.SubmittedAtUtc, nowUtc)
                    .SetProperty(candidate => candidate.ScorePercent, score.ScorePercent)
                    .SetProperty(candidate => candidate.IsPassed, score.IsPassed),
                ct);

        if (updatedCount == 0)
        {
            await transaction.RollbackAsync(ct);
            if (!QuizAttemptPolicy.IsExpired(attempt.StartedAtUtc, data.TimeLimitSeconds, timeProvider.GetUtcNow().UtcDateTime, config.Value))
                throw ServiceException.Conflict(Resources.ErrorAttemptAlreadySubmitted);

            logger.AttemptTimeLimitExceeded(attempt.Id, currentUser.Id, attempt.QuizId);
            throw ServiceException.Forbidden(Resources.ErrorAttemptTimeLimitReached);
        }

        AddAttemptAnswers(attempt.Id, questions, score);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        logger.AttemptSubmitted(currentUser.Id, attempt.Id, attempt.QuizId, score.ScorePercent, score.IsPassed);

        var orderedQuestions = data.RandomizeQuestions
            ? quizShuffler.OrderQuestions(questions, question => question.Id, attempt.Id)
            : questions;

        var answerIdsByQuestionId = orderedQuestions.ToDictionary(question => question.Id, uint[]? (question) => score.Answers[question.Id].SelectedOptionIds);

        QuizAttemptQuestionResultDto[] questionResults = [
            .. orderedQuestions.Select(question => {
                var answer = score.Answers[question.Id];
                var orderedOptions = data.RandomizeAnswers
                    ? quizShuffler.OrderOptions(question.AnswerOptions, option => option.Id, attempt.Id, question.Id)
                    : [.. question.AnswerOptions.OrderBy(option => option.Id)];

                QuizAttemptOptionResponseDto[] options = [
                    .. orderedOptions.Select(option => new QuizAttemptOptionResponseDto {
                        Id = option.Id,
                        Text = option.Text,
                        ImageId = option.ImageId,
                        IsCorrect = option.IsCorrect,
                        QuestionId = question.Id
                    })
                ];

                return new QuizAttemptQuestionResultDto {
                    Id = question.Id,
                    Text = question.Text,
                    ImageId = question.ImageId,
                    Type = question.Type,
                    Points = question.Points,
                    AwardedPoints = answer.AwardedPoints,
                    IsFullyCorrect = answer.IsFullyCorrect,
                    SelectedOptionIds = answer.SelectedOptionIds,
                    Options = options
                };
            })
        ];

        return new QuizAttemptDetailResponseDto {
            Id = attempt.Id,
            QuizId = attempt.QuizId,
            QuizTitle = data.QuizTitle,
            PassingThresholdPercent = data.PassingThresholdPercent,
            AttempterId = attempt.AttempterId,
            StartedAtUtc = attempt.StartedAtUtc,
            SubmittedAtUtc = nowUtc,
            ScorePercent = score.ScorePercent,
            IsPassed = score.IsPassed,
            AnswerIdsByQuestionId = answerIdsByQuestionId,
            Questions = questionResults
        };
    }

    private ServiceException? MapSubmissionException(QuizAttempt attempt, QuizSubmissionException exception) => exception.Error switch {
        QuizSubmissionError.InvalidJson => SubmitLogAndBadRequest(attempt, "Malformed JSON payload", Resources.ErrorAnswersMustBeValidJsonObject),
        QuizSubmissionError.JsonObjectRequired => SubmitLogAndBadRequest(attempt, "Answers payload deserialized to null", Resources.ErrorAnswersMustBeJsonObject),
        QuizSubmissionError.NullOptionArray => SubmitLogAndBadRequest(attempt, "Contains null option array", Resources.ErrorAnswersContainUnknownQuestion),
        QuizSubmissionError.UnknownQuestion => SubmitLogAndBadRequest(attempt, "Contains unknown question ID", Resources.ErrorAnswersContainUnknownQuestion),
        QuizSubmissionError.DuplicateOption when exception.QuestionId.HasValue => QuestionLogAndBadRequest(attempt, exception.QuestionId.Value, "Duplicate option IDs", Resources.ErrorAnswersContainDuplicateOptions),
        QuizSubmissionError.OptionFromAnotherQuestion when exception.QuestionId.HasValue => QuestionLogAndBadRequest(attempt, exception.QuestionId.Value, "Option does not belong to question", Resources.ErrorAnswerOptionDoesNotBelongToQuestion),
        QuizSubmissionError.SingleChoiceMaxOneOption when exception.QuestionId.HasValue => QuestionLogAndBadRequest(attempt, exception.QuestionId.Value, "Multiple options selected for single-choice question", Resources.ErrorAttempterAnswerSingleChoiceMaxOneOption),
        _ => null
    };

    private static bool IsQuestionValidForAttempt(QuestionType type, IReadOnlyCollection<(string Text, bool IsCorrect)> options)
    {
        int correctCount = options.Count(o => o.IsCorrect);
        return type switch {
            QuestionType.SingleChoice => options.Count >= 2 && correctCount == 1,
            QuestionType.MultipleChoice => options.Count >= 2 && correctCount >= 1,
            QuestionType.TrueFalse => options.Count == 2
                                      && correctCount == 1
                                      && options.Any(o => string.Equals(o.Text.Trim(), "TRUE", StringComparison.OrdinalIgnoreCase))
                                      && options.Any(o => string.Equals(o.Text.Trim(), "FALSE", StringComparison.OrdinalIgnoreCase)),
            _ => false
        };
    }

    private void AddAttemptAnswers(uint attemptId, IEnumerable<Question> questions, QuizSubmissionScore score)
    {
        foreach (uint questionId in questions.Select(q => q.Id))
        {
            var answer = score.Answers[questionId];
            db.AttempterAnswers.Add(new AttempterAnswer {
                QuizAttemptId = attemptId,
                QuestionId = questionId,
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
}