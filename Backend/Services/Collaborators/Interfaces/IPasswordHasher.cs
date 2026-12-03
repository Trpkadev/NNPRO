namespace Backend.Services.Collaborators.Interfaces;

public interface IPasswordHasher {
    string Hash(string password);

    PasswordCheckResult Verify(string password, string passwordHash);

    string HashPasswordForTimingEqualization();
}

public enum PasswordCheckResult {
    Failed,
    Success,
    SuccessRehashNeeded
}