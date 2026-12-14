using Backend.Configuration;
using Backend.Data;
using Backend.Exceptions;
using Backend.Logging;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;
using Backend.Services.Collaborators.Interfaces;
using Backend.Services.UseCases.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Backend.Services.UseCases;

public sealed class AuthService(AppDbContext db, IHasher hasher, TimeProvider timeProvider, IRefreshTokenService refreshTokenService, ILoginThrottleService loginThrottle, IOptions<JwtOptions> jwtOptions, ILogger<AuthService> logger) : IAuthService {
    private readonly int _maxActiveSessionsPerUser = jwtOptions.Value.MaxActiveSessionsPerUser;

    public async Task<AuthResponseDto?> RegisterAsync(RegisterRequestDto request, string? clientIp, string? userAgent, CancellationToken ct)
    {
        bool userExists = await db.Users.AsNoTracking()
            .AnyAsync(user => user.Username == request.Username || user.Email == request.Email, ct);

        if (userExists)
        {
            _ = await hasher.HashAsync(request.Password, ct);
            logger.RegistrationConflict(clientIp);
            return null;
        }

        User user = new() {
            Username = request.Username,
            Email = request.Email,
            PasswordHash = await hasher.HashAsync(request.Password, ct)
        };

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            db.Users.Add(user);
            await db.SaveChangesAsync(ct);

            var (response, refreshToken) = refreshTokenService.CreateTokenPair(user, clientIp, userAgent, request.DeviceName);
            db.RefreshTokens.Add(refreshToken);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            logger.UserRegistered(user.Id, clientIp);
            return response;
        }
        catch (DbUpdateException ex) when (ex.InnerException is MySqlException { Number: 1062 })
        {
            await transaction.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            logger.RegistrationConflict(clientIp);
            return null;
        }
    }

    public async Task<AuthResponseDto?> LoginAsync(LoginRequestDto request, string? clientIp, string? userAgent, uint? currentUserId, string? currentJwtId, CancellationToken ct)
    {
        bool hasUsername = !string.IsNullOrWhiteSpace(request.Username);
        bool hasEmail = !string.IsNullOrWhiteSpace(request.Email);

        if (!hasUsername && !hasEmail)
        {
            logger.LoginFailed(clientIp);
            return null;
        }

        if (await loginThrottle.IsBlockedAsync(request.Username, request.Email, clientIp, ct))
        {
            logger.LoginFailed(clientIp);
            throw new TooManyRequestsException(Resources.TooManyLoginAttemptsDetail);
        }

        var userQuery = db.Users.AsNoTracking();
        userQuery = hasUsername && hasEmail
            ? userQuery.Where(candidate => candidate.Username == request.Username && candidate.Email == request.Email)
            : hasUsername
                ? userQuery.Where(candidate => candidate.Username == request.Username)
                : userQuery.Where(candidate => candidate.Email == request.Email);

        var user = await userQuery.FirstOrDefaultAsync(ct);
        if (user is not null && await loginThrottle.IsUserBlockedAsync(user.Id, ct))
        {
            logger.LoginFailed(clientIp);
            throw new TooManyRequestsException(Resources.TooManyLoginAttemptsDetail);
        }

        string passwordHash = user?.PasswordHash ?? hasher.HashForTimingEqualization();
        var passwordValid = await hasher.VerifyAsync(request.Password, passwordHash, ct);
        if (user is null || passwordValid == HashCheckResult.Failed)
        {
            await loginThrottle.RecordFailureAsync(request.Username, request.Email, user?.Id, clientIp, ct);
            logger.LoginFailed(clientIp);
            return null;
        }

        await loginThrottle.ResetAccountAsync(user.Username, user.Email, user.Id, ct);

        string? rehashedPassword = passwordValid == HashCheckResult.SuccessRehashNeeded ? await hasher.HashAsync(request.Password, ct) : null;

        var (response, refreshToken) = refreshTokenService.CreateTokenPair(user, clientIp, userAgent, request.DeviceName);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (rehashedPassword is not null)
            await db.Users.Where(u => u.Id == user.Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(u => u.PasswordHash, rehashedPassword), ct);

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var oldestExcessFamilyIds = await db.RefreshTokens.Where(t => t.UserId == user.Id && t.RevokedAtUtc == null && t.ExpiresAtUtc > nowUtc)
            .OrderByDescending(t => t.CreatedAtUtc)
            .Skip(_maxActiveSessionsPerUser - 1)
            .Select(t => t.TokenFamilyId)
            .ToListAsync(ct);

        List<(string JwtId, DateTime CreatedAtUtc, DateTime? AccessTokenExpiresAtUtc)> evictedTokens = [];
        if (oldestExcessFamilyIds.Count > 0)
        {
            var rawEvicted = await db.RefreshTokens
                .Where(t => oldestExcessFamilyIds.Contains(t.TokenFamilyId) && t.RevokedAtUtc == null)
                .Select(t => new { t.JwtId, t.CreatedAtUtc, t.AccessTokenExpiresAtUtc })
                .ToListAsync(ct);

            evictedTokens = [
                .. rawEvicted
                    .Where(t => !string.IsNullOrWhiteSpace(t.JwtId))
                    .Select(t => (t.JwtId, t.CreatedAtUtc, t.AccessTokenExpiresAtUtc))
            ];

            await db.RefreshTokens.Where(t => oldestExcessFamilyIds.Contains(t.TokenFamilyId) && t.RevokedAtUtc == null)
                .ExecuteUpdateAsync(setters => setters
                        .SetProperty(t => t.RevokedAtUtc, nowUtc)
                        .SetProperty(t => t.ReasonRevoked, "Session limit exceeded"),
                    ct);
        }

        db.RefreshTokens.Add(refreshToken);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        if (evictedTokens.Count > 0)
            await refreshTokenService.BlacklistAccessTokensAsync(evictedTokens, ct);

        if (currentUserId.HasValue && !string.IsNullOrWhiteSpace(currentJwtId))
            await refreshTokenService.RevokeCurrentSessionAsync(currentUserId.Value, currentJwtId, clientIp, ct);

        logger.UserLoggedIn(user.Id, clientIp, refreshToken.TokenFamilyId);
        return response;
    }
}