using Backend.Extensions;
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

if (!app.Environment.IsDevelopment())
    app.UseHsts();

// Security headers (defense-in-depth). Enforces nosniff and sandboxed CSP on file endpoints
// so uploaded files (e.g., polyglot text/PDF) cannot execute scripts in the SPA's same-origin context.
app.Use(async (context, next) => {
    SecurityHeaders.Apply(context, app.Environment.IsDevelopment());
    await next();
});

app.UseRequestLocalization();
app.UseExceptionHandler();

// Apply CORS before rate limiting and authentication so rejected requests retain CORS headers.
app.UseCors("Frontend");

// Exclude /api/auth/* from HTTPS response compression so responses returning JWT access tokens are never compressed.
// For good measure - short token lifetimes (10 min), strict rate limiting (10 req/min), and SameSite cookies already make BREACH impractical here.
app.UseWhen(
    context => !context.Request.Path.StartsWithSegments("/api/auth"),
    branch => branch.UseResponseCompression());

app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    await app.Services.InitializeDevelopmentDatabaseAsync(app.Environment, app.Lifetime.ApplicationStopping);
    app.MapOpenApi();
    app.MapScalarApiReference();
    app.MapGet("/", () => Results.Redirect("/scalar")).ExcludeFromDescription();
}

app.MapControllers();
app.MapHealthChecks("/health").DisableRateLimiting();

await app.RunAsync();

 #pragma warning disable ASP0027
public abstract partial class Program;
 #pragma warning restore ASP0027