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
    bool isDevDocs = app.Environment.IsDevelopment()
                     && (context.Request.Path.StartsWithSegments("/scalar")
                         || context.Request.Path.StartsWithSegments("/openapi"));

    if (!isDevDocs)
    {
        var headers = context.Response.Headers;
        headers.XContentTypeOptions = "nosniff";
        headers.XFrameOptions = "DENY";
        headers["Referrer-Policy"] = "no-referrer";

        headers.ContentSecurityPolicy = context.Request.Path.StartsWithSegments("/api/files")
            ? "default-src 'none'; sandbox"
            : "default-src 'none'; frame-ancestors 'none'";
    }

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
    await app.Services.InitializeDevelopmentDatabaseAsync(app.Lifetime.ApplicationStopping);
    app.MapOpenApi();
    app.MapScalarApiReference();
    app.MapGet("/", () => Results.Redirect("/scalar")).ExcludeFromDescription();
}

app.MapControllers();
app.MapHealthChecks("/health").DisableRateLimiting();

await app.RunAsync();