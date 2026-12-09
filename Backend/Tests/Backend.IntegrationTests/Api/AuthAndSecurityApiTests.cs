using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Backend.IntegrationTests.Infrastructure;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Backend.IntegrationTests.Api;

[Collection(IntegrationTestCollection.Name)]
public sealed class AuthAndSecurityApiTests(IntegrationTestFixture fixture) {
    [Fact]
    public async Task AuthFlow_RegisterLoginRefreshLogout_EnforcesCookiesOriginCsrfAndRedisJwtBlacklist()
    {
        await fixture.ResetStateAsync();
        await using var factory = fixture.CreateWebApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        // 1. Disallowed origin rejected on register & login -> 403
        using var badOriginReq = new HttpRequestMessage(HttpMethod.Post, "/api/auth/register") {
            Content = JsonContent.Create(new RegisterRequestDto("apiuser", "api@test.local", "Password123!"))
        };
        badOriginReq.Headers.Add("Origin", "https://evil.attacker.local");
        (await client.SendAsync(badOriginReq)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // 2. Valid register -> 200 Wrapper<AuthResponseDto>, RefreshToken omitted from JSON, HttpOnly cookie set
        using var regReq = new HttpRequestMessage(HttpMethod.Post, "/api/auth/register") {
            Content = JsonContent.Create(new RegisterRequestDto("apiuser", "api@test.local", "Password123!", "Browser"))
        };
        regReq.Headers.Add("Origin", BackendWebApplicationFactory.AllowedOrigin);
        var regResp = await client.SendAsync(regReq);

        regResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        string rawRegJson = await regResp.Content.ReadAsStringAsync();
        rawRegJson.ShouldNotContain("refreshToken", Case.Insensitive);

        var regWrapper = System.Text.Json.JsonSerializer.Deserialize<Wrapper<AuthResponseDto>>(rawRegJson, ApiTestHelpers.JsonOptions)!;
        regWrapper.Data.AccessToken.ShouldNotBeNullOrWhiteSpace();
        regWrapper.Metadata.ShouldNotBeNull();
        regWrapper.Metadata!.ServerInfo.ShouldNotBeNull();

        string? refreshCookie = ApiTestHelpers.ExtractCookieValue(regResp, "refreshToken");
        refreshCookie.ShouldNotBeNullOrWhiteSpace();
        regResp.Headers.GetValues("Set-Cookie").Single().ShouldContain("httponly");

        // Duplicate registration -> 409 Conflict
        var dupResp = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequestDto("apiuser", "api@test.local", "Password123!"));
        dupResp.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // 3. Authenticated request with issued JWT succeeds
        using var authedReq = new HttpRequestMessage(HttpMethod.Get, "/api/users/me/courses?page=1&pageSize=10");
        authedReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", regWrapper.Data.AccessToken);
        (await client.SendAsync(authedReq)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // 4. Refresh WITHOUT Origin header -> 403 Forbidden (requireOrigin: true)
        using var refreshNoOrigin = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        refreshNoOrigin.Headers.Add("Cookie", $"refreshToken={refreshCookie}");
        (await client.SendAsync(refreshNoOrigin)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // 5. Refresh WITH allowed Origin & cookie -> 200 & rotates cookie
        using var refreshOk = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        refreshOk.Headers.Add("Origin", BackendWebApplicationFactory.AllowedOrigin);
        refreshOk.Headers.Add("Cookie", $"refreshToken={refreshCookie}");
        var refreshResp = await client.SendAsync(refreshOk);
        refreshResp.StatusCode.ShouldBe(HttpStatusCode.OK);

        var refreshed = await ApiTestHelpers.ReadWrapperAsync<AuthResponseDto>(refreshResp);
        string? rotatedCookie = ApiTestHelpers.ExtractCookieValue(refreshResp, "refreshToken");
        rotatedCookie.ShouldNotBeNullOrWhiteSpace();
        rotatedCookie.ShouldNotBe(refreshCookie);

        // 6. Logout revokes session, deletes cookie, AND blacklists JWT in Redis -> immediate 401 on next request!
        using var logoutReq = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        logoutReq.Headers.Add("Origin", BackendWebApplicationFactory.AllowedOrigin);
        logoutReq.Headers.Add("Cookie", $"refreshToken={rotatedCookie}");
        logoutReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", refreshed.Data.AccessToken);
        var logoutResp = await client.SendAsync(logoutReq);
        logoutResp.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var afterLogoutReq = new HttpRequestMessage(HttpMethod.Get, "/api/users/me/courses?page=1&pageSize=10");
        afterLogoutReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", refreshed.Data.AccessToken);
        (await client.SendAsync(afterLogoutReq)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        // 7. Login with bad credentials -> 401; valid credentials -> 200
        (await client.PostAsJsonAsync("/api/auth/login", new LoginRequestDto("apiuser", null, "WrongPass123!"))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var loginResp = await client.PostAsJsonAsync("/api/auth/login", new LoginRequestDto("apiuser", null, "Password123!"));
        loginResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        var loginWrapper = await ApiTestHelpers.ReadWrapperAsync<AuthResponseDto>(loginResp);

        // 8. Refresh without cookie -> 401; refresh with invalid cookie -> 401 & clears cookie
        using var refreshNoCookie = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        refreshNoCookie.Headers.Add("Origin", BackendWebApplicationFactory.AllowedOrigin);
        (await client.SendAsync(refreshNoCookie)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var refreshBadCookie = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        refreshBadCookie.Headers.Add("Origin", BackendWebApplicationFactory.AllowedOrigin);
        refreshBadCookie.Headers.Add("Cookie", "refreshToken=invalid-token-value");
        var badCookieResp = await client.SendAsync(refreshBadCookie);
        badCookieResp.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        badCookieResp.Headers.GetValues("Set-Cookie").Single().ShouldContain("expires=Thu, 01 Jan 1970");

        // 9. Logout with bad origin when cookie present -> 403; logout with Bearer token only (no cookie) -> 204 & blacklists JWT
        using var logoutBadOrigin = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        logoutBadOrigin.Headers.Add("Origin", "https://evil.attacker.local");
        logoutBadOrigin.Headers.Add("Cookie", "refreshToken=anything");
        (await client.SendAsync(logoutBadOrigin)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var logoutBearerOnly = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        logoutBearerOnly.Headers.Authorization = new AuthenticationHeaderValue("Bearer", loginWrapper.Data.AccessToken);
        (await client.SendAsync(logoutBearerOnly)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var afterBearerLogout = new HttpRequestMessage(HttpMethod.Get, "/api/users/me/courses?page=1&pageSize=10");
        afterBearerLogout.Headers.Authorization = new AuthenticationHeaderValue("Bearer", loginWrapper.Data.AccessToken);
        (await client.SendAsync(afterBearerLogout)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Authorization_Enforces401AnonymousAnd403WrongRoleAcrossEndpoints()
    {
        await fixture.ResetStateAsync();
        await using var factory = fixture.CreateWebApplicationFactory();
        using var anonClient = factory.CreateClient();

        (await anonClient.GetAsync("/api/courses?page=1&pageSize=10")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await anonClient.GetAsync("/api/admin/users/1")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var (_, studentToken) = await ApiTestHelpers.CreateUserAndTokenAsync(factory, UserRole.Student);
        using var studentClient = ApiTestHelpers.CreateAuthenticatedClient(factory, studentToken);

        // Admin-only & Instructor-only endpoints reject Student with 403
        (await studentClient.GetAsync("/api/courses?page=1&pageSize=10")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await studentClient.PostAsJsonAsync("/api/courses", new CourseCreateRequestDto("X", "Y", null))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await studentClient.GetAsync("/api/admin/users/1")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await studentClient.GetAsync("/api/users?page=1&pageSize=10")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var (_, instToken) = await ApiTestHelpers.CreateUserAndTokenAsync(factory, UserRole.Instructor);
        using var instClient = ApiTestHelpers.CreateAuthenticatedClient(factory, instToken);

        // Student-only endpoint rejects Instructor with 403
        (await instClient.PostAsJsonAsync("/api/enrollments", new EnrollmentRequestDto(1, null))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await instClient.PutAsJsonAsync("/api/lessons/1/progress", new UpdateProgressDto(true))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
