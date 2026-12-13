using Backend.IntegrationTests.Infrastructure;
using Backend.Models.DTOs.Request;

namespace Backend.IntegrationTests;

[Collection(IntegrationTestCollection.Name)]
public class AuthIntegrationTests(IntegrationTestFixture fixture) {
    [Fact]
    public async Task Register_then_login_returns_jwt_for_student()
    {
        await fixture.ResetStateAsync();
        await using var db = fixture.CreateDbContext();
        var services = new AppServices(fixture, db, currentUserId: 0);

        var registered = await services.Auth.RegisterAsync(
            new RegisterRequestDto("alice", "alice@test.local", "Password123!"),
            "127.0.0.1",
            "tests",
            CancellationToken.None);

        Assert.NotNull(registered);
        Assert.False(string.IsNullOrWhiteSpace(registered!.AccessToken));
        Assert.Equal("Student", registered.User.Role);

        var login = await services.Auth.LoginAsync(
            new LoginRequestDto("alice", null, "Password123!"),
            "127.0.0.1",
            "tests",
            null,
            null,
            CancellationToken.None);

        Assert.NotNull(login);
        Assert.False(string.IsNullOrWhiteSpace(login!.AccessToken));
        Assert.Equal(registered.User.Id, login.User.Id);
    }

    [Fact]
    public async Task Login_with_wrong_password_fails()
    {
        await fixture.ResetStateAsync();
        await using var db = fixture.CreateDbContext();
        var services = new AppServices(fixture, db, currentUserId: 0);

        Assert.NotNull(await services.Auth.RegisterAsync(
            new RegisterRequestDto("bob", "bob@test.local", "Password123!"),
            "127.0.0.1", "tests", CancellationToken.None));

        var login = await services.Auth.LoginAsync(
            new LoginRequestDto("bob", null, "WrongPassword!"),
            "127.0.0.1",
            "tests",
            null,
            null,
            CancellationToken.None);

        Assert.Null(login);
    }
}
