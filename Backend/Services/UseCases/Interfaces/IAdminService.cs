using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;

namespace Backend.Services.UseCases.Interfaces;

public interface IAdminService {
    Task<AdminUserDetailsDto> GetUserAsync(uint userId, CancellationToken ct);

    Task UpdateUserRoleAsync(uint userId, UserRole role, string? adminIp, CancellationToken ct);

    Task<(AdminSessionResponseDto[] Sessions, Metadata Metadata)> GetSessionsAsync(uint userId, RequestQuery query, CancellationToken ct);

    Task RevokeSessionAsync(uint userId, Guid sessionId, string? adminIp, CancellationToken ct);

    Task RevokeAllSessionsAsync(uint userId, string? adminIp, CancellationToken ct);

    Task UpdateAsync(uint userId, AdminUpdateUserRequestDto request, CancellationToken ct);

    Task DeleteAsync(uint userId, CancellationToken ct);
}