using Backend.Configuration;
using Backend.Data;
using Backend.Exceptions;
using Backend.Extensions;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;
using Backend.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Backend.Services;

public sealed class AdminSessionService(
    AppDbContext db,
    IPaginationPolicy paginationPolicy,
    IOptions<JwtOptions> jwtOptions,
    TimeProvider timeProvider,
    ITokenBlacklistService tokenBlacklistService,
    IRefreshTokenService refreshTokenService) : IAdminSessionService {

    public async Task<(AdminSessionResponseDto[] Sessions, Metadata Metadata)> GetSessionsAsync(
        uint userId,
        RequestQuery query,
        CancellationToken ct)
    {
        await EnsureUserExistsAsync(userId, ct);
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        bool useDefaultSort = string.IsNullOrWhiteSpace(query.SortBy)
                              || string.Equals(query.SortBy, "Id", StringComparison.OrdinalIgnoreCase);
        string sortBy = useDefaultSort
            ? nameof(AdminSessionResponseDto.CreatedAtUtc)
            : query.SortBy!;
        bool descending = useDefaultSort || (query.Descending ?? false);

        Dictionary<string, string> filters = new(StringComparer.OrdinalIgnoreCase);
        foreach (var filter in query.Filters)
        {
            string mappedKey = string.Equals(filter.Key, nameof(AdminSessionResponseDto.SessionId), StringComparison.OrdinalIgnoreCase)
                ? nameof(RefreshToken.TokenFamilyId)
                : filter.Key;
            filters[mappedKey] = filter.Value;
        }

        query = new RequestQuery {
            Page = query.Page,
            PageSize = query.PageSize,
            SortBy = sortBy,
            Descending = descending,
            Filters = filters
        };

        string entitySortBy = string.Equals(sortBy, nameof(AdminSessionResponseDto.SessionId), StringComparison.OrdinalIgnoreCase)
            ? nameof(RefreshToken.TokenFamilyId)
            : sortBy;

        var (sessions, pagination) = await db.RefreshTokens.AsNoTracking()
            .Where(token => token.UserId == userId && token.RevokedAtUtc == null && token.ExpiresAtUtc > nowUtc)
            .Filter(filters)
            .OrderByProperty(new SortingMetadata { SortBy = entitySortBy, IsDescending = descending })
            .ToPagedResultAsync(query, paginationPolicy.MaxUnpagedItems, ct);

        AdminSessionResponseDto[] response = [
            .. sessions.Select(token => new AdminSessionResponseDto(
                token.TokenFamilyId,
                token.DeviceName,
                token.UserAgent,
                token.CreatedByIp,
                token.CreatedAtUtc,
                token.ExpiresAtUtc))
        ];

        return (response, new Metadata(pagination, query));
    }

    public async Task<bool> RevokeSessionAsync(
        uint userId,
        Guid sessionId,
        string? adminIp,
        CancellationToken ct)
    {
        await EnsureUserExistsAsync(userId, ct);
        return await refreshTokenService.RevokeSessionFamilyAsync(
            userId,
            sessionId,
            adminIp,
            "Revoked by administrator",
            ct);
    }

    public async Task<bool> RevokeAllSessionsAsync(uint userId, string? adminIp, CancellationToken ct)
    {
        await EnsureUserExistsAsync(userId, ct);
        return await refreshTokenService.RevokeAllSessionsAsync(userId, adminIp, ct);
    }

    public async Task RevokeOnRoleChangeAsync(uint userId, DateTime nowUtc, CancellationToken ct)
    {
        var accessTokenCutoffUtc = nowUtc.AddMinutes(-jwtOptions.Value.AccessTokenExpirationMinutes);
        var accessTokens = await db.RefreshTokens.AsNoTracking()
            .Where(token => token.UserId == userId
                            && (token.AccessTokenExpiresAtUtc > nowUtc
                                || token.AccessTokenExpiresAtUtc == null && token.CreatedAtUtc > accessTokenCutoffUtc))
            .Select(token => new { token.JwtId, token.CreatedAtUtc, token.AccessTokenExpiresAtUtc })
            .ToListAsync(ct);

        foreach (var token in accessTokens.DistinctBy(token => token.JwtId))
        {
            var expiresAtUtc = token.AccessTokenExpiresAtUtc
                               ?? token.CreatedAtUtc.AddMinutes(jwtOptions.Value.AccessTokenExpirationMinutes);
            var remainingLifetime = expiresAtUtc - timeProvider.GetUtcNow().UtcDateTime;
            if (remainingLifetime > TimeSpan.Zero)
                await tokenBlacklistService.BlacklistTokenAsync(token.JwtId, remainingLifetime, ct);
        }
    }

    private async Task EnsureUserExistsAsync(uint userId, CancellationToken ct)
    {
        if (!await db.Users.AsNoTracking().AnyAsync(user => user.Id == userId, ct))
            throw ServiceException.NotFound(Resources.ErrorUserNotFound);
    }
}
