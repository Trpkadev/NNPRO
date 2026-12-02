namespace Backend.Services.Interfaces;

public interface IRefreshTokenHasher {
    string Hash(string refreshToken);
}
