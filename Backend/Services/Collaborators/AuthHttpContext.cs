using System.Collections.Frozen;
using System.Security.Claims;
using Backend.Configuration;
using Backend.Services.Collaborators.Interfaces;
using Microsoft.Extensions.Options;

namespace Backend.Services.Collaborators;

public sealed class AuthHttpContext(IHttpContextAccessor httpContextAccessor, TimeProvider timeProvider, IOptions<JwtOptions> jwtOptions, IOptions<CorsSettings> corsOptions) : IAuthHttpContext {
    private const string RefreshCookieName = "refreshToken";
    private const string RefreshCookiePath = "/api/auth";

    private readonly FrozenSet<string> _allowedOrigins = corsOptions.Value.AllowedOrigins
        .Where(origin => !string.IsNullOrWhiteSpace(origin))
        .Select(NormalizeOrigin)
        .ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private HttpContext HttpContext => httpContextAccessor.HttpContext ?? throw new InvalidOperationException(Resources.ErrorHttpContextUnavailable);

    private SameSiteMode RefreshCookieSameSiteMode {
        get {
            string requestOrigin = $"{HttpContext.Request.Scheme}://{HttpContext.Request.Host}";
            bool hasCrossOrigin = _allowedOrigins.Any(origin => !string.Equals(origin, requestOrigin, StringComparison.OrdinalIgnoreCase));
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

    public bool ValidateBrowserOrigin(bool requireOrigin = false)
    {
        var request = HttpContext.Request;

        if (request.Headers.TryGetValue("Origin", out var originValues) && originValues.Count > 0)
        {
            if (originValues.Count != 1)
                return false;

            string? rawOrigin = originValues[0];
            return IsAllowedOrigin(rawOrigin);
        }

        if (requireOrigin)
            return false;

        // Login / Register without Origin header:
        string fetchSite = request.Headers["Sec-Fetch-Site"].ToString();
        if (!string.IsNullOrWhiteSpace(fetchSite))
            return string.Equals(fetchSite, "same-origin", StringComparison.OrdinalIgnoreCase)
                   || string.Equals(fetchSite, "none", StringComparison.OrdinalIgnoreCase);

        // Fallback for old browsers without Sec-Fetch-Site:
        string referer = request.Headers.Referer.ToString();
        if (!string.IsNullOrWhiteSpace(referer))
            return Uri.TryCreate(referer, UriKind.Absolute, out var refererUri)
                   && IsAllowedOrigin(refererUri.GetLeftPart(UriPartial.Authority));

        return request.ContentType?.StartsWith("application/json", StringComparison.OrdinalIgnoreCase) == true;
    }

    public void SetRefreshTokenCookie(string refreshToken) => HttpContext.Response.Cookies.Append(RefreshCookieName, refreshToken, new CookieOptions {
        HttpOnly = true,
        Secure = true,
        SameSite = RefreshCookieSameSiteMode,
        Path = RefreshCookiePath,
        Expires = timeProvider.GetUtcNow().AddDays(jwtOptions.Value.RefreshTokenExpirationDays)
    });

    public void DeleteRefreshTokenCookie() => HttpContext.Response.Cookies.Delete(RefreshCookieName, new CookieOptions {
        HttpOnly = true,
        Secure = true,
        SameSite = RefreshCookieSameSiteMode,
        Path = RefreshCookiePath
    });

    private static string NormalizeOrigin(string origin) => origin.Trim().TrimEnd('/');

    private bool IsAllowedOrigin(string? origin)
    {
        if (string.IsNullOrWhiteSpace(origin) || string.Equals(origin, "null", StringComparison.OrdinalIgnoreCase))
            return false;

        string normalizedOrigin = NormalizeOrigin(origin);
        string requestOrigin = $"{HttpContext.Request.Scheme}://{HttpContext.Request.Host}";
        return string.Equals(normalizedOrigin, requestOrigin, StringComparison.OrdinalIgnoreCase) || _allowedOrigins.Contains(normalizedOrigin);
    }
}