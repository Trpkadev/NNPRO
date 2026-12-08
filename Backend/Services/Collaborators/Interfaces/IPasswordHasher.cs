namespace Backend.Services.Collaborators.Interfaces;

public interface IPasswordHasher {
    Task<string> HashAsync(string password, CancellationToken ct = default);

    Task<PasswordCheckResult> VerifyAsync(string password, string passwordHash, CancellationToken ct = default);

    string HashPasswordForTimingEqualization();
}

public enum PasswordCheckResult {
    Failed,
    Success,
    SuccessRehashNeeded
}