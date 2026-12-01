using Backend.Exceptions;
using Backend.Extensions;
using Backend.Logging;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;
using Backend.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Backend.Services;

public class AdminService(ServiceContext<AdminService> ctx, IAuthService authService, IUserService userService) : IAdminService {
    public async Task<AdminUserDetailsDto> GetUserAsync(uint userId, CancellationToken ct)
    {
        var nowUtc = ctx.TimeProvider.GetUtcNow().UtcDateTime;
        var user = await ctx.Db.Users.AsNoTracking()
            .Where(candidate => candidate.Id == userId)
            .Select(candidate => new AdminUserDetailsDto(
                candidate.Id,
                candidate.Username,
                candidate.Email,
                candidate.Role.ToString(),
                candidate.Enrollments.Count,
                candidate.LessonProgresses.Count(progress => progress.IsCompleted),
                candidate.QuizAttempts.Count,
                candidate.RefreshTokens.Count(token => token.RevokedAtUtc == null && token.ExpiresAtUtc > nowUtc)))
            .FirstOrDefaultAsync(ct);

        return user ?? throw ServiceException.NotFound(Resources.ErrorUserNotFound);
    }

    public async Task UpdateUserRoleAsync(uint userId, UserRole role, string? adminIp, CancellationToken ct)
    {
        if (!Enum.IsDefined(role))
            throw ServiceException.BadRequest(Resources.ErrorInvalidUserRole);

        var user = await ctx.Db.Users.FirstOrDefaultAsync(candidate => candidate.Id == userId, ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        if (user.Role == role)
            return;

        var oldRole = user.Role;
        var nowUtc = ctx.TimeProvider.GetUtcNow().UtcDateTime;
        await using var transaction = await ctx.Db.Database.BeginTransactionAsync(ct);

        user.Role = role;
        await ctx.Db.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAtUtc == null && token.ExpiresAtUtc > nowUtc)
            .ExecuteUpdateAsync(setters => setters
                    .SetProperty(token => token.RevokedAtUtc, nowUtc)
                    .SetProperty(token => token.RevokedByIp, adminIp)
                    .SetProperty(token => token.ReasonRevoked, "User role changed"),
                ct);

        await ctx.Db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        await BlacklistUnexpiredAccessTokensAsync(userId, nowUtc, ct);
        ctx.Logger.UserRoleUpdated(ctx.AuthUserId, userId, oldRole, role);
    }

    public async Task<(AdminSessionResponseDto[] Sessions, Metadata Metadata)> GetSessionsAsync(uint userId, RequestQuery query, CancellationToken ct)
    {
        await EnsureUserExistsAsync(userId, ct);

        var nowUtc = ctx.TimeProvider.GetUtcNow().UtcDateTime;
        bool useDefaultSort = string.IsNullOrWhiteSpace(query.SortBy) || string.Equals(query.SortBy, "Id", StringComparison.OrdinalIgnoreCase);
        string sortBy = (useDefaultSort ? nameof(AdminSessionResponseDto.CreatedAtUtc) : query.SortBy) ?? nameof(AdminSessionResponseDto.CreatedAtUtc);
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

        var (sessions, pagination) = await ctx.Db.RefreshTokens.AsNoTracking()
            .Where(token => token.UserId == userId && token.RevokedAtUtc == null && token.ExpiresAtUtc > nowUtc)
            .Filter(filters)
            .OrderByProperty(new SortingMetadata { SortBy = entitySortBy, IsDescending = descending })
            .ToPagedResultAsync(query, ctx.MaxUnpagedItems, ct);

        AdminSessionResponseDto[] sessionResponses = [
            .. sessions.Select(token => new AdminSessionResponseDto(
                token.TokenFamilyId,
                token.DeviceName,
                token.UserAgent,
                token.CreatedByIp,
                token.CreatedAtUtc,
                token.ExpiresAtUtc))
        ];

        return (sessionResponses, new Metadata(pagination, query));
    }

    public async Task RevokeSessionAsync(uint userId, Guid sessionId, string? adminIp, CancellationToken ct)
    {
        await EnsureUserExistsAsync(userId, ct);
        bool revoked = await authService.RevokeSessionFamilyAsync(userId, sessionId, adminIp, "Revoked by administrator", ct);
        if (!revoked)
            throw ServiceException.NotFound(Resources.ErrorSessionNotFound);

        ctx.Logger.UserSessionRevoked(ctx.AuthUserId, userId, sessionId, adminIp);
    }

    public async Task RevokeAllSessionsAsync(uint userId, string? adminIp, CancellationToken ct)
    {
        if (!await authService.RevokeAllSessionsAsync(userId, adminIp, ct))
            throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        ctx.Logger.AllUserSessionsRevoked(ctx.AuthUserId, userId, adminIp);
    }

    public Task UpdateAsync(uint userId, UpdateUserRequestDto request, CancellationToken ct) => userService.UpdateAsync(userId, request, ct);

    public Task DeleteAsync(uint userId, CancellationToken ct) => userService.DeleteAsync(userId, ct);

    private async Task EnsureUserExistsAsync(uint userId, CancellationToken ct)
    {
        if (!await ctx.Db.Users.AsNoTracking().AnyAsync(user => user.Id == userId, ct))
            throw ServiceException.NotFound(Resources.ErrorUserNotFound);
    }

    private async Task BlacklistUnexpiredAccessTokensAsync(uint userId, DateTime nowUtc, CancellationToken ct)
    {
        var accessTokenCutoffUtc = nowUtc.AddMinutes(-ctx.JwtOptions.Value.AccessTokenExpirationMinutes);
        var accessTokens = await ctx.Db.RefreshTokens.AsNoTracking()
            .Where(token => token.UserId == userId && (token.AccessTokenExpiresAtUtc > nowUtc || token.AccessTokenExpiresAtUtc == null && token.CreatedAtUtc > accessTokenCutoffUtc))
            .Select(token => new { token.JwtId, token.CreatedAtUtc, token.AccessTokenExpiresAtUtc })
            .ToListAsync(ct);

        foreach (var token in accessTokens.DistinctBy(token => token.JwtId))
        {
            var expiresAtUtc = token.AccessTokenExpiresAtUtc ?? token.CreatedAtUtc.AddMinutes(ctx.JwtOptions.Value.AccessTokenExpirationMinutes);
            var remainingLifetime = expiresAtUtc - ctx.TimeProvider.GetUtcNow().UtcDateTime;
            if (remainingLifetime > TimeSpan.Zero)
                await ctx.TokenBlacklistService.BlacklistTokenAsync(token.JwtId, remainingLifetime, ct);
        }
    }
}