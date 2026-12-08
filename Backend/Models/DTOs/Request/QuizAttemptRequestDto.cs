using System.ComponentModel.DataAnnotations;

namespace Backend.Models.DTOs.Request;

public sealed record CreateQuizRequestDto(
    [Required] [MaxLength(128)] string Title,
    [Range(1, uint.MaxValue)] uint SectionId,
    [Range(1, ushort.MaxValue)] ushort? MaxAttempts,
    [Range(1, uint.MaxValue)] uint? TimeLimitSeconds,
    [Range(0, 100)] decimal PassingThresholdPercent,
    bool RandomizeQuestions,
    bool RandomizeAnswers);

public sealed record StartAttemptRequestDto(
    [Range(1, uint.MaxValue)] uint QuizId);

public sealed record EndAttemptRequestDto(
    [Range(1, uint.MaxValue)] uint AttemptId,
    [Required] [MaxLength(65_536)] string AnswersJson);