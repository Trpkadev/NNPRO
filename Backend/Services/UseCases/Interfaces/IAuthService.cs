using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;

namespace Backend.Services.UseCases.Interfaces;

public interface IAuthService {
    Task<AuthResponseDto?> RegisterAsync(RegisterRequestDto request, string? clientIp, string? userAgent, CancellationToken ct);

    Task<AuthResponseDto?> LoginAsync(LoginRequestDto request, string? clientIp, string? userAgent, uint? currentUserId, string? currentJwtId, CancellationToken ct);
}