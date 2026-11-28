using Backend.Models.Entities;

namespace Backend.Logging;

internal static partial class AdminLog {
    [LoggerMessage(
        EventId = 10002,
        Level = LogLevel.Information,
        Message = "Admin {AdminUserId} changed role of user {TargetUserId} from {OldRole} to {NewRole}")]
    public static partial void UserRoleUpdated(this ILogger logger, uint adminUserId, uint targetUserId, UserRole oldRole, UserRole newRole);

    [LoggerMessage(
        EventId = 10003,
        Level = LogLevel.Information,
        Message = "Admin {AdminUserId} revoked session {SessionId} for user {TargetUserId} (AdminIp: {AdminIp})")]
    public static partial void UserSessionRevoked(this ILogger logger, uint adminUserId, uint targetUserId, Guid sessionId, string? adminIp);

    [LoggerMessage(
        EventId = 10004,
        Level = LogLevel.Information,
        Message = "Admin {AdminUserId} revoked all sessions for user {TargetUserId} (AdminIp: {AdminIp})")]
    public static partial void AllUserSessionsRevoked(this ILogger logger, uint adminUserId, uint targetUserId, string? adminIp);
}