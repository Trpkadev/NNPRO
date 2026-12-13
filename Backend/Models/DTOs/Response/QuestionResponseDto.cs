using Backend.Extensions;
using Backend.Models.Entities;

namespace Backend.Models.DTOs.Response;

public sealed record AnswerOptionResponseDto(
    [property: Filterable] [property: Sortable] uint Id,
    [property: Filterable] [property: Sortable] string Text,
    [property: Filterable] [property: Sortable] uint? ImageId,
    [property: Filterable] [property: Sortable] uint QuestionId);

public sealed record AnswerOptionEditorResponseDto(
    [property: Filterable] [property: Sortable] uint Id,
    [property: Filterable] [property: Sortable] string Text,
    [property: Filterable] [property: Sortable] uint? ImageId,
    [property: Filterable] [property: Sortable] bool IsCorrect,
    [property: Filterable] [property: Sortable] uint QuestionId);

public sealed record QuestionWithOptionsResponseDto(
    [property: Filterable] [property: Sortable] uint Id,
    [property: Filterable] string Text,
    [property: Filterable] [property: Sortable] uint? ImageId,
    [property: Filterable] [property: Sortable] QuestionType Type,
    [property: Filterable] [property: Sortable] ushort Points,
    [property: Filterable] [property: Sortable] uint QuizId,
    AnswerOptionResponseDto[] Options);

public sealed record QuestionEditorResponseDto(
    [property: Filterable] [property: Sortable] uint Id,
    [property: Filterable] string Text,
    [property: Filterable] [property: Sortable] uint? ImageId,
    [property: Filterable] [property: Sortable] QuestionType Type,
    [property: Filterable] [property: Sortable] ushort Points,
    [property: Filterable] [property: Sortable] uint QuizId,
    AnswerOptionEditorResponseDto[] Options);