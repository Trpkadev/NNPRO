// Models/DTOs/Response/AuthResponseDto.cs
using System.Text.Json.Serialization;

namespace Backend.Models.DTOs.Response;

public sealed record AuthUserDto(
    uint Id,
    string Username,
    string Email,
    string Role);

// Pro login, register i refresh: POST /api/auth/refresh
public sealed record AuthResponseDto(
    string AccessToken,
    [property: JsonIgnore] string RefreshToken,
    DateTimeOffset ExpiresAtUtc,
    AuthUserDto User,
    string TokenType = "Bearer");