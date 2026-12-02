using Backend.Data;
using Backend.Logging;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;
using Backend.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Backend.Services;

public class AuthService(
    AppDbContext db,
    ILogger<AuthService> logger,
    IPasswordHasher passwordHasher,
    IRefreshTokenService refreshTokenService) : IAuthService {
    private readonly string _dummyPasswordHash = passwordHasher.HashPasswordForTimingEqualization();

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
            PasswordHash = passwordHasher.Hash(request.Password)
        };

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);

        var (response, refreshToken) = refreshTokenService.CreateTokenPair(
            user,
            clientIp,
            userAgent,
            request.DeviceName);
        db.RefreshTokens.Add(refreshToken);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        logger.UserRegistered(user.Id, clientIp);
        return response;
    }

    public async Task<AuthResponseDto?> LoginAsync(
        LoginRequestDto request,
        string? clientIp,
        string? userAgent,
        uint? currentUserId,
        string? currentJwtId,
        CancellationToken ct)
    {
        string? username = string.IsNullOrWhiteSpace(request.Username) ? null : request.Username;
        string? email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email;
        var user = await db.Users.AsNoTracking()
            .FirstOrDefaultAsync(candidate =>
                    username != null && candidate.Username == username
                    || email != null && candidate.Email == email,
                ct);

        string passwordHash = user?.PasswordHash ?? _dummyPasswordHash;
        bool passwordValid = passwordHasher.Verify(request.Password, passwordHash);
        if (user is null || !passwordValid)
        {
            logger.LoginFailed(clientIp);
            return null;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var (response, refreshToken) = refreshTokenService.CreateTokenPair(
            user,
            clientIp,
            userAgent,
            request.DeviceName);
        db.RefreshTokens.Add(refreshToken);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        if (currentUserId.HasValue && !string.IsNullOrEmpty(currentJwtId))
            await refreshTokenService.RevokeCurrentSessionAsync(
                currentUserId.Value,
                currentJwtId,
                clientIp,
                ct);

        logger.UserLoggedIn(user.Id, clientIp, refreshToken.TokenFamilyId);
        return response;
    }

    public Task<AuthResponseDto?> RefreshTokenAsync(
        RefreshTokenRequestDto request,
        string? clientIp,
        CancellationToken ct) =>
        refreshTokenService.RefreshAsync(request, clientIp, ct);

    public Task<bool> RevokeSessionByRefreshTokenAsync(
        string refreshToken,
        string? clientIp,
        CancellationToken ct) =>
        refreshTokenService.RevokeByRefreshTokenAsync(refreshToken, clientIp, ct);

    public Task<bool> RevokeCurrentSessionAsync(
        uint userId,
        string jwtId,
        string? clientIp,
        CancellationToken ct) =>
        refreshTokenService.RevokeCurrentSessionAsync(userId, jwtId, clientIp, ct);

    public Task<bool> RevokeSessionFamilyAsync(
        uint userId,
        Guid tokenFamilyId,
        string? clientIp,
        string reason,
        CancellationToken ct) =>
        refreshTokenService.RevokeSessionFamilyAsync(userId, tokenFamilyId, clientIp, reason, ct);

    public Task<bool> RevokeAllSessionsAsync(
        uint userId,
        string? clientIp,
        CancellationToken ct) =>
        refreshTokenService.RevokeAllSessionsAsync(userId, clientIp, ct);
}