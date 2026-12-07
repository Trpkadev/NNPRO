using System.ComponentModel.DataAnnotations;
using Backend.Models.Entities;

namespace Backend.Models.DTOs.Request;

public sealed record CreateQuestionRequestDto(
    [Required] [MaxLength(2048)] string Text,
    [Range(1, uint.MaxValue)] uint? ImageId,
    [Required] [EnumDataType(typeof(QuestionType))] string Type,
    [Range(1, ushort.MaxValue)] ushort Points,
    [Range(1, uint.MaxValue)] uint QuizId);

public sealed record CreateAnswerOptionRequestDto(
    [Required] [MaxLength(1024)] string Text,
    [Range(1, uint.MaxValue)] uint? ImageId,
    bool IsCorrect);

public sealed record UpdateAnswerOptionRequestDto(
    [Required] [MaxLength(1024)] string Text,
    [Range(1, uint.MaxValue)] uint? ImageId,
    bool IsCorrect);