using Backend.Data;
using Backend.Logging;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;
using Backend.Services.Collaborators.Interfaces;
using Backend.Services.UseCases.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Backend.Services.UseCases;

public class AuthService(AppDbContext db, ILogger<AuthService> logger, IPasswordHasher passwordHasher, IRefreshTokenService refreshTokenService) : IAuthService {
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

        var (response, refreshToken) = refreshTokenService.CreateTokenPair(user, clientIp, userAgent, request.DeviceName);
        db.RefreshTokens.Add(refreshToken);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        logger.UserRegistered(user.Id, clientIp);
        return response;
    }

    public async Task<AuthResponseDto?> LoginAsync(LoginRequestDto request, string? clientIp, string? userAgent, uint? currentUserId, string? currentJwtId, CancellationToken ct)
    {
        bool hasUsername = !string.IsNullOrWhiteSpace(request.Username);
        bool hasEmail = !string.IsNullOrWhiteSpace(request.Email);

        var userQuery = db.Users.AsNoTracking();
        userQuery = hasUsername && hasEmail
            ? userQuery.Where(candidate => candidate.Username == request.Username || candidate.Email == request.Email)
            : hasUsername
                ? userQuery.Where(candidate => candidate.Username == request.Username)
                : userQuery.Where(candidate => candidate.Email == request.Email);

        var user = await userQuery.FirstOrDefaultAsync(ct);

        string passwordHash = user?.PasswordHash ?? passwordHasher.HashPasswordForTimingEqualization();
        var passwordValid = passwordHasher.Verify(request.Password, passwordHash);
        if (user is null || passwordValid == PasswordCheckResult.Failed)
        {
            logger.LoginFailed(clientIp);
            return null;
        }

        var (response, refreshToken) = refreshTokenService.CreateTokenPair(user, clientIp, userAgent, request.DeviceName);
        db.RefreshTokens.Add(refreshToken);

        if (passwordValid == PasswordCheckResult.SuccessRehashNeeded)
        {
            string rehashedPassword = passwordHasher.Hash(request.Password);
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await db.Users.Where(u => u.Id == user.Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(u => u.PasswordHash, rehashedPassword), ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        else
            await db.SaveChangesAsync(ct);

        if (currentUserId.HasValue && !string.IsNullOrEmpty(currentJwtId))
            await refreshTokenService.RevokeCurrentSessionAsync(currentUserId.Value, currentJwtId, clientIp, ct);

        logger.UserLoggedIn(user.Id, clientIp, refreshToken.TokenFamilyId);
        return response;
    }
}