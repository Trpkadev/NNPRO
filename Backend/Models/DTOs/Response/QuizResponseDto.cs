namespace Backend.Models.DTOs.Response;

// Položka kvízu v osnově kurzu a v GET /api/sections/{sectionId}/quizzes
public sealed record QuizSummaryResponseDto(
    uint Id,
    string Title,
    ushort? MaxAttempts,
    uint? TimeLimitSeconds,
    decimal PassingThresholdPercent,
    uint SectionId,
    int QuestionsCount,
    int MyAttemptsCount,
    decimal? BestScorePercent,
    bool IsPassed);

// Detail kvízu pro studenta: GET /api/quizzes/{quizId}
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

// Detail kvízu pro lektora: GET /api/quizzes/{quizId}/editor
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