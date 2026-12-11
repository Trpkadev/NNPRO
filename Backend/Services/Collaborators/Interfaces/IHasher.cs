namespace Backend.Services.Collaborators.Interfaces;

public interface IHasher {
    Task<string> HashAsync(string passphrase, CancellationToken ct);

    Task<HashCheckResult> VerifyAsync(string passphrase, string passphraseHash, CancellationToken ct);

    string HashForTimingEqualization();
}

public enum HashCheckResult {
    Failed,
    Success,
    SuccessRehashNeeded
}