using Backend.Models.Entities;

namespace Backend.Logging;

internal static partial class AuthLog {
    [LoggerMessage(
        EventId = 9002,
        Level = LogLevel.Warning,
        Message = "Rejected request to {ActionName} due to disallowed or missing Origin header (TraceId: {TraceId})")]
    public static partial void OriginRejected(this ILogger logger, string actionName, string traceId);

    [LoggerMessage(
        EventId = 9003,
        Level = LogLevel.Information,
        Message = "Registered new user {UserId} from IP {ClientIp}")]
    public static partial void UserRegistered(this ILogger logger, uint userId, string? clientIp);

    [LoggerMessage(
        EventId = 9004,
        Level = LogLevel.Warning,
        Message = "Registration rejected: username or email already in use (ClientIp: {ClientIp})")]
    public static partial void RegistrationConflict(this ILogger logger, string? clientIp);

    [LoggerMessage(
        EventId = 9005,
        Level = LogLevel.Information,
        Message = "User {UserId} logged in from IP {ClientIp} (TokenFamilyId: {TokenFamilyId})")]
    public static partial void UserLoggedIn(this ILogger logger, uint userId, string? clientIp, Guid tokenFamilyId);

    [LoggerMessage(
        EventId = 9006,
        Level = LogLevel.Warning,
        Message = "Failed login attempt from IP {ClientIp}")]
    public static partial void LoginFailed(this ILogger logger, string? clientIp);

    [LoggerMessage(
        EventId = 9007,
        Level = LogLevel.Information,
        Message = "Refreshed token for user {UserId} from IP {ClientIp} (TokenFamilyId: {TokenFamilyId})")]
    public static partial void TokenRefreshed(this ILogger logger, uint userId, string? clientIp, Guid tokenFamilyId);

    [LoggerMessage(
        EventId = 9008,
        Level = LogLevel.Warning,
        Message = "Rejected invalid or expired refresh token from IP {ClientIp}")]
    public static partial void InvalidRefreshToken(this ILogger logger, string? clientIp);

    [LoggerMessage(
        EventId = 9009,
        Level = LogLevel.Warning,
        Message = "Refresh token reuse detected for user {UserId} in family {TokenFamilyId} from IP {ClientIp}; revoked entire token family")]
    public static partial void RefreshTokenReuseDetected(this ILogger logger, uint userId, Guid tokenFamilyId, string? clientIp);

    [LoggerMessage(
        EventId = 9010,
        Level = LogLevel.Information,
        Message = "Revoked session family {TokenFamilyId} for user {UserId} from IP {ClientIp} (Reason: {Reason})")]
    public static partial void SessionRevoked(this ILogger logger, uint userId, Guid tokenFamilyId, string? clientIp, string reason);

    [LoggerMessage(
        EventId = 9011,
        Level = LogLevel.Information,
        Message = "Blacklisted standalone access token {JwtId} for user {UserId} from IP {ClientIp}")]
    public static partial void AccessTokenBlacklisted(this ILogger logger, uint userId, string jwtId, string? clientIp);

    [LoggerMessage(
        EventId = 9012,
        Level = LogLevel.Information,
        Message = "Revoked all active sessions ({RevokedCount}) for user {UserId} (ClientIp: {ClientIp})")]
    public static partial void AllSessionsRevoked(this ILogger logger, uint userId, int revokedCount, string? clientIp);

    [LoggerMessage(
        EventId = 9013,
        Level = LogLevel.Warning,
        Message = "Denied course management access for user {UserId} on course {CourseId}")]
    public static partial void CourseManagementDenied(this ILogger logger, uint userId, uint courseId);

    [LoggerMessage(
        EventId = 9014,
        Level = LogLevel.Warning,
        Message = "Denied course access for user {UserId} on course {CourseId}")]
    public static partial void CourseAccessDenied(this ILogger logger, uint userId, uint courseId);

    [LoggerMessage(
        EventId = 9015,
        Level = LogLevel.Debug,
        Message = "Generated access token {JwtId} for user {UserId} with role {Role} (ExpiresAtUtc: {ExpiresAtUtc})")]
    public static partial void AccessTokenGenerated(this ILogger logger, string jwtId, uint userId, UserRole role, DateTime expiresAtUtc);

    [LoggerMessage(
        EventId = 9016,
        Level = LogLevel.Critical,
        Message = "JWT signing key configuration is invalid: key length {KeyLengthBytes} bytes is below minimum 32 bytes")]
    public static partial void SigningKeyTooShort(this ILogger logger, int keyLengthBytes);

    [LoggerMessage(
        EventId = 9017,
        Level = LogLevel.Debug,
        Message = "Blacklisted JWT {JwtId} for {RemainingLifetime}")]
    public static partial void TokenBlacklisted(this ILogger logger, string jwtId, TimeSpan remainingLifetime);

    [LoggerMessage(
        EventId = 9018,
        Level = LogLevel.Debug,
        Message = "Skipped blacklisting JWT {JwtId}: remaining lifetime {RemainingLifetime} is not positive")]
    public static partial void TokenBlacklistSkipped(this ILogger logger, string jwtId, TimeSpan remainingLifetime);

    [LoggerMessage(
        EventId = 9019,
        Level = LogLevel.Warning,
        Message = "Detected blacklisted JWT {JwtId}")]
    public static partial void BlacklistedTokenDetected(this ILogger logger, string jwtId);

    [LoggerMessage(
        EventId = 9020,
        Level = LogLevel.Information,
        Message = "Cleaned up {Count} expired refresh tokens.")]
    public static partial void ExpiredRefreshTokenCleanup(this ILogger logger, int count);

    [LoggerMessage(
        EventId = 9021,
        Level = LogLevel.Error,
        Message = "Error occurred while cleaning up expired refresh tokens.")]
    public static partial void ExpiredRefreshTokenCleanupFailed(this ILogger logger);
}