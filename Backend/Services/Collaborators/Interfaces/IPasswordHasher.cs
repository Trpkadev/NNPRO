namespace Backend.Services.Collaborators.Interfaces;

public interface IPasswordHasher {
    string Hash(string password);

    bool Verify(string password, string passwordHash);

    string HashPasswordForTimingEqualization();
}