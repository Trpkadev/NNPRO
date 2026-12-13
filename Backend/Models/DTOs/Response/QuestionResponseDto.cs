using Backend.Extensions;
using Backend.Models.Entities;

namespace Backend.Models.DTOs.Response;

public sealed record AnswerOptionResponseDto {
    [Filterable] [Sortable] public required uint Id { get; init; }
    [Filterable] [Sortable] public required string Text { get; init; }
    [Filterable] [Sortable] public required uint? ImageId { get; init; }
    [Filterable] [Sortable] public required uint QuestionId { get; init; }
}

public sealed record AnswerOptionEditorResponseDto {
    [Filterable] [Sortable] public required uint Id { get; init; }
    [Filterable] [Sortable] public required string Text { get; init; }
    [Filterable] [Sortable] public required uint? ImageId { get; init; }
    [Filterable] [Sortable] public required bool IsCorrect { get; init; }
    [Filterable] [Sortable] public required uint QuestionId { get; init; }
}

public sealed record QuestionWithOptionsResponseDto {
    [Filterable] [Sortable] public required uint Id { get; init; }
    [Filterable] public required string Text { get; init; }
    [Filterable] [Sortable] public required uint? ImageId { get; init; }
    [Filterable] [Sortable] public required QuestionType Type { get; init; }
    [Filterable] [Sortable] public required ushort Points { get; init; }
    [Filterable] [Sortable] public required uint QuizId { get; init; }
    public required AnswerOptionResponseDto[] Options { get; init; }
}

public sealed record QuestionEditorResponseDto {
    [Filterable] [Sortable] public required uint Id { get; init; }
    [Filterable] public required string Text { get; init; }
    [Filterable] [Sortable] public required uint? ImageId { get; init; }
    [Filterable] [Sortable] public required QuestionType Type { get; init; }
    [Filterable] [Sortable] public required ushort Points { get; init; }
    [Filterable] [Sortable] public required uint QuizId { get; init; }
    public required AnswerOptionEditorResponseDto[] Options { get; init; }
}