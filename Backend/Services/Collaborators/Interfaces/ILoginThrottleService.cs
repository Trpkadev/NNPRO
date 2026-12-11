namespace Backend.Services.Collaborators.Interfaces;

public interface ILoginThrottleService {
    internal const int MaxAccountFailures = 5;
    internal const int MaxIpFailures = 20;
    internal static readonly TimeSpan LockoutWindow = TimeSpan.FromMinutes(5);

    public Task<bool> IsBlockedAsync(string? username, string? email, string? clientIp, CancellationToken ct);

    Task<bool> IsUserBlockedAsync(uint userId, CancellationToken ct);

    public Task RecordFailureAsync(string? username, string? email, uint? userId, string? clientIp, CancellationToken ct);

    public Task ResetAccountAsync(string username, string email, uint userId, CancellationToken ct);
}