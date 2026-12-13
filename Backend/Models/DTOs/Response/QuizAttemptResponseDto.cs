using Backend.Extensions;
using Backend.Models.Entities;

namespace Backend.Models.DTOs.Response;

public sealed record QuizAttemptResponseDto(
    [property: Filterable] [property: Sortable] uint Id,
    [property: Filterable] [property: Sortable] uint QuizId,
    [property: Filterable] [property: Sortable] uint StudentId,
    [property: Filterable] [property: Sortable] string StudentUsername,
    [property: Filterable] [property: Sortable] string StudentEmail,
    [property: Filterable] [property: Sortable] DateTime StartedAtUtc,
    [property: Filterable] [property: Sortable] DateTime? SubmittedAtUtc,
    [property: Filterable] [property: Sortable] decimal ScorePercent,
    [property: Filterable] [property: Sortable] bool IsPassed);

public sealed record MyQuizAttemptResponseDto(
    [property: Filterable] [property: Sortable] uint Id,
    [property: Filterable] [property: Sortable] DateTime StartedAtUtc,
    [property: Filterable] [property: Sortable] DateTime? SubmittedAtUtc,
    [property: Filterable] [property: Sortable] decimal ScorePercent,
    [property: Filterable] [property: Sortable] bool IsPassed);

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