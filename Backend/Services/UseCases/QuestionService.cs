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

public sealed class QuestionService(AppDbContext db, ICurrentUser currentUser, IPaginationPolicy paginationPolicy, ILogger<QuestionService> logger, IAnswerShuffler answerShuffler, ICourseAuthorization courseAuthorization) : IQuestionService {
    public async Task<QuestionWithOptionsResponseDto> GetByIdAsync(uint questionId, CancellationToken ct)
    {
        var question = await db.Questions.AsNoTracking()
                           .Where(candidate => candidate.Id == questionId)
                           .Select(candidate => new {
                               candidate.Id,
                               candidate.Text,
                               candidate.ImageId,
                               candidate.Type,
                               candidate.Points,
                               candidate.QuizId,
                               candidate.Quiz.Section.CourseId,
                               candidate.Quiz.RandomizeAnswers
                           })
                           .FirstOrDefaultAsync(ct)
                       ?? throw ServiceException.NotFound(Resources.ErrorQuestionNotFound);

        await courseAuthorization.EnsureCanAccessAsync(question.CourseId, ct);

        var options = await db.AnswerOptions.AsNoTracking()
            .Where(option => option.QuestionId == questionId)
            .OrderBy(option => option.Id)
            .Select(option => new AnswerOptionResponseDto(option.Id, option.Text, option.ImageId, option.QuestionId))
            .ToArrayAsync(ct);

        if (question.RandomizeAnswers)
            answerShuffler.Shuffle(options);

        return new QuestionWithOptionsResponseDto(question.Id,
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
                                   q.Quiz.Section.CourseId,
                                   q.Quiz.RandomizeAnswers
                               })
                               .FirstOrDefaultAsync(ct)
                           ?? throw ServiceException.NotFound(Resources.ErrorQuestionNotFound);

        await courseAuthorization.EnsureCanAccessAsync(questionInfo.CourseId, ct);

        var (rawOptions, metadata) = await db.AnswerOptions.AsNoTracking()
            .Where(option => option.QuestionId == questionId)
            .Select(option => new {
                option.Id,
                option.Text,
                option.ImageId,
                option.QuestionId
            })
            .Filter(requestQuery.Filters)
            .OrderByProperty(requestQuery.Sorting)
            .ToPagedResultAsync(requestQuery, paginationPolicy.MaxUnpagedItems, ct);

        AnswerOptionResponseDto[] options = [.. rawOptions.Select(option => new AnswerOptionResponseDto(option.Id, option.Text, option.ImageId, option.QuestionId))];
        if (questionInfo.RandomizeAnswers && string.IsNullOrWhiteSpace(requestQuery.SortBy))
            answerShuffler.Shuffle(options);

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
            await EnsureValidImageFileAsync(imageId, Resources.ErrorAnswerOptionImageInvalidType, ct);

        var existingOptions = await db.AnswerOptions.AsNoTracking()
            .Where(option => option.QuestionId == questionId)
            .Select(option => new { option.Text, option.IsCorrect })
            .ToListAsync(ct);

        if (existingOptions.Count >= Question.MaxAnswerOptionsCount)
            throw ServiceException.BadRequest(Resources.ErrorQuestionMaxOptionsExceeded);

        string normalizedText = request.Text.Trim();
        if (existingOptions.Any(option => string.Equals(option.Text.Trim(), normalizedText, StringComparison.Ordinal)))
            throw ServiceException.BadRequest(Resources.ErrorQuestionDuplicateAnswerOptions);

        AnswerOption option = new() {
            Text = request.Text,
            ImageId = request.ImageId,
            IsCorrect = request.IsCorrect,
            QuestionId = questionId
        };
        db.AnswerOptions.Add(option);
        await db.SaveChangesAsync(ct);

        logger.AnswerOptionCreated(currentUser.Id, option.Id, questionId);
        return option.Id;
    }

    public async Task UpdateAnswerOptionAsync(uint questionId, uint optionId, UpdateAnswerOptionRequestDto request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageQuestionAsync(questionId, ct);
        await EnsureQuestionHasNoSubmittedAnswersAsync(questionId, ct);

        var option = await db.AnswerOptions.FirstOrDefaultAsync(candidate => candidate.Id == optionId && candidate.QuestionId == questionId, ct)
                     ?? throw ServiceException.NotFound(Resources.ErrorAnswerOptionNotFound);

        if (request.ImageId is {} imageId && request.ImageId != option.ImageId)
            await EnsureValidImageFileAsync(imageId, Resources.ErrorAnswerOptionImageInvalidType, ct);

        var siblingTexts = await db.AnswerOptions.AsNoTracking()
            .Where(candidate => candidate.QuestionId == questionId && candidate.Id != optionId)
            .Select(candidate => candidate.Text)
            .ToListAsync(ct);

        string normalizedText = request.Text.Trim();
        if (siblingTexts.Any(text => string.Equals(text.Trim(), normalizedText, StringComparison.Ordinal)))
            throw ServiceException.BadRequest(Resources.ErrorQuestionDuplicateAnswerOptions);

        option.Text = request.Text;
        option.ImageId = request.ImageId;
        option.IsCorrect = request.IsCorrect;
        await db.SaveChangesAsync(ct);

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
        if (!Enum.TryParse(request.Type, true, out QuestionType questionType) || !Enum.IsDefined(questionType))
            throw ServiceException.BadRequest(Resources.ErrorQuestionTypeInvalid);

        if (request.ImageId is {} imageId)
            await EnsureValidImageFileAsync(imageId, Resources.ErrorQuestionImageInvalidType, ct);

        Question question = new() {
            Text = request.Text,
            ImageId = request.ImageId,
            Type = questionType,
            Points = request.Points,
            QuizId = request.QuizId
        };

        db.Questions.Add(question);
        await db.SaveChangesAsync(ct);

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
            await courseAuthorization.EnsureQuizBelongsToCourseAsync(request.QuizId, courseId, ct);

        if (!Enum.TryParse(request.Type, true, out QuestionType questionType) || !Enum.IsDefined(questionType))
            throw ServiceException.BadRequest(Resources.ErrorQuestionTypeInvalid);

        if (request.ImageId is {} imageId && request.ImageId != question.ImageId)
            await EnsureValidImageFileAsync(imageId, Resources.ErrorQuestionImageInvalidType, ct);

        question.Text = request.Text;
        question.ImageId = request.ImageId;
        question.Type = questionType;
        question.Points = request.Points;
        question.QuizId = request.QuizId;
        await db.SaveChangesAsync(ct);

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

    private async Task EnsureQuestionHasNoSubmittedAnswersAsync(uint questionId, CancellationToken ct)
    {
        if (await db.AttempterAnswers.AsNoTracking().AnyAsync(answer => answer.QuestionId == questionId, ct))
        {
            logger.QuestionDeletionBlocked(questionId, currentUser.Id);
            throw ServiceException.Conflict(Resources.ErrorQuestionHasSubmittedAnswers);
        }
    }

    private async Task EnsureValidImageFileAsync(uint fileId, string invalidTypeError, CancellationToken ct)
    {
        var file = await db.StoredFiles.AsNoTracking()
                       .Where(candidate => candidate.Id == fileId)
                       .Select(candidate => new { candidate.ContentType })
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorStoredFileNotFound);

        if (!file.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            throw ServiceException.BadRequest(invalidTypeError);
    }
}