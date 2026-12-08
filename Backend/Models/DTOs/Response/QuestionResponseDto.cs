using Backend.Models.Entities;

namespace Backend.Models.DTOs.Response;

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

// Základní DTO (zachováno pro zpětnou kompatibilitu)
public sealed record QuestionResponseDto(
    uint Id,
    string Text,
    uint? ImageId,
    QuestionType Type,
    ushort Points,
    uint QuizId);

// Studentský pohled včetně možností bez IsCorrect: GET /api/questions/{questionId} a v kvízu
public sealed record QuestionWithOptionsResponseDto(
    uint Id,
    string Text,
    uint? ImageId,
    QuestionType Type,
    ushort Points,
    uint QuizId,
    AnswerOptionResponseDto[] Options);

// Lektorský pohled včetně IsCorrect: editor kvízu a POST /api/questions
public sealed record QuestionEditorResponseDto(
    uint Id,
    string Text,
    uint? ImageId,
    QuestionType Type,
    ushort Points,
    uint QuizId,
    AnswerOptionEditorResponseDto[] Options);