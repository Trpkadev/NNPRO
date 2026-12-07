using Backend.Models.Entities;

namespace Backend.Models.DTOs.Response;

public sealed record QuestionResponseDto(
    uint Id,
    string Text,
    uint? ImageId,
    QuestionType Type,
    ushort Points,
    uint QuizId);

public sealed record AnswerOptionResponseDto(
    uint Id,
    string Text,
    uint? ImageId,
    uint QuestionId);

public sealed record AnswerOptionEditorResponseDto(
    uint Id,
    string Text,
    uint? ImageId,
    bool IsCorrect,
    uint QuestionId);