using System.Net;
using System.Security.Claims;
using Backend.Configuration;
using Backend.Services.Collaborators;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Backend.Tests;

public class AuthHttpContextTests {

    private static AuthHttpContext Create(HttpContext? ctx, string[]? origins = null, int refreshDays = 3) => new(
        new Accessor(ctx),
        new FixedClock(new DateTimeOffset(2026, 5, 1, 12, 0, 0, TimeSpan.Zero)),
        Options.Create(new JwtOptions {
            SecretKey = new string('k',
                32),
            Issuer = "i",
            Audience = "a",
            AccessTokenExpirationMinutes = 10,
            RefreshTokenExpirationDays = refreshDays,
            MaxActiveSessionsPerUser = 10,
            ConcurrentRotationGraceSeconds = 5
        }),
        Options.Create(new CorsSettings { AllowedOrigins = origins ?? [] }));

    [Fact]
    public void Missing_HttpContext_throws()
    {
        var sut = Create(null);
        Assert.Throws<InvalidOperationException>(() => _ = sut.ClientIp);
        Assert.Throws<InvalidOperationException>(() => sut.SetRefreshTokenCookie("token"));
    }

    [Fact]
    public void Reads_ip_user_agent_session_and_refresh_cookie()
    {
        var ctx = new DefaultHttpContext {
            Connection = {
                RemoteIpAddress = IPAddress.Parse("192.0.2.10")
            }
        };
        ctx.Request.Headers.UserAgent = new string('X', 600);
        ctx.User = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim("sub", "77"),
            new Claim("jti", "abc123")
        ]));
        ctx.Request.Headers.Cookie = "refreshToken=valid-token-value";

        var sut = Create(ctx);

        Assert.Equal("192.0.2.10", sut.ClientIp);
        Assert.NotNull(sut.UserAgent);
        Assert.Equal(512, sut.UserAgent.Length);
        Assert.Equal(77u, sut.CurrentSession.UserId);
        Assert.Equal("abc123", sut.CurrentSession.JwtId);
        Assert.True(sut.HasRefreshTokenCookie);
        Assert.Equal("valid-token-value", sut.RefreshToken);
    }

    [Fact]
    public void Refresh_cookie_rejects_oversized_or_blank()
    {
        var tooLong = new DefaultHttpContext();
        tooLong.Request.Headers.Cookie = $"refreshToken={new string('a', 129)}";
        Assert.Null(Create(tooLong).RefreshToken);

        var blank = new DefaultHttpContext();
        blank.Request.Headers.Cookie = "refreshToken=%20%20";
        Assert.Null(Create(blank).RefreshToken);
    }

    [Fact]
    public void ValidateBrowserOrigin_checks_origin_and_fetch_site()
    {
        var ctx = new DefaultHttpContext {
            Request = {
                Scheme = "https",
                Host = new HostString("api.example.com"),
                ContentType = "application/json"
            }
        };
        var sut = Create(ctx, ["https://app.example.com"]);

        Assert.True(sut.ValidateBrowserOrigin(requireOrigin: false));
        Assert.False(sut.ValidateBrowserOrigin(requireOrigin: true));

        ctx.Request.ContentType = null;
        ctx.Request.Headers["Sec-Fetch-Site"] = "cross-site";
        Assert.False(sut.ValidateBrowserOrigin(requireOrigin: false));

        ctx.Request.Headers.Origin = "https://api.example.com";
        Assert.True(sut.ValidateBrowserOrigin(requireOrigin: true));

        ctx.Request.Headers.Origin = "HTTPS://APP.EXAMPLE.COM";
        Assert.True(sut.ValidateBrowserOrigin(requireOrigin: true));

        ctx.Request.Headers.Origin = "https://evil.example.com";
        Assert.False(sut.ValidateBrowserOrigin(requireOrigin: false));
    }

    [Fact]
    public void Refresh_cookie_samesite_follows_cors_config()
    {
        var sameOriginCtx = new DefaultHttpContext();
        sameOriginCtx.Request.Scheme = "https";
        sameOriginCtx.Request.Host = new HostString("app.example.com");
        Create(sameOriginCtx, ["https://app.example.com/"], 2).SetRefreshTokenCookie("tok1");

        string strict = sameOriginCtx.Response.Headers.SetCookie.ToString();
        Assert.Contains("refreshToken=tok1", strict);
        Assert.Contains("httponly", strict, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", strict, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", strict, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/api/auth", strict, StringComparison.OrdinalIgnoreCase);

        var crossCtx = new DefaultHttpContext {
            Request = {
                Scheme = "https",
                Host = new HostString("api.example.com")
            }
        };
        var cross = Create(crossCtx, ["https://frontend.example.com"]);
        cross.SetRefreshTokenCookie("tok2");
        Assert.Contains("samesite=none", crossCtx.Response.Headers.SetCookie.ToString(), StringComparison.OrdinalIgnoreCase);

        cross.DeleteRefreshTokenCookie();
        Assert.Contains("expires=Thu, 01 Jan 1970", crossCtx.Response.Headers.SetCookie.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class Accessor(HttpContext? ctx) : IHttpContextAccessor {
        public HttpContext? HttpContext { get; set; } = ctx;
    }
}