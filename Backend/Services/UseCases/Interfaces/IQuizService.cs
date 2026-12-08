using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;

namespace Backend.Services.UseCases.Interfaces;

public interface IQuizService {
    Task<QuizResponseDto> GetByIdAsync(uint quizId, CancellationToken ct);

    Task<(QuestionWithOptionsResponseDto[] Questions, Metadata Metadata)> GetQuestionsAsync(uint quizId, RequestQuery requestQuery, CancellationToken ct);

    Task<uint> CreateAsync(CreateQuizRequestDto request, CancellationToken ct);

    Task UpdateAsync(uint quizId, CreateQuizRequestDto request, CancellationToken ct);

    Task DeleteAsync(uint quizId, CancellationToken ct);

    Task<QuizEditorResponseDto> GetForEditorAsync(uint quizId, CancellationToken ct);
}