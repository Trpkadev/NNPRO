using System.Security.Cryptography;
using System.Text;
using Backend.Extensions;
using Backend.Logging;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;
using Backend.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Backend.Services;

public class AuthService(ServiceContext<AuthService> ctx) : IAuthService {
    private static readonly string DummyPasswordHash = BCrypt.Net.BCrypt.HashPassword("dummy-password-timing-equalizer");

    public async Task<AuthResponseDto?> RegisterAsync(RegisterRequestDto request, string? clientIp, string? userAgent, CancellationToken ct)
    {
        bool userExists = await ctx.Db.Users.AsNoTracking()
            .AnyAsync(user => user.Username == request.Username || user.Email == request.Email, ct);
        if (userExists)
        {
            ctx.Logger.RegistrationConflict(clientIp);
            return null;
        }

        User user = new() {
            Username = request.Username,
            Email = request.Email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password)
        };
        ctx.Db.Users.Add(user);
        await ctx.Db.SaveChangesAsync(ct);

        var (response, refreshToken) = CreateTokenPair(user, clientIp, userAgent, request.DeviceName, Guid.NewGuid());
        ctx.Db.RefreshTokens.Add(refreshToken);
        await ctx.Db.SaveChangesAsync(ct);

        ctx.Logger.UserRegistered(user.Id, clientIp);
        return response;
    }

    public async Task<AuthResponseDto?> LoginAsync(LoginRequestDto request, string? clientIp, string? userAgent, uint? currentUserId, string? currentJwtId, CancellationToken ct)
    {
        string? username = string.IsNullOrWhiteSpace(request.Username) ? null : request.Username;
        string? email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email;
        var user = await ctx.Db.Users.AsNoTracking()
            .FirstOrDefaultAsync(candidate => username != null && candidate.Username == username || email != null && candidate.Email == email, ct);

        string passwordHash = user?.PasswordHash ?? DummyPasswordHash;
        bool passwordValid = BCrypt.Net.BCrypt.Verify(request.Password, passwordHash);

        if (user is null || !passwordValid)
        {
            ctx.Logger.LoginFailed(clientIp);
            return null;
        }

        var (response, refreshToken) = CreateTokenPair(user, clientIp, userAgent, request.DeviceName, Guid.NewGuid());
        ctx.Db.RefreshTokens.Add(refreshToken);
        await ctx.Db.SaveChangesAsync(ct);

        if (currentUserId.HasValue && !string.IsNullOrEmpty(currentJwtId))
            await RevokeCurrentSessionAsync(currentUserId.Value, currentJwtId, clientIp, ct);

        ctx.Logger.UserLoggedIn(user.Id, clientIp, refreshToken.TokenFamilyId);
        return response;
    }

    public async Task<AuthResponseDto?> RefreshTokenAsync(RefreshTokenRequestDto request, string? clientIp, CancellationToken ct)
    {
        string presentedTokenHash = HashRefreshToken(request.RefreshToken);
        var currentToken = await ctx.Db.RefreshTokens.AsNoTracking()
            .FirstOrDefaultAsync(token => token.TokenHash == presentedTokenHash, ct);

        if (currentToken is null)
        {
            ctx.Logger.InvalidRefreshToken(clientIp);
            return null;
        }

        string newRefreshTokenValue = ctx.JwtTokenGenerator.GenerateRefreshToken();
        string newRefreshTokenHash = HashRefreshToken(newRefreshTokenValue);
        await using var transaction = await ctx.Db.Database.BeginTransactionAsync(ct);
        var nowUtc = ctx.TimeProvider.GetUtcNow().UtcDateTime;
        int revokedCount = await ctx.Db.RefreshTokens
            .Where(token => token.Id == currentToken.Id && token.RevokedAtUtc == null && token.ExpiresAtUtc > nowUtc)
            .ExecuteUpdateAsync(setters => setters
                    .SetProperty(token => token.RevokedAtUtc, nowUtc)
                    .SetProperty(token => token.RevokedByIp, clientIp)
                    .SetProperty(token => token.ReasonRevoked, "Rotated")
                    .SetProperty(token => token.ReplacedByTokenHash, newRefreshTokenHash),
                ct);

        if (revokedCount == 0)
        {
            var latestToken = await ctx.Db.RefreshTokens.AsNoTracking()
                .FirstOrDefaultAsync(token => token.Id == currentToken.Id, ct);
            if (latestToken is null || !latestToken.IsRevoked)
            {
                ctx.Logger.InvalidRefreshToken(clientIp);
                return null;
            }

            var familyTokens = await ctx.Db.RefreshTokens.AsNoTracking()
                .Where(token => token.UserId == currentToken.UserId && token.TokenFamilyId == currentToken.TokenFamilyId)
                .ToListAsync(ct);
            await ctx.Db.RefreshTokens
                .Where(token => token.UserId == currentToken.UserId && token.TokenFamilyId == currentToken.TokenFamilyId && token.RevokedAtUtc == null)
                .ExecuteUpdateAsync(setters => setters
                        .SetProperty(token => token.RevokedAtUtc, nowUtc)
                        .SetProperty(token => token.RevokedByIp, clientIp)
                        .SetProperty(token => token.ReasonRevoked, "Refresh token reuse detected"),
                    ct);
            await transaction.CommitAsync(ct);
            await BlacklistAccessTokensAsync(familyTokens, ct);

            ctx.Logger.RefreshTokenReuseDetected(currentToken.UserId, currentToken.TokenFamilyId, clientIp);
            return null;
        }

        var user = await ctx.Db.Users.AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == currentToken.UserId, ct);
        if (user is null)
        {
            await transaction.CommitAsync(ct);
            ctx.Logger.InvalidRefreshToken(clientIp);
            return null;
        }

        (string accessToken, string newJwtId, var expiresAtUtc) = ctx.JwtTokenGenerator.GenerateAccessToken(user);
        var refreshTokenExpiresAtUtc = ctx.TimeProvider.GetUtcNow().UtcDateTime.AddDays(ctx.JwtOptions.Value.RefreshTokenExpirationDays);
        ctx.Db.RefreshTokens.Add(new RefreshToken {
            UserId = user.Id,
            JwtId = newJwtId,
            TokenHash = newRefreshTokenHash,
            TokenFamilyId = currentToken.TokenFamilyId,
            ExpiresAtUtc = refreshTokenExpiresAtUtc,
            AccessTokenExpiresAtUtc = expiresAtUtc,
            CreatedByIp = clientIp,
            UserAgent = currentToken.UserAgent,
            DeviceName = currentToken.DeviceName
        });
        await ctx.Db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        await BlacklistAccessTokensAsync([currentToken], ct);

        ctx.Logger.TokenRefreshed(user.Id, clientIp, currentToken.TokenFamilyId);
        return new AuthResponseDto(accessToken, newRefreshTokenValue, expiresAtUtc);
    }

    public async Task<bool> RevokeSessionByRefreshTokenAsync(string refreshToken, string? clientIp, CancellationToken ct)
    {
        string tokenHash = HashRefreshToken(refreshToken);
        var storedToken = await ctx.Db.RefreshTokens.AsNoTracking()
            .FirstOrDefaultAsync(token => token.TokenHash == tokenHash, ct);

        if (storedToken is null)
        {
            ctx.Logger.InvalidRefreshToken(clientIp);
            return false;
        }

        return await RevokeSessionFamilyAsync(storedToken.UserId, storedToken.TokenFamilyId, clientIp, "Session revoked", ct);
    }

    public async Task<bool> RevokeCurrentSessionAsync(uint userId, string jwtId, string? clientIp, CancellationToken ct)
    {
        var refreshToken = await ctx.Db.RefreshTokens.AsNoTracking()
            .FirstOrDefaultAsync(token => token.UserId == userId && token.JwtId == jwtId, ct);

        if (refreshToken is not null)
            return await RevokeSessionFamilyAsync(userId, refreshToken.TokenFamilyId, clientIp, "Session revoked", ct);

        await ctx.TokenBlacklistService.BlacklistTokenAsync(jwtId, TimeSpan.FromMinutes(ctx.JwtOptions.Value.AccessTokenExpirationMinutes), ct);
        ctx.Logger.AccessTokenBlacklisted(userId, jwtId, clientIp);
        return true;
    }

    public async Task<bool> RevokeSessionFamilyAsync(uint userId, Guid tokenFamilyId, string? clientIp, string reason, CancellationToken ct)
    {
        var familyTokens = await ctx.Db.RefreshTokens.AsNoTracking()
            .Where(token => token.UserId == userId && token.TokenFamilyId == tokenFamilyId)
            .ToListAsync(ct);
        if (familyTokens.Count == 0)
            return false;

        var nowUtc = ctx.TimeProvider.GetUtcNow().UtcDateTime;
        await using var transaction = await ctx.Db.Database.BeginTransactionAsync(ct);
        await ctx.Db.RefreshTokens
            .Where(token => token.UserId == userId && token.TokenFamilyId == tokenFamilyId && token.RevokedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters
                    .SetProperty(token => token.RevokedAtUtc, nowUtc)
                    .SetProperty(token => token.RevokedByIp, clientIp)
                    .SetProperty(token => token.ReasonRevoked, reason),
                ct);
        await transaction.CommitAsync(ct);

        await BlacklistAccessTokensAsync(familyTokens, ct);
        ctx.Logger.SessionRevoked(userId, tokenFamilyId, clientIp, reason);
        return true;
    }

    public async Task<bool> RevokeAllSessionsAsync(uint userId, string? clientIp, CancellationToken ct)
    {
        bool userExists = await ctx.Db.Users.AsNoTracking().AnyAsync(user => user.Id == userId, ct);
        if (!userExists)
            return false;

        var userTokens = await ctx.Db.RefreshTokens.AsNoTracking()
            .Where(token => token.UserId == userId)
            .ToListAsync(ct);
        var nowUtc = ctx.TimeProvider.GetUtcNow().UtcDateTime;
        await using var transaction = await ctx.Db.Database.BeginTransactionAsync(ct);
        int revokedCount = await ctx.Db.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters
                    .SetProperty(token => token.RevokedAtUtc, nowUtc)
                    .SetProperty(token => token.RevokedByIp, clientIp)
                    .SetProperty(token => token.ReasonRevoked, "Revoked by administrator"),
                ct);
        await transaction.CommitAsync(ct);

        await BlacklistAccessTokensAsync(userTokens, ct);
        ctx.Logger.AllSessionsRevoked(userId, revokedCount, clientIp);
        return true;
    }

    private (AuthResponseDto Response, RefreshToken RefreshToken) CreateTokenPair(User user, string? clientIp, string? userAgent, string? deviceName, Guid tokenFamilyId)
    {
        string refreshTokenValue = ctx.JwtTokenGenerator.GenerateRefreshToken();
        string tokenHash = HashRefreshToken(refreshTokenValue);
        (string accessToken, string jwtId, var expiresAtUtc) = ctx.JwtTokenGenerator.GenerateAccessToken(user);

        var refreshTokenExpiresAtUtc = ctx.TimeProvider.GetUtcNow().UtcDateTime.AddDays(ctx.JwtOptions.Value.RefreshTokenExpirationDays);
        var refreshToken = new RefreshToken {
            UserId = user.Id,
            JwtId = jwtId,
            TokenHash = tokenHash,
            TokenFamilyId = tokenFamilyId,
            ExpiresAtUtc = refreshTokenExpiresAtUtc,
            AccessTokenExpiresAtUtc = expiresAtUtc,
            CreatedByIp = clientIp,
            UserAgent = userAgent,
            DeviceName = deviceName
        };
        return (new AuthResponseDto(accessToken, refreshTokenValue, expiresAtUtc), refreshToken);
    }

    private async Task BlacklistAccessTokensAsync(IEnumerable<RefreshToken> refreshTokens, CancellationToken ct)
    {
        foreach (var refreshToken in refreshTokens.DistinctBy(token => token.JwtId))
        {
            var remainingLifetime = GetAccessTokenRemainingLifetime(refreshToken);
            if (remainingLifetime > TimeSpan.Zero)
                await ctx.TokenBlacklistService.BlacklistTokenAsync(refreshToken.JwtId, remainingLifetime, ct);
        }
    }

    private TimeSpan GetAccessTokenRemainingLifetime(RefreshToken refreshToken) => (refreshToken.AccessTokenExpiresAtUtc ?? refreshToken.CreatedAtUtc.AddMinutes(ctx.JwtOptions.Value.AccessTokenExpirationMinutes)) - ctx.TimeProvider.GetUtcNow().UtcDateTime;

    private static string HashRefreshToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}