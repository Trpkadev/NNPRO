using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Backend.Data;
using Backend.IntegrationTests.Infrastructure;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;
using Backend.Services.Collaborators.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace Backend.IntegrationTests.Api;

public static class ApiTestHelpers {
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) {
        Converters = { new JsonStringEnumConverter() }
    };

    public static async Task<(User User, string AccessToken)> CreateUserAndTokenAsync(
        BackendWebApplicationFactory factory,
        UserRole role,
        string? username = null,
        string? password = null)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        var jwtGen = scope.ServiceProvider.GetRequiredService<IJwtTokenGenerator>();

        string hash = password is not null ? await hasher.HashAsync(password) : TestDataFactory.PlaceholderPasswordHash;
        var user = await TestDataFactory.AddUserAsync(db, username: username, role: role, passwordHash: hash);
        var (token, _, _) = jwtGen.GenerateAccessToken(user);
        return (user, token);
    }

    public static HttpClient CreateAuthenticatedClient(BackendWebApplicationFactory factory, string accessToken)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    public static async Task<Wrapper<T>> ReadWrapperAsync<T>(HttpResponseMessage response)
    {
        var wrapper = await response.Content.ReadFromJsonAsync<Wrapper<T>>(JsonOptions);
        wrapper.ShouldNotBeNull();
        return wrapper!;
    }

    public static string? ExtractCookieValue(HttpResponseMessage response, string cookieName)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var cookies))
            return null;

        string prefix = $"{cookieName}=";
        foreach (string header in cookies)
        {
            if (!header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                continue;
            int end = header.IndexOf(';', prefix.Length);
            return end < 0 ? header[prefix.Length..] : header[prefix.Length..end];
        }

        return null;
    }
}
