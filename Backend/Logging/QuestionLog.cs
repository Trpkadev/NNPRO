namespace Backend.Logging;

internal static partial class QuestionLog {
    [LoggerMessage(
        EventId = 5002,
        Level = LogLevel.Information,
        Message = "User {UserId} created question {QuestionId} in quiz {QuizId}")]
    public static partial void QuestionCreated(this ILogger logger, uint userId, uint questionId, uint quizId);

    [LoggerMessage(
        EventId = 5003,
        Level = LogLevel.Information,
        Message = "User {UserId} updated question {QuestionId} (QuizId: {QuizId})")]
    public static partial void QuestionUpdated(this ILogger logger, uint userId, uint questionId, uint quizId);

    [LoggerMessage(
        EventId = 5004,
        Level = LogLevel.Information,
        Message = "User {UserId} deleted question {QuestionId}")]
    public static partial void QuestionDeleted(this ILogger logger, uint userId, uint questionId);

    [LoggerMessage(
        EventId = 5005,
        Level = LogLevel.Warning,
        Message = "Blocked deletion of question {QuestionId} by user {UserId}: question has submitted answers")]
    public static partial void QuestionDeletionBlocked(this ILogger logger, uint questionId, uint userId);

    [LoggerMessage(
        EventId = 5006,
        Level = LogLevel.Information,
        Message = "User {UserId} created answer option {OptionId} for question {QuestionId}")]
    public static partial void AnswerOptionCreated(this ILogger logger, uint userId, uint optionId, uint questionId);

    [LoggerMessage(
        EventId = 5007,
        Level = LogLevel.Information,
        Message = "User {UserId} updated answer option {OptionId} on question {QuestionId}")]
    public static partial void AnswerOptionUpdated(this ILogger logger, uint userId, uint optionId, uint questionId);

    [LoggerMessage(
        EventId = 5008,
        Level = LogLevel.Information,
        Message = "User {UserId} deleted answer option {OptionId} from question {QuestionId}")]
    public static partial void AnswerOptionDeleted(this ILogger logger, uint userId, uint optionId, uint questionId);
}