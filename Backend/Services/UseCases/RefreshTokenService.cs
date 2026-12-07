using Backend.Configuration;
using Backend.Data;
using Backend.Logging;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;
using Backend.Services.Collaborators;
using Backend.Services.Collaborators.Interfaces;
using Backend.Services.UseCases.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;

namespace Backend.Services.UseCases;

public sealed class RefreshTokenService(AppDbContext db, ILogger<RefreshTokenService> logger, IOptions<JwtOptions> jwtOptions, TimeProvider timeProvider, ITokenBlacklistService tokenBlacklistService, IJwtTokenGenerator jwtTokenGenerator, IRefreshTokenHasher refreshTokenHasher) : IRefreshTokenService {
    public (AuthResponseDto Response, RefreshToken RefreshToken) CreateTokenPair(User user, string? clientIp, string? userAgent, string? deviceName)
    {
        string refreshTokenValue = jwtTokenGenerator.GenerateRefreshToken();
        string tokenHash = refreshTokenHasher.Hash(refreshTokenValue);
        (string accessToken, string jwtId, var expiresAtUtc) = jwtTokenGenerator.GenerateAccessToken(user);
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        var refreshToken = new RefreshToken {
            UserId = user.Id,
            JwtId = jwtId,
            TokenHash = tokenHash,
            TokenFamilyId = Guid.NewGuid(),
            CreatedAtUtc = nowUtc,
            ExpiresAtUtc = nowUtc.AddDays(jwtOptions.Value.RefreshTokenExpirationDays),
            AccessTokenExpiresAtUtc = expiresAtUtc,
            CreatedByIp = clientIp,
            UserAgent = userAgent,
            DeviceName = deviceName
        };

        return (new AuthResponseDto(accessToken, refreshTokenValue, expiresAtUtc), refreshToken);
    }

    public async Task<AuthResponseDto?> RefreshAsync(RefreshTokenRequestDto request, string? clientIp, CancellationToken ct)
    {
        string presentedTokenHash = refreshTokenHasher.Hash(request.RefreshToken);
        var currentToken = await db.RefreshTokens.AsNoTracking()
            .Where(token => token.TokenHash == presentedTokenHash)
            .Select(token => new {
                token.Id,
                token.UserId,
                token.TokenFamilyId,
                token.UserAgent,
                token.DeviceName,
                token.JwtId,
                token.CreatedAtUtc,
                token.AccessTokenExpiresAtUtc
            })
            .FirstOrDefaultAsync(ct);
        if (currentToken is null)
        {
            logger.InvalidRefreshToken(clientIp);
            return null;
        }

        string newRefreshTokenValue = jwtTokenGenerator.GenerateRefreshToken();
        string newRefreshTokenHash = refreshTokenHasher.Hash(newRefreshTokenValue);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        int revokedCount = await db.RefreshTokens
            .Where(token => token.Id == currentToken.Id && token.RevokedAtUtc == null && token.ExpiresAtUtc > nowUtc)
            .ExecuteUpdateAsync(setters => setters
                    .SetProperty(token => token.RevokedAtUtc, nowUtc)
                    .SetProperty(token => token.RevokedByIp, clientIp)
                    .SetProperty(token => token.ReasonRevoked, "Rotated")
                    .SetProperty(token => token.ReplacedByTokenHash, newRefreshTokenHash),
                ct);

        if (revokedCount == 0)
            return await HandleReuseAsync(currentToken.Id, currentToken.UserId, currentToken.TokenFamilyId, clientIp, nowUtc, transaction, ct);

        var user = await db.Users.AsNoTracking()
            .Where(candidate => candidate.Id == currentToken.UserId)
            .Select(candidate => new User {
                Id = candidate.Id,
                Username = candidate.Username,
                Email = candidate.Email,
                Role = candidate.Role
            })
            .FirstOrDefaultAsync(ct);
        if (user is null)
        {
            await transaction.CommitAsync(ct);
            logger.InvalidRefreshToken(clientIp);
            return null;
        }

        (string accessToken, string newJwtId, var expiresAtUtc) = jwtTokenGenerator.GenerateAccessToken(user);
        var refreshTokenExpiresAtUtc = nowUtc.AddDays(jwtOptions.Value.RefreshTokenExpirationDays);
        db.RefreshTokens.Add(new RefreshToken {
            UserId = user.Id,
            JwtId = newJwtId,
            TokenHash = newRefreshTokenHash,
            TokenFamilyId = currentToken.TokenFamilyId,
            CreatedAtUtc = nowUtc,
            ExpiresAtUtc = refreshTokenExpiresAtUtc,
            AccessTokenExpiresAtUtc = expiresAtUtc,
            CreatedByIp = clientIp,
            UserAgent = currentToken.UserAgent,
            DeviceName = currentToken.DeviceName
        });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await BlacklistAccessTokensAsync([(currentToken.JwtId, currentToken.CreatedAtUtc, currentToken.AccessTokenExpiresAtUtc)], ct);

        logger.TokenRefreshed(user.Id, clientIp, currentToken.TokenFamilyId);
        return new AuthResponseDto(accessToken, newRefreshTokenValue, expiresAtUtc);
    }

