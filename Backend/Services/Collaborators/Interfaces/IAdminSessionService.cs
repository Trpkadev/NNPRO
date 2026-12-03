using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;

namespace Backend.Services.Collaborators.Interfaces;

public interface IAdminSessionService {
    Task<(AdminSessionResponseDto[] Sessions, Metadata Metadata)> GetSessionsAsync(uint userId, RequestQuery query, CancellationToken ct);

    Task<bool> RevokeSessionAsync(uint userId, Guid sessionId, string? adminIp, CancellationToken ct);

    Task<bool> RevokeAllSessionsAsync(uint userId, string? adminIp, CancellationToken ct);

    Task BlacklistAccessTokensOnRoleChangeAsync(uint userId, DateTime nowUtc, CancellationToken ct);
}