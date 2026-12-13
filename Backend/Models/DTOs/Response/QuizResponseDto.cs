using Backend.Extensions;

namespace Backend.Models.DTOs.Response;

public sealed record QuizSummaryResponseDto(
    [property: Filterable] [property: Sortable] uint Id,
    [property: Filterable] [property: Sortable] string Title,
    [property: Filterable] [property: Sortable] ushort? MaxAttempts,
    [property: Filterable] [property: Sortable] uint? TimeLimitSeconds,
    [property: Filterable] [property: Sortable] decimal PassingThresholdPercent,
    [property: Filterable] [property: Sortable] uint SectionId,
    [property: Filterable] [property: Sortable] int QuestionsCount,
    [property: Filterable] [property: Sortable] int MyAttemptsCount,
    [property: Filterable] [property: Sortable] decimal? BestScorePercent,
    [property: Filterable] [property: Sortable] bool IsPassed);

public record QuizResponseDto(
    uint Id,
    string Title,
    ushort? MaxAttempts,
    uint? TimeLimitSeconds,
    decimal PassingThresholdPercent,
    bool RandomizeQuestions,
    bool RandomizeAnswers,
    uint SectionId,
    string SectionTitle,
    uint CourseId,
    QuestionWithOptionsResponseDto[] Questions,
    MyQuizAttemptResponseDto[] MyAttempts);

public sealed record QuizEditorResponseDto(
    uint Id,
    string Title,
    ushort? MaxAttempts,
    uint? TimeLimitSeconds,
    decimal PassingThresholdPercent,
    bool RandomizeQuestions,
    bool RandomizeAnswers,
    uint SectionId,
    QuestionEditorResponseDto[] Questions);