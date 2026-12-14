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

public sealed class QuestionService(AppDbContext db, ICurrentUser currentUser, IPaginationPolicy paginationPolicy, IOptions<BackgroundJobsOptions> config, TimeProvider timeProvider, ILogger<QuestionService> logger, ICourseAuthorization courseAuthorization, IQuizShuffler quizShuffler) : IQuestionService {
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
            .Select(option => new AnswerOptionEditorResponseDto {
                Id = option.Id,
                Text = option.Text,
                ImageId = option.ImageId,
                IsCorrect = option.IsCorrect,
                QuestionId = option.QuestionId
            })
            .ToArrayAsync(ct);

        return new QuestionEditorResponseDto {
            Id = question.Id,
            Text = question.Text,
            ImageId = question.ImageId,
            Type = question.Type,
            Points = question.Points,
            QuizId = question.QuizId,
            Options = options
        };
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
            .Select(option => new AnswerOptionResponseDto {
                Id = option.Id,
                Text = option.Text,
                ImageId = option.ImageId,
                QuestionId = option.QuestionId
            })
            .Filter(requestQuery.Filters);

        bool isInstructorOrAdmin = manageAuth == CourseAuthorizationResult.Allowed;
        bool hasExplicitSorting = !string.IsNullOrWhiteSpace(requestQuery.SortBy);
        uint shuffleKey = activeAttemptId ?? currentUser.Id;

        var (options, metadata) = questionInfo.RandomizeAnswers && !(isInstructorOrAdmin && hasExplicitSorting)
            ? await query.ToShuffledPagedResultAsync(
                option => option.Id,
                ids => quizShuffler.OrderOptions(ids, id => id, shuffleKey, questionId),
                requestQuery,
                paginationPolicy.MaxUnpagedItems,
                ct)
            : await query.OrderByProperty(requestQuery.Sorting)
                .ToPagedResultAsync(requestQuery, paginationPolicy.MaxUnpagedItems, ct);

