using Backend.Extensions;
using Backend.Models.Entities;

namespace Backend.Models.DTOs.Response;

public sealed record QuizAttemptResponseDto {
    [Filterable] [Sortable] public required uint Id { get; init; }
    [Filterable] [Sortable] public required uint QuizId { get; init; }
    [Filterable] [Sortable] public required uint AttempterId { get; init; }
    [Filterable] [Sortable] public required string AttempterUsername { get; init; }
    [Filterable] [Sortable] public required string AttempterEmail { get; init; }
    [Filterable] [Sortable] public required DateTime StartedAtUtc { get; init; }
    [Filterable] [Sortable] public required DateTime? SubmittedAtUtc { get; init; }
    [Filterable] [Sortable] public required decimal ScorePercent { get; init; }
    [Filterable] [Sortable] public required bool IsPassed { get; init; }
}

public sealed record MyQuizAttemptResponseDto {
    [Filterable] [Sortable] public required uint Id { get; init; }
    [Filterable] [Sortable] public required DateTime StartedAtUtc { get; init; }
    [Filterable] [Sortable] public required DateTime? SubmittedAtUtc { get; init; }
    [Filterable] [Sortable] public required decimal ScorePercent { get; init; }
    [Filterable] [Sortable] public required bool IsPassed { get; init; }
}

public sealed record QuizAttemptOptionResponseDto {
    public required uint Id { get; init; }
    public required string Text { get; init; }
    public required uint? ImageId { get; init; }
    public required bool? IsCorrect { get; init; }
    public required uint QuestionId { get; init; }
}

public sealed record QuizAttemptQuestionResultDto {
    public required uint Id { get; init; }
    public required string Text { get; init; }
    public required uint? ImageId { get; init; }
    public required QuestionType Type { get; init; }
    public required ushort Points { get; init; }
    public required ushort AwardedPoints { get; init; }
    public required bool IsFullyCorrect { get; init; }
    public required uint[]? SelectedOptionIds { get; init; }
    public required QuizAttemptOptionResponseDto[] Options { get; init; }
}

public sealed record QuizAttemptDetailResponseDto {
    public required uint Id { get; init; }
    public required uint QuizId { get; init; }
    public required string QuizTitle { get; init; }
    public required decimal PassingThresholdPercent { get; init; }
    public required uint AttempterId { get; init; }
    public required DateTime StartedAtUtc { get; init; }
    public required DateTime? SubmittedAtUtc { get; init; }
    public required decimal ScorePercent { get; init; }
    public required bool IsPassed { get; init; }
    public required Dictionary<uint, uint[]?> AnswerIdsByQuestionId { get; init; }
    public required QuizAttemptQuestionResultDto[] Questions { get; init; }
}