    public async Task<bool> RevokeByRefreshTokenAsync(string refreshToken, string? clientIp, CancellationToken ct)
    {
        string tokenHash = refreshTokenHasher.Hash(refreshToken);
        var storedToken = await db.RefreshTokens.AsNoTracking()
            .Where(token => token.TokenHash == tokenHash)
            .Select(token => new { token.UserId, token.TokenFamilyId })
            .FirstOrDefaultAsync(ct);
        return storedToken is not null && await RevokeSessionFamilyAsync(storedToken.UserId, storedToken.TokenFamilyId, clientIp, "Session revoked", ct);
    }

    public async Task<bool> RevokeCurrentSessionAsync(uint userId, string jwtId, string? clientIp, CancellationToken ct)
    {
        var tokenFamilyId = await db.RefreshTokens.AsNoTracking()
            .Where(token => token.UserId == userId && token.JwtId == jwtId)
            .Select(token => (Guid?)token.TokenFamilyId)
            .FirstOrDefaultAsync(ct);
        if (tokenFamilyId.HasValue)
            return await RevokeSessionFamilyAsync(userId, tokenFamilyId.Value, clientIp, "Session revoked", ct);

        await tokenBlacklistService.BlacklistTokenAsync(jwtId, TimeSpan.FromMinutes(jwtOptions.Value.AccessTokenExpirationMinutes), ct);
        logger.AccessTokenBlacklisted(userId, jwtId, clientIp);
        return true;
    }

    public async Task<bool> RevokeSessionFamilyAsync(uint userId, Guid tokenFamilyId, string? clientIp, string reason, CancellationToken ct)
    {
        var familyTokens = await db.RefreshTokens.AsNoTracking()
            .Where(token => token.UserId == userId && token.TokenFamilyId == tokenFamilyId)
            .Select(token => new { token.JwtId, token.CreatedAtUtc, token.AccessTokenExpiresAtUtc })
            .ToListAsync(ct);
        if (familyTokens.Count == 0)
            return false;

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        await db.RefreshTokens
            .Where(token => token.UserId == userId && token.TokenFamilyId == tokenFamilyId && token.RevokedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters
                    .SetProperty(token => token.RevokedAtUtc, nowUtc)
                    .SetProperty(token => token.RevokedByIp, clientIp)
                    .SetProperty(token => token.ReasonRevoked, reason),
                ct);

        await BlacklistAccessTokensAsync(familyTokens.Select(token => (token.JwtId, token.CreatedAtUtc, token.AccessTokenExpiresAtUtc)), ct);
        logger.SessionRevoked(userId, tokenFamilyId, clientIp, reason);
        return true;
    }

    public async Task<bool> RevokeAllSessionsAsync(uint userId, string? clientIp, string reason, CancellationToken ct)
    {
        if (!await db.Users.AsNoTracking().AnyAsync(user => user.Id == userId, ct))
            return false;

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var userTokens = await db.RefreshTokens.AsNoTracking()
            .Where(token => token.UserId == userId)
            .Select(token => new { token.JwtId, token.CreatedAtUtc, token.AccessTokenExpiresAtUtc })
            .ToListAsync(ct);
        int revokedCount = await db.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters
                    .SetProperty(token => token.RevokedAtUtc, nowUtc)
                    .SetProperty(token => token.RevokedByIp, clientIp)
                    .SetProperty(token => token.ReasonRevoked, reason),
                ct);

        await BlacklistAccessTokensAsync(userTokens.Select(token => (token.JwtId, token.CreatedAtUtc, token.AccessTokenExpiresAtUtc)), ct);
        logger.AllSessionsRevoked(userId, revokedCount, clientIp);
        return true;
    }

    private async Task<AuthResponseDto?> HandleReuseAsync(uint tokenId, uint userId, Guid tokenFamilyId, string? clientIp, DateTime nowUtc, IDbContextTransaction transaction, CancellationToken ct)
    {
        bool? isRevoked = await db.RefreshTokens.AsNoTracking()
            .Where(token => token.Id == tokenId)
            .Select(token => (bool?)(token.RevokedAtUtc != null))
            .FirstOrDefaultAsync(ct);
        if (isRevoked != true)
        {
            logger.InvalidRefreshToken(clientIp);
            return null;
        }

        var familyTokens = await db.RefreshTokens.AsNoTracking()
            .Where(token => token.UserId == userId && token.TokenFamilyId == tokenFamilyId)
            .Select(token => new { token.JwtId, token.CreatedAtUtc, token.AccessTokenExpiresAtUtc })
            .ToListAsync(ct);
        await db.RefreshTokens
            .Where(token => token.UserId == userId
                            && token.TokenFamilyId == tokenFamilyId
                            && token.RevokedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters
                    .SetProperty(token => token.RevokedAtUtc, nowUtc)
                    .SetProperty(token => token.RevokedByIp, clientIp)
                    .SetProperty(token => token.ReasonRevoked, "Refresh token reuse detected"),
                ct);
        await transaction.CommitAsync(ct);
        await BlacklistAccessTokensAsync(familyTokens.Select(token => (token.JwtId, token.CreatedAtUtc, token.AccessTokenExpiresAtUtc)), ct);

        logger.RefreshTokenReuseDetected(userId, tokenFamilyId, clientIp);
        return null;
    }

    private Task BlacklistAccessTokensAsync(IEnumerable<(string JwtId, DateTime CreatedAtUtc, DateTime? AccessTokenExpiresAtUtc)> tokens, CancellationToken ct) => tokenBlacklistService.BlacklistAccessTokensAsync(tokens, timeProvider.GetUtcNow().UtcDateTime, TimeSpan.FromMinutes(jwtOptions.Value.AccessTokenExpirationMinutes), ct);
}