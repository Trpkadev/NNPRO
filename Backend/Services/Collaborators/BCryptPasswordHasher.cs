using Backend.Services.Collaborators.Interfaces;

namespace Backend.Services.Collaborators;

public sealed class BCryptPasswordHasher : IPasswordHasher {
    private readonly Lazy<string> _timingEqualizationHash = new(() => BCrypt.Net.BCrypt.HashPassword("dummy-password-timing-equalizer"));

    public string Hash(string password) => BCrypt.Net.BCrypt.HashPassword(password);

    public bool Verify(string password, string passwordHash) => BCrypt.Net.BCrypt.Verify(password, passwordHash);

    public string HashPasswordForTimingEqualization() => _timingEqualizationHash.Value;
}