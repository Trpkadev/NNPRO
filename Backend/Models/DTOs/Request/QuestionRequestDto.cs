using System.ComponentModel.DataAnnotations;
using Backend.Models.Entities;

namespace Backend.Models.DTOs.Request;

public sealed record CreateQuestionRequestDto(
    [Required] [MaxLength(2048)] string Text,
    [Range(1, uint.MaxValue)] uint? ImageId,
    [EnumDataType(typeof(QuestionType))] QuestionType Type,
    [Range(1, ushort.MaxValue)] ushort Points,
    [Range(1, uint.MaxValue)] uint QuizId);

public abstract record AnswerOptionUpsertRequestDto(
    [Required] [MaxLength(1024)] string Text,
    [Range(1, uint.MaxValue)] uint? ImageId,
    bool IsCorrect);

public sealed record CreateAnswerOptionRequestDto(
    string Text,
    uint? ImageId,
    bool IsCorrect) : AnswerOptionUpsertRequestDto(Text, ImageId, IsCorrect);

public sealed record UpdateAnswerOptionRequestDto(
    string Text,
    uint? ImageId,
    bool IsCorrect) : AnswerOptionUpsertRequestDto(Text, ImageId, IsCorrect);