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

        headers.ContentSecurityPolicy = context.Request.Path.StartsWithSegments("/api/files")
            ? "default-src 'none'; sandbox"
            : "default-src 'none'; frame-ancestors 'none'";

        if (context.Request.Path.StartsWithSegments("/api/auth"))
            headers.CacheControl = "no-store";
    }
}