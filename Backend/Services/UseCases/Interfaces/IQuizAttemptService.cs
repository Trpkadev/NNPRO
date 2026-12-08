using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;

namespace Backend.Services.UseCases.Interfaces;

public interface IQuizAttemptService {
    Task<(QuizAttemptResponseDto[] Attempts, Metadata Metadata)> GetAttemptsAsync(uint quizId, RequestQuery request, CancellationToken ct);

    Task<(MyQuizAttemptResponseDto[] Attempts, Metadata Metadata)> GetMyAttemptsAsync(uint quizId, RequestQuery request, CancellationToken ct);

    Task<QuizAttemptDetailResponseDto> GetAttemptByAttemptIdAsync(uint attemptId, CancellationToken ct);

    Task<uint> StartAttemptAsync(StartAttemptRequestDto request, CancellationToken ct);

    Task<QuizAttemptDetailResponseDto> EndAttemptAsync(EndAttemptRequestDto request, CancellationToken ct);
}