using Backend.Middleware;
using DotNetEnv;
using Scalar.AspNetCore;

if (string.Equals(Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"), "Development", StringComparison.OrdinalIgnoreCase))
    Env.NoClobber().TraversePath().Load();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddAppConfiguration(builder.Configuration)
    .AddApiControllersAndErrorHandling()
    .AddAppCorsAndRateLimiting()
    .AddJwtAuthentication()
    .AddOpenApiDocumentation()
    .AddApplicationServices()
    .AddApiLocalization()
    .AddPersistence(builder.Configuration);

builder.Logging.ClearProviders()
    .AddELearningLogger(builder.Configuration);

var app = builder.Build();
app.InitializeDataProtectionKeyRing();

// Forwarded headers must be applied to resolve the client IP.
app.UseForwardedHeaders();

app.UseRequestLocalization();
app.UseExceptionHandler();

// Apply CORS before rate limiting and authentication so rejected requests retain CORS headers.
app.UseCors("Frontend");
app.UseResponseCompression();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    await app.Services.InitializeDevelopmentDatabaseAsync(app.Lifetime.ApplicationStopping);
    app.MapOpenApi();
    app.MapScalarApiReference();
    app.MapGet("/", () => Results.Redirect("/scalar")).ExcludeFromDescription();
}

app.MapControllers();
app.MapHealthChecks("/health").DisableRateLimiting();

await app.RunAsync();