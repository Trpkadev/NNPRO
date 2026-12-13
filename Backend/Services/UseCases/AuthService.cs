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

namespace Backend.Services.UseCases;

public sealed class AuthService(AppDbContext db, IHasher hasher, IOptions<JwtOptions> jwtOptions, TimeProvider timeProvider, IRefreshTokenService refreshTokenService, ILoginThrottleService loginThrottle, ITokenBlacklistService tokenBlacklist, ILogger<AuthService> logger) : IAuthService {
    private const int MaxActiveSessionsPerUser = 10;

    public async Task<AuthResponseDto?> RegisterAsync(RegisterRequestDto request, string? clientIp, string? userAgent, CancellationToken ct)
    {
        bool userExists = await db.Users.AsNoTracking()
            .AnyAsync(user => user.Username == request.Username || user.Email == request.Email, ct);
        if (userExists)
        {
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
        catch (DbUpdateException)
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
            .Skip(MaxActiveSessionsPerUser - 1)
            .Select(t => t.TokenFamilyId)
            .ToListAsync(ct);

        List<string> evictedJwtIds = [];
        if (oldestExcessFamilyIds.Count > 0)
        {
            evictedJwtIds = await db.RefreshTokens
                .Where(t => oldestExcessFamilyIds.Contains(t.TokenFamilyId) && t.RevokedAtUtc == null && t.ExpiresAtUtc > nowUtc)
                .Select(t => t.JwtId)
                .Where(jwtId => !string.IsNullOrWhiteSpace(jwtId))
                .Distinct()
                .ToListAsync(ct);

            await db.RefreshTokens.Where(t => oldestExcessFamilyIds.Contains(t.TokenFamilyId) && t.RevokedAtUtc == null)
                .ExecuteUpdateAsync(setters => setters
                        .SetProperty(t => t.RevokedAtUtc, nowUtc),
                    ct);
        }

        db.RefreshTokens.Add(refreshToken);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        var accessTokenLifetime = TimeSpan.FromMinutes(jwtOptions.Value.AccessTokenExpirationMinutes);
        foreach (string jwtId in evictedJwtIds)
            await tokenBlacklist.BlacklistTokenAsync(jwtId, accessTokenLifetime, ct);

        if (currentUserId.HasValue && !string.IsNullOrWhiteSpace(currentJwtId))
            await refreshTokenService.RevokeCurrentSessionAsync(currentUserId.Value, currentJwtId, clientIp, ct);

        logger.UserLoggedIn(user.Id, clientIp, refreshToken.TokenFamilyId);
        return response;
    }
}