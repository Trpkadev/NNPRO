using Backend.Configuration;
using Backend.Data;
using Backend.Exceptions;
using Backend.Extensions;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;
using Backend.Services.Collaborators.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Backend.Services.Collaborators;

public sealed class AdminSessionService(AppDbContext db, IPaginationPolicy paginationPolicy, IOptions<JwtOptions> jwtOptions, TimeProvider timeProvider, ITokenBlacklistService tokenBlacklistService, IRefreshTokenService refreshTokenService) : IAdminSessionService {
    public async Task<(AdminSessionResponseDto[] Sessions, Metadata Metadata)> GetSessionsAsync(uint userId, RequestQuery query, CancellationToken ct)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        bool useDefaultSort = string.IsNullOrWhiteSpace(query.SortBy);
        string sortBy = useDefaultSort ? nameof(AdminSessionResponseDto.CreatedAtUtc) : query.SortBy!;
        bool descending = useDefaultSort || (query.Descending ?? false);

        Dictionary<string, string> filters = new(StringComparer.OrdinalIgnoreCase);
        foreach (var filter in query.Filters)
            filters[MapSessionPropertyName(filter.Key)] = filter.Value;

        query = new RequestQuery {
            Page = query.Page,
            PageSize = query.PageSize,
            SortBy = sortBy,
            Descending = descending,
            Filters = filters
        };

        string entitySortBy = MapSessionPropertyName(sortBy);

        var (sessions, pagination) = await db.RefreshTokens.AsNoTracking()
            .Where(token => token.UserId == userId && token.RevokedAtUtc == null && token.ExpiresAtUtc > nowUtc)
            .Select(token => new {
                token.TokenFamilyId,
                token.DeviceName,
                token.UserAgent,
                token.CreatedByIp,
                token.CreatedAtUtc,
                token.ExpiresAtUtc
            })
            .Filter(filters)
            .OrderByProperty(new SortingMetadata { SortBy = entitySortBy, IsDescending = descending })
            .ToPagedResultAsync(query, paginationPolicy.MaxUnpagedItems, ct);

        if (pagination.TotalItems == 0)
            await EnsureUserExistsAsync(userId, ct);

        AdminSessionResponseDto[] response = [
            .. sessions.Select(token => new AdminSessionResponseDto {
                SessionId = token.TokenFamilyId,
                DeviceName = token.DeviceName,
                UserAgent = token.UserAgent,
                CreatedByIp = token.CreatedByIp,
                CreatedAtUtc = token.CreatedAtUtc,
                ExpiresAtUtc = token.ExpiresAtUtc
            })
        ];
        return (response, new Metadata(pagination, query));
    }

    public async Task<bool> RevokeSessionAsync(uint userId, Guid sessionId, string? adminIp, CancellationToken ct)
    {
        if (await refreshTokenService.RevokeSessionFamilyAsync(userId, sessionId, adminIp, "Revoked by administrator", ct))
            return true;

        await EnsureUserExistsAsync(userId, ct);
        return false;
    }

    public async Task<bool> RevokeAllSessionsAsync(uint userId, string? adminIp, CancellationToken ct) => await refreshTokenService.RevokeAllSessionsAsync(userId, adminIp, "Revoked by administrator", ct);

    public async Task BlacklistAccessTokensOnRoleChangeAsync(uint userId, DateTime nowUtc, CancellationToken ct)
    {
        var accessTokenLifetime = TimeSpan.FromMinutes(jwtOptions.Value.AccessTokenExpirationMinutes);
        var accessTokenCutoffUtc = nowUtc - accessTokenLifetime;
        var tokens = (await db.RefreshTokens.AsNoTracking()
                .Where(token => token.UserId == userId && (token.AccessTokenExpiresAtUtc > nowUtc || token.AccessTokenExpiresAtUtc == null && token.CreatedAtUtc > accessTokenCutoffUtc))
                .Select(token => new { token.JwtId, token.CreatedAtUtc, token.AccessTokenExpiresAtUtc })
                .ToListAsync(ct))
            .Select(token => (token.JwtId, token.CreatedAtUtc, token.AccessTokenExpiresAtUtc));
        await tokenBlacklistService.BlacklistAccessTokensAsync(tokens, nowUtc, accessTokenLifetime, ct);
    }

    private async Task EnsureUserExistsAsync(uint userId, CancellationToken ct)
    {
        if (!await db.Users.AsNoTracking().AnyAsync(user => user.Id == userId, ct))
            throw ServiceException.NotFound(Resources.ErrorUserNotFound);
    }

    private static string MapSessionPropertyName(string propertyName) => string.Equals(propertyName, nameof(AdminSessionResponseDto.SessionId), StringComparison.OrdinalIgnoreCase) ? nameof(RefreshToken.TokenFamilyId) : propertyName;
}