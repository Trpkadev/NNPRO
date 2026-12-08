using System.Security.Claims;
using Backend.Configuration;
using Backend.Services.Collaborators.Interfaces;
using Microsoft.Extensions.Options;

namespace Backend.Services.Collaborators;

public sealed class AuthHttpContext(IHttpContextAccessor httpContextAccessor, IOptions<JwtOptions> jwtOptions, IOptions<CorsSettings> corsSettings) : IAuthHttpContext {
    private const string RefreshCookieName = "refreshToken";
    private const string RefreshCookiePath = "/api/auth";

    private HttpContext HttpContext => httpContextAccessor.HttpContext ?? throw new InvalidOperationException(Resources.ErrorHttpContextUnavailable);

    private SameSiteMode RefreshCookieSameSiteMode {
        get {
            string requestOrigin = $"{HttpContext.Request.Scheme}://{HttpContext.Request.Host}";
            bool hasCrossOrigin = corsSettings.Value.AllowedOrigins.Any(origin => !string.IsNullOrWhiteSpace(origin) && !string.Equals(origin.Trim().TrimEnd('/'), requestOrigin, StringComparison.OrdinalIgnoreCase));
            return hasCrossOrigin ? SameSiteMode.None : SameSiteMode.Strict;
        }
    }

    public string? ClientIp => HttpContext.Connection.RemoteIpAddress?.ToString();

    public string? UserAgent {
        get {
            string userAgent = HttpContext.Request.Headers.UserAgent.ToString();
            return string.IsNullOrEmpty(userAgent) ? null : userAgent[..Math.Min(userAgent.Length, 512)];
        }
    }

    public CurrentAuthSession CurrentSession {
        get {
            uint? userId = null;
            string? subject = HttpContext.User.FindFirstValue("sub");
            if (uint.TryParse(subject, out uint parsedUserId))
                userId = parsedUserId;

            return new CurrentAuthSession(userId, HttpContext.User.FindFirstValue("jti"));
        }
    }

    public bool HasRefreshTokenCookie => HttpContext.Request.Cookies.ContainsKey(RefreshCookieName);

    public string? RefreshToken {
        get {
            if (!HttpContext.Request.Cookies.TryGetValue(RefreshCookieName, out string? refreshToken))
                return null;

            return !string.IsNullOrWhiteSpace(refreshToken) && refreshToken.Length <= 128 ? refreshToken : null;
        }
    }

    public bool IsAllowedOrigin(bool requireOrigin = false)
    {
        string origin = HttpContext.Request.Headers.Origin.ToString();
        if (string.IsNullOrWhiteSpace(origin))
        {
            string secFetchSite = HttpContext.Request.Headers["Sec-Fetch-Site"].ToString();
            if (string.Equals(secFetchSite, "cross-site", StringComparison.OrdinalIgnoreCase))
                return false;

            return !requireOrigin;
        }

        string requestOrigin = $"{HttpContext.Request.Scheme}://{HttpContext.Request.Host}";
        return string.Equals(origin, requestOrigin, StringComparison.OrdinalIgnoreCase)
               || corsSettings.Value.AllowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase);
    }

    public void SetRefreshTokenCookie(string refreshToken)
    {
        HttpContext.Response.Cookies.Append(RefreshCookieName, refreshToken, new CookieOptions {
            HttpOnly = true,
            Secure = true,
            SameSite = RefreshCookieSameSiteMode,
            Path = RefreshCookiePath,
            MaxAge = TimeSpan.FromDays(jwtOptions.Value.RefreshTokenExpirationDays)
        });
    }

    public void DeleteRefreshTokenCookie()
    {
        HttpContext.Response.Cookies.Delete(RefreshCookieName, new CookieOptions {
            HttpOnly = true,
            Secure = true,
            SameSite = RefreshCookieSameSiteMode,
            Path = RefreshCookiePath
        });
    }
}