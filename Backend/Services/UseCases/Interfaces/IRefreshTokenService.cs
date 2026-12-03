using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;

namespace Backend.Services.UseCases.Interfaces;

public interface IRefreshTokenService {
    (AuthResponseDto Response, RefreshToken RefreshToken) CreateTokenPair(
        User user,
        string? clientIp,
        string? userAgent,
        string? deviceName);

    Task<AuthResponseDto?> RefreshAsync(RefreshTokenRequestDto request, string? clientIp, CancellationToken ct);

    Task<bool> RevokeByRefreshTokenAsync(string refreshToken, string? clientIp, CancellationToken ct);

    Task<bool> RevokeCurrentSessionAsync(uint userId, string jwtId, string? clientIp, CancellationToken ct);

    Task<bool> RevokeSessionFamilyAsync(uint userId, Guid tokenFamilyId, string? clientIp, string reason, CancellationToken ct);

    Task<bool> RevokeAllSessionsAsync(uint userId, string? clientIp, string reason, CancellationToken ct);
}