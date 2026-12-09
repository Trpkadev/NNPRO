using System.IdentityModel.Tokens.Jwt;
using Backend.IntegrationTests.Infrastructure;
using Backend.Models.DTOs.Request;
using Backend.Models.Entities;
using Backend.Services.UseCases.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Backend.IntegrationTests.UseCases;

[Collection(IntegrationTestCollection.Name)]
public sealed class AuthAndRefreshTokenServiceTests(IntegrationTestFixture fixture) {
    [Fact]
    public async Task RegisterAndLogin_SupportsUsernameEmailBothLegacyBCryptRehashAndSessionReplacement()
    {
        await fixture.ResetStateAsync();
        var now = new DateTimeOffset(2026, 10, 1, 10, 0, 0, TimeSpan.Zero);
        var fakeTime = new FakeTimeProvider(now);

        await using var db = fixture.CreateDbContext(fakeTime);
        var bundle = new UseCaseBundle(fixture, db, timeProvider: fakeTime);

        // Register new user -> defaults to Student and issues token pair
        var reg = await bundle.AuthService.RegisterAsync(
            new RegisterRequestDto("alice_01", "alice@test.local", "Password123!", "Web"),
            "127.0.0.1", "TestAgent", CancellationToken.None);

        reg.ShouldNotBeNull();
        reg!.User.Role.ShouldBe(nameof(UserRole.Student));
        reg.RefreshToken.ShouldNotBeNullOrWhiteSpace();
        string firstJti = new JwtSecurityTokenHandler().ReadJwtToken(reg.AccessToken).Id;

        // Duplicate username or email -> null
        (await bundle.AuthService.RegisterAsync(new RegisterRequestDto("alice_01", "other@test.local", "Password123!"), null, null, CancellationToken.None)).ShouldBeNull();
        (await bundle.AuthService.RegisterAsync(new RegisterRequestDto("bob_01", "alice@test.local", "Password123!"), null, null, CancellationToken.None)).ShouldBeNull();

        // Login with wrong password, unknown user, or mismatched username+email -> null
        (await bundle.AuthService.LoginAsync(new LoginRequestDto("alice_01", null, "WrongPass!"), null, null, null, null, CancellationToken.None)).ShouldBeNull();
        (await bundle.AuthService.LoginAsync(new LoginRequestDto("nobody", null, "Password123!"), null, null, null, null, CancellationToken.None)).ShouldBeNull();
        (await bundle.AuthService.LoginAsync(new LoginRequestDto("alice_01", "wrong@test.local", "Password123!"), null, null, null, null, CancellationToken.None)).ShouldBeNull();

        // Login with email while holding previous session -> revokes previous session and blacklists previous JWT
        var login = await bundle.AuthService.LoginAsync(
            new LoginRequestDto(null, "alice@test.local", "Password123!", "Mobile"),
            "127.0.0.2", "MobileAgent", reg.User.Id, firstJti, CancellationToken.None);

        login.ShouldNotBeNull();
        (await bundle.TokenBlacklist.IsBlacklistedAsync(firstJti)).ShouldBeTrue();

        // Legacy BCrypt user logs in -> succeeds and transparently upgrades password hash to Argon2id
        string bcryptHash = BCrypt.Net.BCrypt.HashPassword("LegacyPass123!", workFactor: 4);
        var legacyUser = await TestDataFactory.AddUserAsync(db, "legacy_user", "legacy@test.local", UserRole.Instructor, bcryptHash);

        var legacyLogin = await bundle.AuthService.LoginAsync(
            new LoginRequestDto("legacy_user", "legacy@test.local", "LegacyPass123!"),
            "127.0.0.3", "UA", null, null, CancellationToken.None);

        legacyLogin.ShouldNotBeNull();
        string upgradedHash = await db.Users.AsNoTracking().Where(u => u.Id == legacyUser.Id).Select(u => u.PasswordHash).SingleAsync();
        upgradedHash.ShouldStartWith("$argon2id$v=19$");
    }

