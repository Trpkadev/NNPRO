using System.Buffers.Text;
using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Backend.Configuration;
using Backend.Logging;
using Backend.Models.Entities;
using Backend.Services.Interfaces;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Backend.Services;

public class JwtTokenGenerator(IOptions<JwtOptions> jwtOptions, ILogger<JwtTokenGenerator> logger, TimeProvider timeProvider) : IJwtTokenGenerator {
    private static readonly JwtSecurityTokenHandler TokenHandler = new();

    public (string AccessToken, string JwtId, DateTime ExpiresAtUtc) GenerateAccessToken(User user)
    {
        var options = jwtOptions.Value;
        byte[] key = GetSigningKey(options);
        string jwtId = Guid.NewGuid().ToString("N");
        var issuedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        var expiresAtUtc = issuedAtUtc.AddMinutes(options.AccessTokenExpirationMinutes);

        Claim[] claims = [
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString(CultureInfo.InvariantCulture)),
            new(JwtRegisteredClaimNames.Jti, jwtId),
            new(JwtRegisteredClaimNames.Iat, EpochTime.GetIntDate(issuedAtUtc).ToString(CultureInfo.InvariantCulture), ClaimValueTypes.Integer64),
            new("name", user.Username),
            new("role", user.Role.ToString())
        ];

        var token = new JwtSecurityToken(
            options.Issuer,
            options.Audience,
            claims,
            issuedAtUtc,
            expiresAtUtc,
            new SigningCredentials(new SymmetricSecurityKey(key), SecurityAlgorithms.HmacSha256));

        string serializedToken = TokenHandler.WriteToken(token);
        logger.AccessTokenGenerated(jwtId, user.Id, user.Role, expiresAtUtc);

        return (serializedToken, jwtId, expiresAtUtc);
    }

    public string GenerateRefreshToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(64));

    private byte[] GetSigningKey(JwtOptions options)
    {
        byte[] key = string.IsNullOrEmpty(options.SecretKey) ? [] : Encoding.UTF8.GetBytes(options.SecretKey);
        if (key.Length >= 32)
            return key;

        logger.SigningKeyTooShort(key.Length);
        throw new InvalidOperationException(Resources.ErrorJwtSigningKeyTooShort);
    }
}