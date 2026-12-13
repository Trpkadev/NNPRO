using System.Text.Json.Serialization;

namespace Backend.Models.DTOs.Response;

public sealed record AuthUserDto {
    public required uint Id { get; init; }
    public required string Username { get; init; }
    public required string Email { get; init; }
    public required string Role { get; init; }
}

public sealed record AuthResponseDto {
    public required string AccessToken { get; init; }
    [JsonIgnore] public string RefreshToken { get; init; } = string.Empty;
    public required DateTimeOffset ExpiresAtUtc { get; init; }
    public required AuthUserDto User { get; init; }
    public string TokenType { get; init; } = "Bearer";
}