    [Fact]
    public async Task RefreshTokenService_RotatesHandlesGraceWindowDetectsReuseAndRevokesSessions()
    {
        await fixture.ResetStateAsync();
        var now = new DateTimeOffset(2026, 10, 1, 12, 0, 0, TimeSpan.Zero);
        var fakeTime = new FakeTimeProvider(now);

        await using var db = fixture.CreateDbContext(fakeTime);
        var bundle = new UseCaseBundle(fixture, db, timeProvider: fakeTime);

        var reg = (await bundle.AuthService.RegisterAsync(
            new RegisterRequestDto("rotator", "rotator@test.local", "Password123!"),
            "10.0.0.1", "UA", CancellationToken.None))!;
        string token1 = reg.RefreshToken;

        // Invalid token -> InvalidOrExpired
        var unknown = await bundle.RefreshTokenService.RefreshAsync(new RefreshTokenRequestDto("nonexistent"), "10.0.0.1", CancellationToken.None);
        unknown.Status.ShouldBe(IRefreshTokenService.RefreshTokenStatus.InvalidOrExpired);

        // Normal rotation -> Success in same token family
        fakeTime.Advance(TimeSpan.FromSeconds(10));
        var rot1 = await bundle.RefreshTokenService.RefreshAsync(new RefreshTokenRequestDto(token1), "10.0.0.1", CancellationToken.None);
        rot1.Status.ShouldBe(IRefreshTokenService.RefreshTokenStatus.Success);
        string token2 = rot1.Response!.RefreshToken;
        string jti2 = new JwtSecurityTokenHandler().ReadJwtToken(rot1.Response.AccessToken).Id;
        token2.ShouldNotBe(token1);

        // Reusing token1 within 5-second concurrent rotation grace window -> ConcurrentRotation (family NOT revoked)
        fakeTime.Advance(TimeSpan.FromSeconds(2));
        var grace = await bundle.RefreshTokenService.RefreshAsync(new RefreshTokenRequestDto(token1), "10.0.0.1", CancellationToken.None);
        grace.Status.ShouldBe(IRefreshTokenService.RefreshTokenStatus.ConcurrentRotation);
        (await bundle.TokenBlacklist.IsBlacklistedAsync(jti2)).ShouldBeFalse();

        // Reusing token1 AFTER 5-second grace window -> reuse detected! Entire family revoked + active access token blacklisted
        fakeTime.Advance(TimeSpan.FromSeconds(10));
        var reuse = await bundle.RefreshTokenService.RefreshAsync(new RefreshTokenRequestDto(token1), "10.0.0.99", CancellationToken.None);
        reuse.Status.ShouldBe(IRefreshTokenService.RefreshTokenStatus.InvalidOrExpired);
        (await bundle.TokenBlacklist.IsBlacklistedAsync(jti2)).ShouldBeTrue();

        // token2 from the compromised family is now also rejected
        var afterCompromise = await bundle.RefreshTokenService.RefreshAsync(new RefreshTokenRequestDto(token2), "10.0.0.1", CancellationToken.None);
        afterCompromise.Status.ShouldBe(IRefreshTokenService.RefreshTokenStatus.InvalidOrExpired);

        // RevokeByRefreshTokenAsync and RevokeCurrentSessionAsync fallback blacklisting
        var login2 = (await bundle.AuthService.LoginAsync(new LoginRequestDto("rotator", null, "Password123!"), "10.0.0.1", "UA", null, null, CancellationToken.None))!;
        (await bundle.RefreshTokenService.RevokeByRefreshTokenAsync(login2.RefreshToken, "10.0.0.1", CancellationToken.None)).ShouldBeTrue();
        (await bundle.RefreshTokenService.RevokeByRefreshTokenAsync("unknown-token", "10.0.0.1", CancellationToken.None)).ShouldBeFalse();

        // Fallback when jwtId has no refresh token row -> still blacklists jwtId
        (await bundle.RefreshTokenService.RevokeCurrentSessionAsync(reg.User.Id, "orphan-jti", "10.0.0.1", CancellationToken.None)).ShouldBeTrue();
        (await bundle.TokenBlacklist.IsBlacklistedAsync("orphan-jti")).ShouldBeTrue();
    }
}
