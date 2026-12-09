using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text;
using Backend.Configuration;
using Backend.Models.Entities;
using Backend.Services.Collaborators;
using Backend.Services.Collaborators.Interfaces;
using Konscious.Security.Cryptography;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Backend.UnitTests.Services.Collaborators;

public sealed class PasswordAndTokenSecurityTests {
    #region Argon2PasswordHasher

    [Fact]
    public async Task Argon2PasswordHasher_HashesAndVerifiesCurrentWeakLegacyAndMalformedHashes()
    {
        var hasher = new Argon2PasswordHasher();

        await Should.ThrowAsync<ArgumentException>(() => hasher.HashAsync(""));
        await Should.ThrowAsync<ArgumentException>(() => hasher.HashAsync(null!));

        string hash = await hasher.HashAsync("CorrectHorseBatteryStaple!");
        hash.ShouldStartWith("$argon2id$v=19$m=19456,t=2,p=1$");

        (await hasher.VerifyAsync("CorrectHorseBatteryStaple!", hash)).ShouldBe(PasswordCheckResult.Success);
        (await hasher.VerifyAsync("WrongPassword", hash)).ShouldBe(PasswordCheckResult.Failed);
        (await hasher.VerifyAsync("", hash)).ShouldBe(PasswordCheckResult.Failed);
        (await hasher.VerifyAsync("pwd", "")).ShouldBe(PasswordCheckResult.Failed);
        (await hasher.VerifyAsync("pwd", "unknown-format")).ShouldBe(PasswordCheckResult.Failed);
        (await hasher.VerifyAsync("pwd", "$argon2id$v=18$m=19456,t=2,p=1$AA$AA")).ShouldBe(PasswordCheckResult.Failed);
        (await hasher.VerifyAsync("pwd", "$argon2id$v=19$m=0,t=2,p=1$AA$AA")).ShouldBe(PasswordCheckResult.Failed);
        (await hasher.VerifyAsync("pwd", "$argon2id$v=19$x=1,t=2,p=1$AA$AA")).ShouldBe(PasswordCheckResult.Failed);
        (await hasher.VerifyAsync("pwd", "$argon2id$v=19$m=19456,t=2,p=1$***bad-b64***$AA")).ShouldBe(PasswordCheckResult.Failed);

        // Timing equalization hash is lazily cached and valid PHC format
        string dummy1 = hasher.HashPasswordForTimingEqualization();
        string dummy2 = hasher.HashPasswordForTimingEqualization();
        dummy1.ShouldBe(dummy2);
        dummy1.ShouldStartWith("$argon2id$v=19$");

        // Legacy BCrypt -> SuccessRehashNeeded on match, Failed on mismatch
        string bcryptHash = BCrypt.Net.BCrypt.HashPassword("LegacyPass123!", workFactor: 4);
        (await hasher.VerifyAsync("LegacyPass123!", bcryptHash)).ShouldBe(PasswordCheckResult.SuccessRehashNeeded);
        (await hasher.VerifyAsync("WrongPass", bcryptHash)).ShouldBe(PasswordCheckResult.Failed);

        // Weaker Argon2id params -> SuccessRehashNeeded
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        using var weakArgon = new Argon2id(Encoding.UTF8.GetBytes("WeakParamPass")) {
            Salt = salt,
            MemorySize = 1024,
            Iterations = 1,
            DegreeOfParallelism = 1
        };
        byte[] weakBytes = weakArgon.GetBytes(32);
        string weakEncoded = $"$argon2id$v=19$m=1024,t=1,p=1${Convert.ToBase64String(salt).TrimEnd('=')}${Convert.ToBase64String(weakBytes).TrimEnd('=')}";
        (await hasher.VerifyAsync("WeakParamPass", weakEncoded)).ShouldBe(PasswordCheckResult.SuccessRehashNeeded);
    }

    #endregion

    #region RefreshTokenHasher & PaginationPolicy

    [Fact]
    public void RefreshTokenHasher_ReturnsDeterministicUppercaseSha256Hex()
    {
        var hasher = new RefreshTokenHasher();

        string h1 = hasher.Hash("sample-refresh-token");
        string h2 = hasher.Hash("sample-refresh-token");
        string h3 = hasher.Hash("different-token");

        h1.ShouldBe(h2);
        h1.ShouldNotBe(h3);
        h1.Length.ShouldBe(64);
        h1.ShouldBe(h1.ToUpperInvariant());
    }

    [Fact]
    public void PaginationPolicy_ExposesConfiguredLimit()
    {
        var policy = new PaginationPolicy(Options.Create(new DatabaseLimitsOptions { MaxItemsLoadedWithoutPagination = 123 }));
        policy.MaxUnpagedItems.ShouldBe(123);
    }

    #endregion

    #region JwtTokenGenerator

