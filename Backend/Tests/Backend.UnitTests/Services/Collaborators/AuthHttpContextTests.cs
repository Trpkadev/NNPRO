using System.Net;
using System.Security.Claims;
using Backend.Configuration;
using Backend.Services.Collaborators;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Backend.UnitTests.Services.Collaborators;

public sealed class AuthHttpContextTests {
    private static AuthHttpContext CreateSut(HttpContext? httpContext, string[]? allowedOrigins = null, int refreshDays = 3)
    {
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(httpContext);

        var jwt = Options.Create(new JwtOptions {
            SecretKey = new string('k', 32),
            Issuer = "i",
            Audience = "a",
            AccessTokenExpirationMinutes = 10,
            RefreshTokenExpirationDays = refreshDays
        });
        var cors = Options.Create(new CorsSettings { AllowedOrigins = allowedOrigins ?? [] });

        return new AuthHttpContext(accessor, jwt, cors);
    }

    [Fact]
    public void AccessingMembers_WhenHttpContextIsNull_ThrowsInvalidOperationException()
    {
        var sut = CreateSut(null);
        Should.Throw<InvalidOperationException>(() => _ = sut.ClientIp);
        Should.Throw<InvalidOperationException>(() => sut.SetRefreshTokenCookie("token"));
    }

    [Fact]
    public void Properties_ExtractClientIpTruncatedUserAgentSessionAndRefreshCookie()
    {
        var ctx = new DefaultHttpContext();
        ctx.Connection.RemoteIpAddress = IPAddress.Parse("192.0.2.10");
        ctx.Request.Headers.UserAgent = new string('X', 600);
        ctx.User = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim("sub", "77"),
            new Claim("jti", "abc123")
        ]));
        ctx.Request.Headers.Cookie = "refreshToken=valid-token-value";

        var sut = CreateSut(ctx);

        sut.ClientIp.ShouldBe("192.0.2.10");
        sut.UserAgent.ShouldNotBeNull();
        sut.UserAgent!.Length.ShouldBe(512);
        sut.CurrentSession.UserId.ShouldBe(77u);
        sut.CurrentSession.JwtId.ShouldBe("abc123");
        sut.HasRefreshTokenCookie.ShouldBeTrue();
        sut.RefreshToken.ShouldBe("valid-token-value");
    }

    [Fact]
    public void RefreshToken_RejectsOversizedOrWhitespaceCookie()
    {
        var tooLongCtx = new DefaultHttpContext();
        tooLongCtx.Request.Headers.Cookie = $"refreshToken={new string('a', 129)}";
        CreateSut(tooLongCtx).RefreshToken.ShouldBeNull();

        var blankCtx = new DefaultHttpContext();
        blankCtx.Request.Headers.Cookie = "refreshToken=%20%20";
        CreateSut(blankCtx).RefreshToken.ShouldBeNull();
    }

    [Fact]
    public void IsAllowedOrigin_EnforcesOriginAndSecFetchSiteRules()
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Scheme = "https";
        ctx.Request.Host = new HostString("api.example.com");

        var sut = CreateSut(ctx, ["https://app.example.com"]);

        // Missing Origin: allowed unless requireOrigin or cross-site
        sut.IsAllowedOrigin(requireOrigin: false).ShouldBeTrue();
        sut.IsAllowedOrigin(requireOrigin: true).ShouldBeFalse();

        ctx.Request.Headers["Sec-Fetch-Site"] = "cross-site";
        sut.IsAllowedOrigin(requireOrigin: false).ShouldBeFalse();

        // Same origin
        ctx.Request.Headers.Origin = "https://api.example.com";
        sut.IsAllowedOrigin(requireOrigin: true).ShouldBeTrue();

        // Allowed CORS origin (case-insensitive)
        ctx.Request.Headers.Origin = "HTTPS://APP.EXAMPLE.COM";
        sut.IsAllowedOrigin(requireOrigin: true).ShouldBeTrue();

        // Disallowed origin
        ctx.Request.Headers.Origin = "https://evil.example.com";
        sut.IsAllowedOrigin(requireOrigin: false).ShouldBeFalse();
    }

    [Fact]
    public void SetAndDeleteRefreshTokenCookie_SetsSameSiteBasedOnCrossOriginCorsConfig()
    {
        // Same-origin only -> SameSite=Strict
        var sameOriginCtx = new DefaultHttpContext();
        sameOriginCtx.Request.Scheme = "https";
        sameOriginCtx.Request.Host = new HostString("app.example.com");
        var sameOriginSut = CreateSut(sameOriginCtx, ["https://app.example.com/"], refreshDays: 2);

        sameOriginSut.SetRefreshTokenCookie("tok1");
        string setCookieStrict = sameOriginCtx.Response.Headers.SetCookie.ToString();
        setCookieStrict.ShouldContain("refreshToken=tok1");
        setCookieStrict.ShouldContain("httponly");
        setCookieStrict.ShouldContain("secure");
        setCookieStrict.ShouldContain("samesite=strict");
        setCookieStrict.ShouldContain("path=/api/auth");

        // Cross-origin present -> SameSite=None
        var crossOriginCtx = new DefaultHttpContext();
        crossOriginCtx.Request.Scheme = "https";
        crossOriginCtx.Request.Host = new HostString("api.example.com");
        var crossOriginSut = CreateSut(crossOriginCtx, ["https://frontend.example.com"]);

        crossOriginSut.SetRefreshTokenCookie("tok2");
        string setCookieNone = crossOriginCtx.Response.Headers.SetCookie.ToString();
        setCookieNone.ShouldContain("samesite=none");

        crossOriginSut.DeleteRefreshTokenCookie();
        string deletedHeader = crossOriginCtx.Response.Headers.SetCookie.ToString();
        deletedHeader.ShouldContain("expires=Thu, 01 Jan 1970");
    }
}
