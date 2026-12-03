namespace Backend.Services.Collaborators.Interfaces;

public interface IRefreshTokenHasher {
    string Hash(string refreshToken);
}