        return (options, new Metadata(metadata, requestQuery));
    }

    public async Task<(AnswerOptionEditorResponseDto[] Options, Metadata metadata)> GetOptionsForEditorAsync(uint questionId, RequestQuery requestQuery, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageQuestionAsync(questionId, ct);
        var (options, metadata) = await db.AnswerOptions.AsNoTracking()
            .Where(option => option.QuestionId == questionId)
            .Select(option => new AnswerOptionEditorResponseDto {
                Id = option.Id,
                Text = option.Text,
                ImageId = option.ImageId,
                IsCorrect = option.IsCorrect,
                QuestionId = option.QuestionId
            })
            .Filter(requestQuery.Filters)
            .OrderByProperty(requestQuery.Sorting)
            .ToPagedResultAsync(requestQuery, paginationPolicy.MaxUnpagedItems, ct);

        return (options, new Metadata(metadata, requestQuery));
    }

    public async Task<uint> CreateAnswerOptionAsync(uint questionId, CreateAnswerOptionRequestDto request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageQuestionAsync(questionId, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (request.ImageId is {} imageId)
        {
            await EnsureAuthorizedImageFileAsync(imageId, Resources.ErrorAnswerOptionImageInvalidType, ct);
            await EnsureFileStillActiveAsync(imageId, transaction, ct);
        }

        var lockedQuestion = await db.Questions.FromSqlInterpolated($"SELECT * FROM Questions WHERE Id = {questionId} FOR UPDATE")
                                 .AsNoTracking()
                                 .Select(q => new { q.Id, q.Type, q.QuizId })
                                 .FirstOrDefaultAsync(ct)
                             ?? throw ServiceException.NotFound(Resources.ErrorQuestionNotFound);

        await EnsureQuestionCanBeModifiedAsync(questionId, lockedQuestion.QuizId, ct);

        var existingOptions = await db.AnswerOptions.AsNoTracking()
            .Where(o => o.QuestionId == questionId)
            .Select(o => new { o.Text, o.IsCorrect })
            .ToListAsync(ct);

        if (existingOptions.Count >= Question.MaxAnswerOptionsCount)
            throw ServiceException.BadRequest(Resources.ErrorQuestionMaxOptionsExceeded);

        var textComparison = lockedQuestion.Type == QuestionType.TrueFalse ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        string normalizedText = request.Text.Trim();
        if (existingOptions.Any(option => string.Equals(option.Text.Trim(), normalizedText, textComparison)))
            throw ServiceException.BadRequest(Resources.ErrorQuestionDuplicateAnswerOptions);

        ValidateOptionAgainstQuestionType(lockedQuestion.Type, [.. existingOptions.Select(o => (o.Text, o.IsCorrect)), (request.Text, request.IsCorrect)]);

        AnswerOption option = new() {
            Text = request.Text,
            ImageId = request.ImageId,
            IsCorrect = request.IsCorrect,
            QuestionId = questionId
        };
        db.AnswerOptions.Add(option);
        await db.SaveChangesAsync(ct);

        await transaction.CommitAsync(ct);

        logger.AnswerOptionCreated(currentUser.Id, option.Id, questionId);
        return option.Id;
    }

    public async Task UpdateAnswerOptionAsync(uint questionId, uint optionId, UpdateAnswerOptionRequestDto request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageQuestionAsync(questionId, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (request.ImageId is {} requestedImageId)
            await EnsureFileStillActiveAsync(requestedImageId, transaction, ct);

        var lockedQuestion = await db.Questions.FromSqlInterpolated($"SELECT * FROM Questions WHERE Id = {questionId} FOR UPDATE")
                                 .AsNoTracking()
                                 .Select(q => new { q.Id, q.Type, q.QuizId })
                                 .FirstOrDefaultAsync(ct)
                             ?? throw ServiceException.NotFound(Resources.ErrorQuestionNotFound);

        await EnsureQuestionCanBeModifiedAsync(questionId, lockedQuestion.QuizId, ct);

        var option = await db.AnswerOptions.FirstOrDefaultAsync(candidate => candidate.Id == optionId && candidate.QuestionId == questionId, ct)
                     ?? throw ServiceException.NotFound(Resources.ErrorAnswerOptionNotFound);

        if (request.ImageId is {} imageId && imageId != option.ImageId)
            await EnsureAuthorizedImageFileAsync(imageId, Resources.ErrorAnswerOptionImageInvalidType, ct);

        var siblings = await db.AnswerOptions.AsNoTracking()
            .Where(candidate => candidate.QuestionId == questionId && candidate.Id != optionId)
            .Select(candidate => new { candidate.Text, candidate.IsCorrect })
            .ToListAsync(ct);

        var textComparison = lockedQuestion.Type == QuestionType.TrueFalse ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        string normalizedText = request.Text.Trim();
        if (siblings.Any(sibling => string.Equals(sibling.Text.Trim(), normalizedText, textComparison)))
            throw ServiceException.BadRequest(Resources.ErrorQuestionDuplicateAnswerOptions);

        ValidateOptionAgainstQuestionType(lockedQuestion.Type, [.. siblings.Select(o => (o.Text, o.IsCorrect)), (request.Text, request.IsCorrect)]);

        option.Text = request.Text;
        option.ImageId = request.ImageId;
        option.IsCorrect = request.IsCorrect;
        await db.SaveChangesAsync(ct);

        await transaction.CommitAsync(ct);

        logger.AnswerOptionUpdated(currentUser.Id, option.Id, questionId);
    }

    public async Task DeleteAnswerOptionAsync(uint questionId, uint optionId, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageQuestionAsync(questionId, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var lockedQuestion = await db.Questions.FromSqlInterpolated($"SELECT * FROM Questions WHERE Id = {questionId} FOR UPDATE")
                                 .AsNoTracking()
                                 .Select(q => new { q.Id, q.QuizId })
                                 .FirstOrDefaultAsync(ct)
                             ?? throw ServiceException.NotFound(Resources.ErrorQuestionNotFound);

        await EnsureQuestionCanBeModifiedAsync(questionId, lockedQuestion.QuizId, ct);

        int deleted = await db.AnswerOptions.Where(option => option.Id == optionId && option.QuestionId == questionId)
            .ExecuteDeleteAsync(ct);
        if (deleted == 0)
            throw ServiceException.NotFound(Resources.ErrorAnswerOptionNotFound);

        await transaction.CommitAsync(ct);

        logger.AnswerOptionDeleted(currentUser.Id, optionId, questionId);
    }

    public async Task<uint> CreateAsync(CreateQuestionRequestDto request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageQuizAsync(request.QuizId, ct);
        if (!Enum.IsDefined(request.Type))
            throw ServiceException.BadRequest(Resources.ErrorQuestionTypeInvalid);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (request.ImageId is {} imageId)
        {
            await EnsureAuthorizedImageFileAsync(imageId, Resources.ErrorQuestionImageInvalidType, ct);
            await EnsureFileStillActiveAsync(imageId, transaction, ct);
        }

        await EnsureQuizHasNoAttemptsAsync(request.QuizId, ct);

        bool quizExists = await db.Quizzes.FromSqlInterpolated($"SELECT * FROM Quizzes WHERE Id = {request.QuizId} FOR UPDATE")
            .AsNoTracking()
            .AnyAsync(ct);
        if (!quizExists)
            throw ServiceException.NotFound(Resources.ErrorQuizNotFound);

        Question question = new() {
            Text = request.Text,
            ImageId = request.ImageId,
            Type = request.Type,
            Points = request.Points,
            QuizId = request.QuizId
        };

        db.Questions.Add(question);
        await db.SaveChangesAsync(ct);

        await transaction.CommitAsync(ct);

        logger.QuestionCreated(currentUser.Id, question.Id, question.QuizId);
        return question.Id;
    }

    public async Task UpdateAsync(uint questionId, UpdateQuestionRequestDto request, CancellationToken ct)
    {
        uint courseId = await db.Questions.AsNoTracking()
                            .Where(candidate => candidate.Id == questionId)
                            .Select(candidate => (uint?)candidate.Quiz.Section.CourseId)
                            .FirstOrDefaultAsync(ct)
                        ?? throw ServiceException.NotFound(Resources.ErrorQuestionNotFound);

        await courseAuthorization.EnsureCanManageAsync(courseId, ct);

        if (!Enum.IsDefined(request.Type))
            throw ServiceException.BadRequest(Resources.ErrorQuestionTypeInvalid);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (request.ImageId is {} requestedImageId)
            await EnsureFileStillActiveAsync(requestedImageId, transaction, ct);

        var question = await db.Questions.FromSqlInterpolated($"SELECT * FROM Questions WHERE Id = {questionId} FOR UPDATE")
                           .FirstOrDefaultAsync(ct)
                       ?? throw ServiceException.NotFound(Resources.ErrorQuestionNotFound);

        if (request.ImageId is {} imageId && imageId != question.ImageId)
            await EnsureAuthorizedImageFileAsync(imageId, Resources.ErrorQuestionImageInvalidType, ct);

        await EnsureQuestionCanBeModifiedAsync(questionId, question.QuizId, ct);

        if (question.QuizId != request.QuizId)
        {
            await courseAuthorization.EnsureQuizBelongsToCourseAsync(request.QuizId, courseId, ct);
            bool targetQuizExists = await db.Quizzes.FromSqlInterpolated($"SELECT * FROM Quizzes WHERE Id = {request.QuizId} FOR UPDATE")
                .AsNoTracking()
                .AnyAsync(ct);
            if (!targetQuizExists)
                throw ServiceException.NotFound(Resources.ErrorQuizNotFound);

            await EnsureQuizHasNoAttemptsAsync(request.QuizId, ct);
        }

        var existingOptions = await db.AnswerOptions.AsNoTracking()
            .Where(option => option.QuestionId == questionId)
            .Select(option => new { option.Text, option.IsCorrect })
            .ToListAsync(ct);

        if (existingOptions.Count > 0)
            ValidateOptionAgainstQuestionType(request.Type, [.. existingOptions.Select(o => (o.Text, o.IsCorrect))]);

        question.Text = request.Text;
        question.ImageId = request.ImageId;
        question.Type = request.Type;
        question.Points = request.Points;
        question.QuizId = request.QuizId;
        await db.SaveChangesAsync(ct);

        await transaction.CommitAsync(ct);

        logger.QuestionUpdated(currentUser.Id, question.Id, question.QuizId);
    }

    public async Task DeleteAsync(uint questionId, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageQuestionAsync(questionId, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var lockedQuestion = await db.Questions.FromSqlInterpolated($"SELECT * FROM Questions WHERE Id = {questionId} FOR UPDATE")
                                 .AsNoTracking()
                                 .Select(q => new { q.Id, q.QuizId })
                                 .FirstOrDefaultAsync(ct)
                             ?? throw ServiceException.NotFound(Resources.ErrorQuestionNotFound);

        await EnsureQuestionCanBeModifiedAsync(questionId, lockedQuestion.QuizId, ct);

        await db.Questions.Where(question => question.Id == questionId)
            .ExecuteDeleteAsync(ct);

        await transaction.CommitAsync(ct);
        logger.QuestionDeleted(currentUser.Id, questionId);
    }

    private static void ValidateOptionAgainstQuestionType(QuestionType type, IReadOnlyCollection<(string Text, bool IsCorrect)> options)
    {
        int correctCount = options.Count(o => o.IsCorrect);

        switch (type)
        {
            case QuestionType.SingleChoice:
                if (correctCount > 1)
                    throw ServiceException.BadRequest(Resources.ErrorQuestionSingleChoiceExactOneCorrectAnswer);

                break;

            case QuestionType.MultipleChoice:
                break;

            case QuestionType.TrueFalse:
                if (options.Count > 2
                    || options.Any(o => !string.Equals(o.Text.Trim(), "TRUE", StringComparison.OrdinalIgnoreCase) && !string.Equals(o.Text.Trim(), "FALSE", StringComparison.OrdinalIgnoreCase))
                    || options.Select(o => o.Text.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != options.Count)
                    throw ServiceException.BadRequest(Resources.ErrorQuestionTrueFalseOptionsInvalid);
                if (correctCount > 1)
                    throw ServiceException.BadRequest(Resources.ErrorQuestionTrueFalseExactOneCorrectAnswer);

                break;

            default:
                throw ServiceException.BadRequest(Resources.ErrorQuestionTypeInvalid);
        }
    }

    private async Task EnsureQuizHasNoAttemptsAsync(uint quizId, CancellationToken ct)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var attempts = await db.QuizAttempts.AsNoTracking()
            .Where(attempt => attempt.QuizId == quizId && attempt.Attempter.Role == UserRole.Student)
            .Select(attempt => new { attempt.SubmittedAtUtc, attempt.StartedAtUtc, attempt.Quiz.TimeLimitSeconds })
            .ToArrayAsync(ct);

        if (attempts.Length == 0)
            return;

        if (attempts.Any(attempt => attempt.SubmittedAtUtc == null && !QuizAttemptPolicy.IsExpired(attempt.StartedAtUtc, attempt.TimeLimitSeconds, nowUtc, config.Value)))
            throw ServiceException.Conflict(Resources.ErrorActiveAttempt);

        throw ServiceException.Conflict(Resources.ErrorQuizHasAttempts);
    }

    private async Task EnsureQuestionCanBeModifiedAsync(uint questionId, uint quizId, CancellationToken ct)
    {
        if (await db.AttempterAnswers.AsNoTracking().AnyAsync(answer => answer.QuestionId == questionId && answer.QuizAttempt.Attempter.Role == UserRole.Student, ct))
        {
            logger.QuestionDeletionBlocked(questionId, currentUser.Id);
            throw ServiceException.Conflict(Resources.ErrorQuestionHasSubmittedAnswers);
        }

        await EnsureQuizHasNoAttemptsAsync(quizId, ct);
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