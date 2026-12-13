using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Backend.IntegrationTests.Infrastructure;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Backend.IntegrationTests;

[Collection(IntegrationTestCollection.Name)]
public class AuthHttpIntegrationTests(IntegrationTestFixture fixture) {
    [Fact]
    public async Task Register_refresh_and_logout_over_http()
    {
        await fixture.ResetStateAsync();
        await using var factory = fixture.CreateWebApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        using var register = new HttpRequestMessage(HttpMethod.Post, "/api/auth/register");
        register.Content = JsonContent.Create(new RegisterRequestDto("apiuser", "api@test.local", "Password123!"));
        register.Headers.Add("Origin", BackendWebApplicationFactory.AllowedOrigin);
        var registerResponse = await client.SendAsync(register, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, registerResponse.StatusCode);
        var registered = await HttpHelpers.ReadWrapperAsync<AuthResponseDto>(registerResponse);
        string? refreshCookie = HttpHelpers.CookieValue(registerResponse, "refreshToken");
        Assert.False(string.IsNullOrWhiteSpace(refreshCookie));

        using var me = new HttpRequestMessage(HttpMethod.Get, "/api/users/me/courses?page=1&pageSize=10");
        me.Headers.Authorization = new AuthenticationHeaderValue("Bearer", registered.Data.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(me, TestContext.Current.CancellationToken)).StatusCode);

        using var refresh = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        refresh.Headers.Add("Origin", BackendWebApplicationFactory.AllowedOrigin);
        refresh.Headers.Add("Cookie", $"refreshToken={refreshCookie}");
        var refreshResponse = await client.SendAsync(refresh, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, refreshResponse.StatusCode);
        var refreshed = await HttpHelpers.ReadWrapperAsync<AuthResponseDto>(refreshResponse);
        string? rotated = HttpHelpers.CookieValue(refreshResponse, "refreshToken");
        Assert.False(string.IsNullOrWhiteSpace(rotated));
        Assert.NotEqual(refreshCookie, rotated);

        using var logout = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        logout.Headers.Add("Origin", BackendWebApplicationFactory.AllowedOrigin);
        logout.Headers.Add("Cookie", $"refreshToken={rotated}");
        logout.Headers.Authorization = new AuthenticationHeaderValue("Bearer", refreshed.Data.AccessToken);
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(logout, TestContext.Current.CancellationToken)).StatusCode);

        using var afterLogout = new HttpRequestMessage(HttpMethod.Get, "/api/users/me/courses?page=1&pageSize=10");
        afterLogout.Headers.Authorization = new AuthenticationHeaderValue("Bearer", refreshed.Data.AccessToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(afterLogout, TestContext.Current.CancellationToken)).StatusCode);
    }
}