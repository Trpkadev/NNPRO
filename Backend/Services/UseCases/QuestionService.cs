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
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;

namespace Backend.Services.UseCases;

public sealed class QuestionService(AppDbContext db, ICurrentUser currentUser, IPaginationPolicy paginationPolicy, IOptions<Config> config, TimeProvider timeProvider, ILogger<QuestionService> logger, ICourseAuthorization courseAuthorization) : IQuestionService {
    public async Task<QuestionEditorResponseDto> GetByIdAsync(uint questionId, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageQuestionAsync(questionId, ct);

        var question = await db.Questions.AsNoTracking()
                           .Where(candidate => candidate.Id == questionId)
                           .Select(candidate => new {
                               candidate.Id,
                               candidate.Text,
                               candidate.ImageId,
                               candidate.Type,
                               candidate.Points,
                               candidate.QuizId
                           })
                           .FirstOrDefaultAsync(ct)
                       ?? throw ServiceException.NotFound(Resources.ErrorQuestionNotFound);

        var options = await db.AnswerOptions.AsNoTracking()
            .Where(option => option.QuestionId == questionId)
            .OrderBy(option => option.Id)
            .Select(option => new AnswerOptionEditorResponseDto(option.Id, option.Text, option.ImageId, option.IsCorrect, option.QuestionId))
            .ToArrayAsync(ct);

        return new QuestionEditorResponseDto(
            question.Id,
            question.Text,
            question.ImageId,
            question.Type,
            question.Points,
            question.QuizId,
            options);
    }

    public async Task<(AnswerOptionResponseDto[] Options, Metadata metadata)> GetOptionsAsync(uint questionId, RequestQuery requestQuery, CancellationToken ct)
    {
        var questionInfo = await db.Questions.AsNoTracking()
                               .Where(q => q.Id == questionId)
                               .Select(q => new {
                                   q.QuizId,
                                   q.Quiz.TimeLimitSeconds,
                                   q.Quiz.Section.CourseId,
                                   q.Quiz.RandomizeAnswers
                               })
                               .FirstOrDefaultAsync(ct)
                           ?? throw ServiceException.NotFound(Resources.ErrorQuestionNotFound);

        var manageAuth = await courseAuthorization.CheckManageAsync(questionInfo.CourseId, ct);
        uint? activeAttemptId = null;
        if (manageAuth != CourseAuthorizationResult.Allowed)
        {
            await courseAuthorization.EnsureCanAccessAsync(questionInfo.CourseId, ct);
            activeAttemptId = await GetActiveAttemptIdAsync(questionInfo.QuizId, questionInfo.TimeLimitSeconds, ct)
                              ?? throw ServiceException.Forbidden(Resources.ErrorQuizActiveAttemptRequired);
        }

        var query = db.AnswerOptions.AsNoTracking()
            .Where(option => option.QuestionId == questionId)
            .Select(option => new {
                option.Id,
                option.Text,
                option.ImageId,
                option.QuestionId
            })
            .Filter(requestQuery.Filters);

        if (questionInfo.RandomizeAnswers && string.IsNullOrWhiteSpace(requestQuery.SortBy))
        {
            long optionSeed = ((activeAttemptId ?? currentUser.Id) * 1103515245L + questionId * 22695477L + 12345L) % 2147483647L;
            query = query.OrderBy(option => (option.Id % 2147483647L * 2654435761L + optionSeed) % 2147483647L);
        }
        else
            query = query.OrderByProperty(requestQuery.Sorting);

        var (rawOptions, metadata) = await query.ToPagedResultAsync(requestQuery, paginationPolicy.MaxUnpagedItems, ct);

        AnswerOptionResponseDto[] options = [.. rawOptions.Select(option => new AnswerOptionResponseDto(option.Id, option.Text, option.ImageId, option.QuestionId))];
        return (options, new Metadata(metadata, requestQuery));
    }

