using Backend.Models.Entities;

namespace Backend.Models.DTOs.Response;

// Přehled všech pokusů pro lektora: GET /api/quizzes/{quizId}/attempts
public sealed record QuizAttemptResponseDto(
    uint Id,
    uint QuizId,
    uint StudentId,
    string StudentUsername,
    string StudentEmail,
    DateTime StartedAtUtc,
    DateTime? SubmittedAtUtc,
    decimal ScorePercent,
    bool IsPassed);

public sealed record MyQuizAttemptResponseDto(
    uint Id,
    DateTime StartedAtUtc,
    DateTime? SubmittedAtUtc,
    decimal ScorePercent,
    bool IsPassed);

public sealed record QuizAttemptOptionResponseDto(
    uint Id,
    string Text,
    uint? ImageId,
    bool? IsCorrect,
    uint QuestionId);

public sealed record QuizAttemptQuestionResultDto(
    uint Id,
    string Text,
    uint? ImageId,
    QuestionType Type,
    ushort Points,
    ushort AwardedPoints,
    bool IsFullyCorrect,
    uint[]? SelectedOptionIds,
    QuizAttemptOptionResponseDto[] Options);

// Vyhodnocený i rozpracovaný pokus: GET /api/quizzes/attempt/{attemptId} i POST /api/quizzes/attempt/end
public sealed record QuizAttemptDetailResponseDto(
    uint Id,
    uint QuizId,
    string QuizTitle,
    decimal PassingThresholdPercent,
    uint StudentId,
    DateTime StartedAtUtc,
    DateTime? SubmittedAtUtc,
    decimal ScorePercent,
    bool IsPassed,
    Dictionary<uint, uint[]?> AnswerIdsByQuestionId,
    QuizAttemptQuestionResultDto[] Questions);