using Backend.Extensions;

namespace Backend.Models.DTOs.Response;

public sealed record QuizSummaryResponseDto {
    [Filterable] [Sortable] public required uint Id { get; init; }
    [Filterable] [Sortable] public required string Title { get; init; }
    [Filterable] [Sortable] public required ushort? MaxAttempts { get; init; }
    [Filterable] [Sortable] public required uint? TimeLimitSeconds { get; init; }
    [Filterable] [Sortable] public required decimal PassingThresholdPercent { get; init; }
    [Filterable] [Sortable] public required uint SectionId { get; init; }
    [Filterable] [Sortable] public required int QuestionsCount { get; init; }
    [Filterable] [Sortable] public required int MyAttemptsCount { get; init; }
    [Filterable] [Sortable] public required decimal? BestScorePercent { get; init; }
    [Filterable] [Sortable] public required bool IsPassed { get; init; }
}

public sealed record QuizResponseDto {
    public required uint Id { get; init; }
    public required string Title { get; init; }
    public required ushort? MaxAttempts { get; init; }
    public required uint? TimeLimitSeconds { get; init; }
    public required decimal PassingThresholdPercent { get; init; }
    public required bool RandomizeQuestions { get; init; }
    public required bool RandomizeAnswers { get; init; }
    public required uint SectionId { get; init; }
    public required string SectionTitle { get; init; }
    public required uint CourseId { get; init; }
    public required QuestionWithOptionsResponseDto[] Questions { get; init; }
    public required MyQuizAttemptResponseDto[] MyAttempts { get; init; }
}

public sealed record QuizEditorResponseDto {
    public required uint Id { get; init; }
    public required string Title { get; init; }
    public required ushort? MaxAttempts { get; init; }
    public required uint? TimeLimitSeconds { get; init; }
    public required decimal PassingThresholdPercent { get; init; }
    public required bool RandomizeQuestions { get; init; }
    public required bool RandomizeAnswers { get; init; }
    public required uint SectionId { get; init; }
    public required QuestionEditorResponseDto[] Questions { get; init; }
}