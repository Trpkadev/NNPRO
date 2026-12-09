using System.Net;
using System.Text.Json;
using Backend.Data;
using Backend.Extensions;
using Backend.IntegrationTests.Infrastructure;
using Backend.Middleware;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Backend.IntegrationTests.Api;

[Collection(IntegrationTestCollection.Name)]
public sealed class OpenApiAndDbInitializerTests(IntegrationTestFixture fixture) {
    [Fact]
    public async Task OpenApiExtensions_GeneratesDocumentWithSecuritySchemesAuthHeadersAndPagingErrors()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.Configure<RouteOptions>(options => options.ConstraintMap.Add("uint", typeof(UintRouteConstraint)));
        builder.Services.AddApiControllersAndErrorHandling()
            .AddOpenApiDocumentation()
            .AddControllers()
            .AddApplicationPart(typeof(Backend.Controllers.AuthController).Assembly);

        await using var app = builder.Build();
        app.MapOpenApi();
        app.MapControllers();
        await app.StartAsync();

        using var client = app.GetTestClient();
        var response = await client.GetAsync("/openapi/v1.json");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        string json = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        // Security schemes registered
        var schemes = root.GetProperty("components").GetProperty("securitySchemes");
        schemes.TryGetProperty("Bearer", out _).ShouldBeTrue();
        schemes.TryGetProperty("RefreshCookie", out _).ShouldBeTrue();

        // Auth paths transformed (Set-Cookie headers & Origin parameter on refresh)
        var paths = root.GetProperty("paths");
        var refreshOp = paths.GetProperty("/api/auth/refresh").GetProperty("post");
        refreshOp.GetProperty("responses").GetProperty("200").GetProperty("headers").TryGetProperty("Set-Cookie", out _).ShouldBeTrue();
        refreshOp.GetProperty("parameters").EnumerateArray().Any(p => p.GetProperty("name").GetString() == "Origin").ShouldBeTrue();

        var logoutOp = paths.GetProperty("/api/auth/logout").GetProperty("post");
        logoutOp.GetProperty("responses").GetProperty("204").GetProperty("headers").TryGetProperty("Set-Cookie", out _).ShouldBeTrue();

        // [RequiresPaging] endpoint documents 400 response & string filters parameter
        var coursesGet = paths.GetProperty("/api/courses").GetProperty("get");
        coursesGet.GetProperty("responses").TryGetProperty("400", out _).ShouldBeTrue();
        coursesGet.GetProperty("parameters").EnumerateArray().Any(p =>
            string.Equals(p.GetProperty("name").GetString(), "Filters", StringComparison.OrdinalIgnoreCase)).ShouldBeTrue();

        await app.StopAsync();
    }

    [Fact]
    public async Task DbInitializer_SeedsDevelopmentDataOnceAndIsIdempotent()
    {
        await fixture.ResetStateAsync();
        var factory = fixture.CreateDbContextFactory();

        await DbInitializer.SeedDevelopmentDataIfEmptyAsync(factory);

        int userCountFirst, courseCountFirst;
        await using (var db = await factory.CreateDbContextAsync())
        {
            userCountFirst = await db.Users.CountAsync();
            courseCountFirst = await db.Courses.CountAsync();
        }

        userCountFirst.ShouldBe(7);
        courseCountFirst.ShouldBeGreaterThanOrEqualTo(30);

        // Second invocation must be a fast idempotent no-op
        await DbInitializer.SeedDevelopmentDataIfEmptyAsync(factory);

        await using var dbAfter = await factory.CreateDbContextAsync();
        (await dbAfter.Users.CountAsync()).ShouldBe(userCountFirst);
        (await dbAfter.Courses.CountAsync()).ShouldBe(courseCountFirst);
    }
}
