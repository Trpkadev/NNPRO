namespace Backend.Extensions;

internal static class SecurityHeaders {
    public static void Apply(HttpContext context, bool isDevelopment)
    {
        bool isDevDocs = isDevelopment
                         && (context.Request.Path.StartsWithSegments("/scalar")
                             || context.Request.Path.StartsWithSegments("/openapi"));

        if (isDevDocs)
            return;

        var headers = context.Response.Headers;
        headers.XContentTypeOptions = "nosniff";
        headers.XFrameOptions = "DENY";
        headers["Referrer-Policy"] = "no-referrer";

        if (!isDevelopment)
            headers.StrictTransportSecurity = "max-age=31536000; includeSubDomains";

        headers.ContentSecurityPolicy = context.Request.Path.StartsWithSegments("/api/files")
            ? "default-src 'none'; sandbox"
            : "default-src 'none'; frame-ancestors 'none'";

        bool isSensitivePath = context.Request.Path.StartsWithSegments("/api/auth")
                               || context.Request.Path.StartsWithSegments("/api/users")
                               || context.Request.Path.StartsWithSegments("/api/admin")
                               || context.Request.Path.StartsWithSegments("/api/quizzes");

        if (!isSensitivePath)
            return;

        headers.CacheControl = "no-store, no-cache";
        headers.Pragma = "no-cache";
    }
}