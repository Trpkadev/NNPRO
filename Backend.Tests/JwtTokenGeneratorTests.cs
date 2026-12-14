using System.IdentityModel.Tokens.Jwt;
using Backend.Configuration;
using Backend.Models.Entities;
using Backend.Services.Collaborators;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Backend.Tests;

public class JwtTokenGeneratorTests {

    private static JwtTokenGenerator Create(string secret = "0123456789abcdef0123456789abcdef")
    {
        var opts = Options.Create(new JwtOptions {
            SecretKey = secret,
            Issuer = "test-issuer",
            Audience = "test-audience",
            AccessTokenExpirationMinutes = 15,
            RefreshTokenExpirationDays = 7,
            MaxActiveSessionsPerUser = 10,
            ConcurrentRotationGraceSeconds = 5
        });

        return new JwtTokenGenerator(opts, NullLogger<JwtTokenGenerator>.Instance, new FixedClock(new DateTimeOffset(2026, 5, 1, 10, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void Access_token_has_expected_claims_and_expiry()
    {
        var generator = Create();
        var user = new User {
            Id = 42,
            Username = "alice",
            Email = "alice@test.local",
            Role = UserRole.Instructor
        };

        (string token, string jwtId, var expires) = generator.GenerateAccessToken(user);
        var parsed = new JwtSecurityTokenHandler().ReadJwtToken(token);

        Assert.Equal(new DateTime(2026, 5, 1, 10, 15, 0, DateTimeKind.Utc), expires);
        Assert.Equal(32, jwtId.Length);
        Assert.Equal("test-issuer", parsed.Issuer);
        Assert.Contains("test-audience", parsed.Audiences);
        Assert.Equal("42", parsed.Claims.Single(c => c.Type == JwtRegisteredClaimNames.Sub).Value);
        Assert.Equal(jwtId, parsed.Claims.Single(c => c.Type == JwtRegisteredClaimNames.Jti).Value);
        Assert.Equal("alice", parsed.Claims.Single(c => c.Type == "name").Value);
        Assert.Equal("Instructor", parsed.Claims.Single(c => c.Type == "role").Value);
        Assert.Equal(expires, parsed.ValidTo);
    }

    [Fact]
    public void Refresh_tokens_are_unique_and_url_safe()
    {
        var generator = Create();
        string a = generator.GenerateRefreshToken();
        string b = generator.GenerateRefreshToken();

        Assert.NotEqual(a, b);
        Assert.Equal(86, a.Length);
        Assert.DoesNotContain("+", a);
        Assert.DoesNotContain("/", a);
        Assert.DoesNotContain("=", a);
    }

    [Fact]
    public void Short_signing_key_is_rejected()
    {
        var generator = Create("too-short");
        var user = new User {
            Id = 1,
            Username = "bob",
            Email = "bob@test.local",
            Role = UserRole.Student
        };

        Assert.Throws<InvalidOperationException>(() => generator.GenerateAccessToken(user));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider {
        public override DateTimeOffset GetUtcNow() => now;
    }
}