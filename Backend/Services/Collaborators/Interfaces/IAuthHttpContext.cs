namespace Backend.Services.Collaborators.Interfaces;

public readonly record struct CurrentAuthSession(uint? UserId, string? JwtId);

public interface IAuthHttpContext {
    string? ClientIp { get; }
    string? UserAgent { get; }
    CurrentAuthSession CurrentSession { get; }
    bool HasRefreshTokenCookie { get; }
    string? RefreshToken { get; }

    bool IsAllowedOrigin(bool requireOrigin = false);

    void SetRefreshTokenCookie(string refreshToken);

    void DeleteRefreshTokenCookie();
}