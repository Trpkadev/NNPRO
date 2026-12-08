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

        AuthUserDto userDto = new(user.Id, user.Username, user.Email, user.Role.ToString());
        return (new AuthResponseDto(accessToken, refreshTokenValue, expiresAtUtc, userDto), refreshToken);
    }

    public async Task<AuthResponseDto?> RefreshAsync(RefreshTokenRequestDto request, string? clientIp, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            logger.InvalidRefreshToken(clientIp);
            return null;
        }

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
        {
            await transaction.RollbackAsync(ct);
            return await HandleReuseAsync(currentToken.Id, currentToken.UserId, currentToken.TokenFamilyId, clientIp, ct);
        }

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
            await transaction.RollbackAsync(ct);
            await BlacklistAccessTokensAsync([(currentToken.JwtId, currentToken.CreatedAtUtc, currentToken.AccessTokenExpiresAtUtc)], ct);
            logger.InvalidRefreshToken(clientIp);
            return null;
        }

        (string accessToken, string newJwtId, var expiresAtUtc) = jwtTokenGenerator.GenerateAccessToken(user);
        var issuedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        var refreshTokenExpiresAtUtc = issuedAtUtc.AddDays(jwtOptions.Value.RefreshTokenExpirationDays);
        db.RefreshTokens.Add(new RefreshToken {
            UserId = user.Id,
            JwtId = newJwtId,
            TokenHash = newRefreshTokenHash,
            TokenFamilyId = currentToken.TokenFamilyId,
            CreatedAtUtc = issuedAtUtc,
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
        AuthUserDto userDto = new(user.Id, user.Username, user.Email, user.Role.ToString());
        return new AuthResponseDto(accessToken, newRefreshTokenValue, expiresAtUtc, userDto);
    }

    public async Task<bool> RevokeByRefreshTokenAsync(string refreshToken, string? clientIp, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
            return false;

        string tokenHash = refreshTokenHasher.Hash(refreshToken);
        var storedToken = await db.RefreshTokens.AsNoTracking()
            .Where(token => token.TokenHash == tokenHash)
            .Select(token => new { token.UserId, token.TokenFamilyId })
            .FirstOrDefaultAsync(ct);
        return storedToken is not null && await RevokeSessionFamilyAsync(storedToken.UserId, storedToken.TokenFamilyId, clientIp, "Session revoked", ct);
    }

    public async Task<bool> RevokeCurrentSessionAsync(uint userId, string jwtId, string? clientIp, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(jwtId))
            return false;

        var tokenFamilyId = await db.RefreshTokens.AsNoTracking()
            .Where(token => token.UserId == userId && token.JwtId == jwtId)
            .Select(token => (Guid?)token.TokenFamilyId)
            .FirstOrDefaultAsync(ct);
        if (tokenFamilyId.HasValue && await RevokeSessionFamilyAsync(userId, tokenFamilyId.Value, clientIp, "Session revoked", ct))
            return true;

        await tokenBlacklistService.BlacklistTokenAsync(jwtId, TimeSpan.FromMinutes(jwtOptions.Value.AccessTokenExpirationMinutes), ct);
        logger.AccessTokenBlacklisted(userId, jwtId, clientIp);
        return true;
    }

    public async Task<bool> RevokeSessionFamilyAsync(uint userId, Guid tokenFamilyId, string? clientIp, string reason, CancellationToken ct)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var accessTokenLifetime = TimeSpan.FromMinutes(jwtOptions.Value.AccessTokenExpirationMinutes);
        var accessTokenCutoffUtc = nowUtc - accessTokenLifetime;

        var activeAccessTokens = await db.RefreshTokens.AsNoTracking()
            .Where(token => token.UserId == userId
                            && token.TokenFamilyId == tokenFamilyId
                            && (token.AccessTokenExpiresAtUtc > nowUtc || token.AccessTokenExpiresAtUtc == null && token.CreatedAtUtc > accessTokenCutoffUtc))
            .Select(token => new { token.JwtId, token.CreatedAtUtc, token.AccessTokenExpiresAtUtc })
            .ToListAsync(ct);

        int revokedCount = await db.RefreshTokens
            .Where(token => token.UserId == userId
                            && token.TokenFamilyId == tokenFamilyId
                            && token.RevokedAtUtc == null
                            && token.ExpiresAtUtc > nowUtc)
            .ExecuteUpdateAsync(setters => setters
                    .SetProperty(token => token.RevokedAtUtc, nowUtc)
                    .SetProperty(token => token.RevokedByIp, clientIp)
                    .SetProperty(token => token.ReasonRevoked, reason),
                ct);

        if (revokedCount == 0)
            return false;

        await tokenBlacklistService.BlacklistAccessTokensAsync(activeAccessTokens.Select(token => (token.JwtId, token.CreatedAtUtc, token.AccessTokenExpiresAtUtc)), nowUtc, accessTokenLifetime, ct);
        logger.SessionRevoked(userId, tokenFamilyId, clientIp, reason);
        return true;
    }

    public async Task<bool> RevokeAllSessionsAsync(uint userId, string? clientIp, string reason, CancellationToken ct)
    {
        if (!await db.Users.AsNoTracking().AnyAsync(user => user.Id == userId, ct))
            return false;

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var accessTokenLifetime = TimeSpan.FromMinutes(jwtOptions.Value.AccessTokenExpirationMinutes);
        var accessTokenCutoffUtc = nowUtc - accessTokenLifetime;

        var activeAccessTokens = await db.RefreshTokens.AsNoTracking()
            .Where(token => token.UserId == userId
                            && (token.AccessTokenExpiresAtUtc > nowUtc || token.AccessTokenExpiresAtUtc == null && token.CreatedAtUtc > accessTokenCutoffUtc))
            .Select(token => new { token.JwtId, token.CreatedAtUtc, token.AccessTokenExpiresAtUtc })
            .ToListAsync(ct);

        int revokedCount = await db.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAtUtc == null && token.ExpiresAtUtc > nowUtc)
            .ExecuteUpdateAsync(setters => setters
                    .SetProperty(token => token.RevokedAtUtc, nowUtc)
                    .SetProperty(token => token.RevokedByIp, clientIp)
                    .SetProperty(token => token.ReasonRevoked, reason),
                ct);

        await tokenBlacklistService.BlacklistAccessTokensAsync(activeAccessTokens.Select(token => (token.JwtId, token.CreatedAtUtc, token.AccessTokenExpiresAtUtc)), nowUtc, accessTokenLifetime, ct);
        logger.AllSessionsRevoked(userId, revokedCount, clientIp);
        return true;
    }

    private async Task<AuthResponseDto?> HandleReuseAsync(uint tokenId, uint userId, Guid tokenFamilyId, string? clientIp, CancellationToken ct)
    {
        var tokenState = await db.RefreshTokens.AsNoTracking()
            .Where(token => token.Id == tokenId)
            .Select(token => new { token.RevokedAtUtc, token.ReplacedByTokenHash, token.ReasonRevoked })
            .FirstOrDefaultAsync(ct);

        if (tokenState?.RevokedAtUtc is null)
        {
            logger.InvalidRefreshToken(clientIp);
            return null;
        }

        bool wasRotated = tokenState.ReplacedByTokenHash is not null || string.Equals(tokenState.ReasonRevoked, "Rotated", StringComparison.Ordinal);
        if (!wasRotated)
        {
            logger.InvalidRefreshToken(clientIp);
            return null;
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var accessTokenLifetime = TimeSpan.FromMinutes(jwtOptions.Value.AccessTokenExpirationMinutes);
        var accessTokenCutoffUtc = nowUtc - accessTokenLifetime;

        var familyTokens = await db.RefreshTokens.AsNoTracking()
            .Where(token => token.UserId == userId
                            && token.TokenFamilyId == tokenFamilyId
                            && (token.AccessTokenExpiresAtUtc > nowUtc || token.AccessTokenExpiresAtUtc == null && token.CreatedAtUtc > accessTokenCutoffUtc))
            .Select(token => new { token.JwtId, token.CreatedAtUtc, token.AccessTokenExpiresAtUtc })
            .ToListAsync(ct);

        await db.RefreshTokens
            .Where(token => token.UserId == userId
                            && token.TokenFamilyId == tokenFamilyId
                            && token.RevokedAtUtc == null
                            && token.ExpiresAtUtc > nowUtc)
            .ExecuteUpdateAsync(setters => setters
                    .SetProperty(token => token.RevokedAtUtc, nowUtc)
                    .SetProperty(token => token.RevokedByIp, clientIp)
                    .SetProperty(token => token.ReasonRevoked, "Refresh token reuse detected"),
                ct);

        await tokenBlacklistService.BlacklistAccessTokensAsync(familyTokens.Select(token => (token.JwtId, token.CreatedAtUtc, token.AccessTokenExpiresAtUtc)), nowUtc, accessTokenLifetime, ct);

        logger.RefreshTokenReuseDetected(userId, tokenFamilyId, clientIp);
        return null;
    }

    private Task BlacklistAccessTokensAsync(IEnumerable<(string JwtId, DateTime CreatedAtUtc, DateTime? AccessTokenExpiresAtUtc)> tokens, CancellationToken ct) => tokenBlacklistService.BlacklistAccessTokensAsync(tokens, timeProvider.GetUtcNow().UtcDateTime, TimeSpan.FromMinutes(jwtOptions.Value.AccessTokenExpirationMinutes), ct);
}