    public async Task<(AnswerOptionEditorResponseDto[] Options, Metadata metadata)> GetOptionsForEditorAsync(uint questionId, RequestQuery requestQuery, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageQuestionAsync(questionId, ct);
        var (rawOptions, metadata) = await db.AnswerOptions.AsNoTracking()
            .Where(option => option.QuestionId == questionId)
            .Select(option => new {
                option.Id,
                option.Text,
                option.ImageId,
                option.IsCorrect,
                option.QuestionId
            })
            .Filter(requestQuery.Filters)
            .OrderByProperty(requestQuery.Sorting)
            .ToPagedResultAsync(requestQuery, paginationPolicy.MaxUnpagedItems, ct);

        AnswerOptionEditorResponseDto[] options = [.. rawOptions.Select(option => new AnswerOptionEditorResponseDto(option.Id, option.Text, option.ImageId, option.IsCorrect, option.QuestionId))];
        return (options, new Metadata(metadata, requestQuery));
    }

    public async Task<uint> CreateAnswerOptionAsync(uint questionId, CreateAnswerOptionRequestDto request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageQuestionAsync(questionId, ct);
        await EnsureQuestionHasNoSubmittedAnswersAsync(questionId, ct);

        if (request.ImageId is {} imageId)
            await EnsureAuthorizedImageFileAsync(imageId, Resources.ErrorAnswerOptionImageInvalidType, ct);

        var questionState = await db.Questions.AsNoTracking()
                                .Where(q => q.Id == questionId)
                                .Select(q => new {
                                    q.Type,
                                    Options = q.AnswerOptions.Select(o => new { o.Text, o.IsCorrect }).ToList()
                                })
                                .FirstOrDefaultAsync(ct)
                            ?? throw ServiceException.NotFound(Resources.ErrorQuestionNotFound);

        if (questionState.Options.Count >= Question.MaxAnswerOptionsCount)
            throw ServiceException.BadRequest(Resources.ErrorQuestionMaxOptionsExceeded);

        string normalizedText = request.Text.Trim();
        if (questionState.Options.Any(option => string.Equals(option.Text.Trim(), normalizedText, StringComparison.Ordinal)))
            throw ServiceException.BadRequest(Resources.ErrorQuestionDuplicateAnswerOptions);

        ValidateOptionAgainstQuestionType(questionState.Type, [.. questionState.Options.Select(o => (o.Text, o.IsCorrect)), (request.Text, request.IsCorrect)], false);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        AnswerOption option = new() {
            Text = request.Text,
            ImageId = request.ImageId,
            IsCorrect = request.IsCorrect,
            QuestionId = questionId
        };
        db.AnswerOptions.Add(option);
        await db.SaveChangesAsync(ct);

        if (request.ImageId is {} attachedImageId)
            await EnsureFileStillActiveAsync(attachedImageId, transaction, ct);

        await transaction.CommitAsync(ct);

        logger.AnswerOptionCreated(currentUser.Id, option.Id, questionId);
        return option.Id;
    }

    public async Task UpdateAnswerOptionAsync(uint questionId, uint optionId, UpdateAnswerOptionRequestDto request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageQuestionAsync(questionId, ct);
        await EnsureQuestionHasNoSubmittedAnswersAsync(questionId, ct);

        var option = await db.AnswerOptions.FirstOrDefaultAsync(candidate => candidate.Id == optionId && candidate.QuestionId == questionId, ct)
                     ?? throw ServiceException.NotFound(Resources.ErrorAnswerOptionNotFound);

        bool imageChanged = request.ImageId is {} imageId && imageId != option.ImageId;
        if (imageChanged)
            await EnsureAuthorizedImageFileAsync(request.ImageId!.Value, Resources.ErrorAnswerOptionImageInvalidType, ct);

        var questionState = await db.Questions.AsNoTracking()
                                .Where(q => q.Id == questionId)
                                .Select(q => new {
                                    q.Type,
                                    Siblings = q.AnswerOptions
                                        .Where(candidate => candidate.Id != optionId)
                                        .Select(candidate => new { candidate.Text, candidate.IsCorrect })
                                        .ToList()
                                })
                                .FirstOrDefaultAsync(ct)
                            ?? throw ServiceException.NotFound(Resources.ErrorQuestionNotFound);

        string normalizedText = request.Text.Trim();
        if (questionState.Siblings.Any(sibling => string.Equals(sibling.Text.Trim(), normalizedText, StringComparison.Ordinal)))
            throw ServiceException.BadRequest(Resources.ErrorQuestionDuplicateAnswerOptions);

        ValidateOptionAgainstQuestionType(questionState.Type, [.. questionState.Siblings.Select(o => (o.Text, o.IsCorrect)), (request.Text, request.IsCorrect)], false);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        option.Text = request.Text;
        option.ImageId = request.ImageId;
        option.IsCorrect = request.IsCorrect;
        await db.SaveChangesAsync(ct);

        if (imageChanged)
            await EnsureFileStillActiveAsync(request.ImageId!.Value, transaction, ct);

        await transaction.CommitAsync(ct);

        logger.AnswerOptionUpdated(currentUser.Id, option.Id, questionId);
    }

