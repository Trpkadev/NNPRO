using Backend.Models.Entities;

namespace Backend.Services.Collaborators.Interfaces;

public interface IJwtTokenGenerator {
    (string AccessToken, string JwtId, DateTime ExpiresAtUtc) GenerateAccessToken(User user);

    string GenerateRefreshToken();
}