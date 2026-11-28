namespace Backend.Logging;

internal static partial class UserLog {
    [LoggerMessage(
        EventId = 3002,
        Level = LogLevel.Information,
        Message = "User {ActorUserId} updated account {TargetUserId} and revoked active sessions")]
    public static partial void UserUpdated(this ILogger logger, uint actorUserId, uint targetUserId);

    [LoggerMessage(
        EventId = 3003,
        Level = LogLevel.Warning,
        Message = "Blocked update of account {TargetUserId} by user {ActorUserId}: username or email is already in use")]
    public static partial void UserIdentityConflict(this ILogger logger, uint targetUserId, uint actorUserId);

    [LoggerMessage(
        EventId = 3004,
        Level = LogLevel.Information,
        Message = "User {ActorUserId} deleted account {TargetUserId}")]
    public static partial void UserDeleted(this ILogger logger, uint actorUserId, uint targetUserId);
}