    public async Task DeleteAnswerOptionAsync(uint questionId, uint optionId, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageQuestionAsync(questionId, ct);
        await EnsureQuestionHasNoSubmittedAnswersAsync(questionId, ct);

        int deleted = await db.AnswerOptions.Where(option => option.Id == optionId && option.QuestionId == questionId)
            .ExecuteDeleteAsync(ct);
        if (deleted == 0)
            throw ServiceException.NotFound(Resources.ErrorAnswerOptionNotFound);

        logger.AnswerOptionDeleted(currentUser.Id, optionId, questionId);
    }

    public async Task<uint> CreateAsync(CreateQuestionRequestDto request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageQuizAsync(request.QuizId, ct);
        await EnsureQuizHasNoActiveAttemptsAsync(request.QuizId, ct);
        if (!Enum.IsDefined(request.Type))
            throw ServiceException.BadRequest(Resources.ErrorQuestionTypeInvalid);

        if (request.ImageId is {} imageId)
            await EnsureAuthorizedImageFileAsync(imageId, Resources.ErrorQuestionImageInvalidType, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        Question question = new() {
            Text = request.Text,
            ImageId = request.ImageId,
            Type = request.Type,
            Points = request.Points,
            QuizId = request.QuizId
        };

        db.Questions.Add(question);
        await db.SaveChangesAsync(ct);

        if (request.ImageId is {} attachedImageId)
            await EnsureFileStillActiveAsync(attachedImageId, transaction, ct);

        await transaction.CommitAsync(ct);

        logger.QuestionCreated(currentUser.Id, question.Id, question.QuizId);
        return question.Id;
    }

    public async Task UpdateAsync(uint questionId, CreateQuestionRequestDto request, CancellationToken ct)
    {
        var question = await db.Questions.Include(candidate => candidate.AnswerOptions)
                           .AsSplitQuery()
                           .FirstOrDefaultAsync(candidate => candidate.Id == questionId, ct)
                       ?? throw ServiceException.NotFound(Resources.ErrorQuestionNotFound);

        uint courseId = await db.Quizzes.AsNoTracking()
            .Where(quiz => quiz.Id == question.QuizId)
            .Select(quiz => quiz.Section.CourseId)
            .FirstAsync(ct);

        await courseAuthorization.EnsureCanManageAsync(courseId, ct);

        await EnsureQuestionHasNoSubmittedAnswersAsync(questionId, ct);

        if (question.QuizId != request.QuizId)
        {
            await courseAuthorization.EnsureQuizBelongsToCourseAsync(request.QuizId, courseId, ct);
            await EnsureQuizHasNoActiveAttemptsAsync(request.QuizId, ct);
        }

        if (!Enum.IsDefined(request.Type))
            throw ServiceException.BadRequest(Resources.ErrorQuestionTypeInvalid);

        if (question.AnswerOptions.Count > 0)
            ValidateOptionAgainstQuestionType(request.Type, [.. question.AnswerOptions.Select(o => (o.Text, o.IsCorrect))], false);

        bool imageChanged = request.ImageId is {} imageId && imageId != question.ImageId;
        if (imageChanged)
            await EnsureAuthorizedImageFileAsync(request.ImageId!.Value, Resources.ErrorQuestionImageInvalidType, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        question.Text = request.Text;
        question.ImageId = request.ImageId;
        question.Type = request.Type;
        question.Points = request.Points;
        question.QuizId = request.QuizId;
        await db.SaveChangesAsync(ct);

        if (imageChanged)
            await EnsureFileStillActiveAsync(request.ImageId!.Value, transaction, ct);

        await transaction.CommitAsync(ct);

        logger.QuestionUpdated(currentUser.Id, question.Id, question.QuizId);
    }

    public async Task DeleteAsync(uint questionId, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageQuestionAsync(questionId, ct);

        await EnsureQuestionHasNoSubmittedAnswersAsync(questionId, ct);

        await db.Questions.Where(question => question.Id == questionId)
            .ExecuteDeleteAsync(ct);
        logger.QuestionDeleted(currentUser.Id, questionId);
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

    private async Task EnsureQuizHasNoActiveAttemptsAsync(uint quizId, CancellationToken ct)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var openAttempts = await db.QuizAttempts.AsNoTracking()
            .Where(attempt => attempt.QuizId == quizId && attempt.SubmittedAtUtc == null)
            .Select(attempt => new { attempt.StartedAtUtc, attempt.Quiz.TimeLimitSeconds })
            .ToArrayAsync(ct);

        if (openAttempts.Any(attempt => !QuizAttemptPolicy.IsExpired(attempt.StartedAtUtc, attempt.TimeLimitSeconds, nowUtc, config.Value)))
            throw ServiceException.Conflict(Resources.ErrorActiveAttempt);
    }

    private static void ValidateOptionAgainstQuestionType(QuestionType type, IReadOnlyCollection<(string Text, bool IsCorrect)> options, bool isFinal)
    {
        int correctCount = options.Count(o => o.IsCorrect);

        switch (type)
        {
            case QuestionType.SingleChoice:
                if (correctCount > 1 || isFinal && correctCount != 1)
                    throw ServiceException.BadRequest(Resources.ErrorQuestionSingleChoiceExactOneCorrectAnswer);
                if (isFinal && options.Count < 2)
                    throw ServiceException.BadRequest(Resources.ErrorQuestionSingleChoiceMinOptions);

                break;

            case QuestionType.MultipleChoice:
                switch (isFinal)
                {
                    case true when options.Count < 2:
                        throw ServiceException.BadRequest(Resources.ErrorQuestionMultipleChoiceMinOptions);

                    case true when correctCount < 1:
                        throw ServiceException.BadRequest(Resources.ErrorQuestionMultipleChoiceMinCorrectAnswers);
                }

                break;

            case QuestionType.TrueFalse:
                if (options.Count > 2 || options.Any(o => !string.Equals(o.Text.Trim(), "TRUE", StringComparison.OrdinalIgnoreCase) && !string.Equals(o.Text.Trim(), "FALSE", StringComparison.OrdinalIgnoreCase)) || isFinal && (options.Count != 2 || !options.Any(o => string.Equals(o.Text.Trim(), "TRUE", StringComparison.OrdinalIgnoreCase)) || !options.Any(o => string.Equals(o.Text.Trim(), "FALSE", StringComparison.OrdinalIgnoreCase))))
                    throw ServiceException.BadRequest(Resources.ErrorQuestionTrueFalseOptionsInvalid);
                if (correctCount > 1 || isFinal && correctCount != 1)
                    throw ServiceException.BadRequest(Resources.ErrorQuestionTrueFalseExactOneCorrectAnswer);

                break;

            default:
                throw ServiceException.BadRequest(Resources.ErrorQuestionTypeInvalid);
        }
    }

    private async Task EnsureQuestionHasNoSubmittedAnswersAsync(uint questionId, CancellationToken ct)
    {
        if (await db.AttempterAnswers.AsNoTracking().AnyAsync(answer => answer.QuestionId == questionId, ct))
        {
            logger.QuestionDeletionBlocked(questionId, currentUser.Id);
            throw ServiceException.Conflict(Resources.ErrorQuestionHasSubmittedAnswers);
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var openAttempts = await db.QuizAttempts.AsNoTracking()
            .Where(attempt => attempt.SubmittedAtUtc == null && attempt.Quiz.Questions.Any(q => q.Id == questionId))
            .Select(attempt => new { attempt.StartedAtUtc, attempt.Quiz.TimeLimitSeconds })
            .ToArrayAsync(ct);

        if (openAttempts.Any(attempt => !QuizAttemptPolicy.IsExpired(attempt.StartedAtUtc, attempt.TimeLimitSeconds, nowUtc, config.Value)))
            throw ServiceException.Conflict(Resources.ErrorActiveAttempt);
    }

    private async Task EnsureAuthorizedImageFileAsync(uint fileId, string invalidTypeError, CancellationToken ct)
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

        if (!file.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            throw ServiceException.BadRequest(invalidTypeError);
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