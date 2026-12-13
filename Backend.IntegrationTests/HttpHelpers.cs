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

namespace Backend.IntegrationTests;

internal static class HttpHelpers {
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) {
        Converters = { new JsonStringEnumConverter() }
    };

    public async static Task<(User User, string AccessToken)> CreateUserAndTokenAsync(BackendWebApplicationFactory factory, UserRole role, string? username = null)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var jwt = scope.ServiceProvider.GetRequiredService<IJwtTokenGenerator>();

        var user = await TestDataFactory.AddUserAsync(db, username, role: role);
        (string token, _, _) = jwt.GenerateAccessToken(user);
        return (user, token);
    }

    public static HttpClient AuthedClient(BackendWebApplicationFactory factory, string accessToken)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    public async static Task<Wrapper<T>> ReadWrapperAsync<T>(HttpResponseMessage response)
    {
        var wrapper = await response.Content.ReadFromJsonAsync<Wrapper<T>>(JsonOptions);
        Assert.NotNull(wrapper);
        return wrapper;
    }

    public static string? CookieValue(HttpResponseMessage response, string name)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var cookies))
            return null;

        string prefix = $"{name}=";
        return (from header in cookies where header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) let end = header.IndexOf(';', prefix.Length) select end < 0 ? header[prefix.Length..] : header[prefix.Length..end]).FirstOrDefault();
    }
}