    [Fact]
    public void JwtTokenGenerator_GeneratesExpectedClaimsAndValidatesKeyLength()
    {
        var fakeTime = new FakeTimeProvider(new DateTimeOffset(2026, 5, 1, 10, 0, 0, TimeSpan.Zero));
        var options = Options.Create(new JwtOptions {
            SecretKey = "0123456789abcdef0123456789abcdef",
            Issuer = "test-issuer",
            Audience = "test-audience",
            AccessTokenExpirationMinutes = 15,
            RefreshTokenExpirationDays = 7
        });

        var generator = new JwtTokenGenerator(options, NullLogger<JwtTokenGenerator>.Instance, fakeTime);
        var user = new User { Id = 42, Username = "alice", Email = "alice@test.local", Role = UserRole.Instructor };

        var (accessToken, jwtId, expiresAtUtc) = generator.GenerateAccessToken(user);

        expiresAtUtc.ShouldBe(new DateTime(2026, 5, 1, 10, 15, 0, DateTimeKind.Utc));
        jwtId.Length.ShouldBe(32);

        var parsed = new JwtSecurityTokenHandler().ReadJwtToken(accessToken);
        parsed.Issuer.ShouldBe("test-issuer");
        parsed.Audiences.ShouldContain("test-audience");
        parsed.Claims.First(c => c.Type == JwtRegisteredClaimNames.Sub).Value.ShouldBe("42");
        parsed.Claims.First(c => c.Type == JwtRegisteredClaimNames.Jti).Value.ShouldBe(jwtId);
        parsed.Claims.First(c => c.Type == "name").Value.ShouldBe("alice");
        parsed.Claims.First(c => c.Type == "role").Value.ShouldBe("Instructor");
        parsed.ValidTo.ShouldBe(expiresAtUtc);

        string rt1 = generator.GenerateRefreshToken();
        string rt2 = generator.GenerateRefreshToken();
        rt1.ShouldNotBe(rt2);
        rt1.Length.ShouldBe(86); // 64 bytes Base64Url unpadded
        rt1.ShouldNotContain("+");
        rt1.ShouldNotContain("/");
        rt1.ShouldNotContain("=");

        var shortKeyGenerator = new JwtTokenGenerator(
            Options.Create(new JwtOptions { SecretKey = "too-short", Issuer = "i", Audience = "a", AccessTokenExpirationMinutes = 10, RefreshTokenExpirationDays = 1 }),
            NullLogger<JwtTokenGenerator>.Instance,
            fakeTime);

        Should.Throw<InvalidOperationException>(() => shortKeyGenerator.GenerateAccessToken(user));
    }

    #endregion

    #region TokenBlacklistService & TokenBlacklistExtensions

    [Fact]
    public async Task TokenBlacklistService_HandlesValidEmptyAndExpiredTokens()
    {
        IDistributedCache cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        var service = new TokenBlacklistService(cache, NullLogger<TokenBlacklistService>.Instance);

        await service.BlacklistTokenAsync("", TimeSpan.FromMinutes(5));
        await service.BlacklistTokenAsync("   ", TimeSpan.FromMinutes(5));
        await service.BlacklistTokenAsync("expired-jti", TimeSpan.Zero);
        await service.BlacklistTokenAsync("negative-jti", TimeSpan.FromSeconds(-1));
        await service.BlacklistTokenAsync("active-jti", TimeSpan.FromMinutes(5));

        (await service.IsBlacklistedAsync("")).ShouldBeFalse();
        (await service.IsBlacklistedAsync("expired-jti")).ShouldBeFalse();
        (await service.IsBlacklistedAsync("negative-jti")).ShouldBeFalse();
        (await service.IsBlacklistedAsync("unknown-jti")).ShouldBeFalse();
        (await service.IsBlacklistedAsync("active-jti")).ShouldBeTrue();
    }

    [Fact]
    public async Task TokenBlacklistExtensions_DeduplicatesUsesFallbackAndSkipsExpired()
    {
        var mockService = Substitute.For<ITokenBlacklistService>();
        var now = new DateTime(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);
        var fallback = TimeSpan.FromMinutes(10);

        var tokens = new (string JwtId, DateTime CreatedAtUtc, DateTime? AccessTokenExpiresAtUtc)[] {
            ("jti-1", now.AddMinutes(-2), now.AddMinutes(8)),
            ("jti-1", now.AddMinutes(-1), now.AddMinutes(9)), // duplicate -> skipped
            ("jti-fallback", now.AddMinutes(-3), null),       // remaining = 7 min
            ("jti-expired", now.AddMinutes(-15), null),       // remaining = -5 min -> skipped
            ("jti-explicit-expired", now.AddMinutes(-5), now) // remaining = 0 -> skipped
        };

        await mockService.BlacklistAccessTokensAsync(tokens, now, fallback, CancellationToken.None);

        await mockService.Received(1).BlacklistTokenAsync("jti-1", TimeSpan.FromMinutes(8), CancellationToken.None);
        await mockService.Received(1).BlacklistTokenAsync("jti-fallback", TimeSpan.FromMinutes(7), CancellationToken.None);
        await mockService.DidNotReceive().BlacklistTokenAsync("jti-expired", Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>());
        await mockService.DidNotReceive().BlacklistTokenAsync("jti-explicit-expired", Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>());
    }

    #endregion
}
