using ItTaskSystem.Domain.Common.Results;

using ItTaskSystem.Infrastructure.Identity;

namespace ItTaskSystem.Api.Infrastructure;

/// <summary>
/// CSRF defence for cookie authentication: state-changing requests must carry a custom header, which a
/// cross-site form or image cannot add. Requests that authenticate with an Authorization header are exempt.
/// </summary>
public sealed class CsrfHeaderMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Requested-With";

    public async Task InvokeAsync(HttpContext httpContext)
    {
        var request = httpContext.Request;
        var isSafe = HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || HttpMethods.IsOptions(request.Method);

        if (!isSafe &&
            request.Path.StartsWithSegments("/api") &&
            string.IsNullOrEmpty(request.Headers.Authorization) &&
            !request.Headers.ContainsKey(HeaderName))
        {
            httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
            Result<object?> response = Error.Validation("Csrf_Header_Missing", $"The {HeaderName} header is required.");
            await httpContext.Response.WriteAsJsonAsync(response);
            return;
        }

        await next(httpContext);
    }
}

/// <summary>
/// While an account still has its temporary password, every endpoint except the ones needed to change it
/// answers 403, so the change-password screen cannot be skipped by calling the API directly.
/// </summary>
public sealed class PasswordChangeGuardMiddleware(RequestDelegate next)
{
    public const string ErrorCode = "Password_Change_Required";

    private static readonly string[] AllowedPaths =
    [
        "/api/auth/me",
        "/api/auth/change-password",
        "/api/auth/logout",
        "/api/auth/refresh",
        "/api/auth/login",
        "/api/auth/preferences"
    ];

    public async Task InvokeAsync(HttpContext httpContext)
    {
        if (httpContext.Items.TryGetValue(AuthConstants.MustChangePasswordItem, out var flag) &&
            flag is true &&
            !AllowedPaths.Any(path => httpContext.Request.Path.Equals(path, StringComparison.OrdinalIgnoreCase)))
        {
            httpContext.Response.StatusCode = StatusCodes.Status403Forbidden;
            Result<object?> response = Error.Forbidden(ErrorCode, "Change your temporary password to continue.");
            await httpContext.Response.WriteAsJsonAsync(response);
            return;
        }

        await next(httpContext);
    }
}

public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext httpContext)
    {
        var headers = httpContext.Response.Headers;
        headers.XContentTypeOptions = "nosniff";
        headers.XFrameOptions = "DENY";
        headers["Referrer-Policy"] = "no-referrer";
        headers.CacheControl = "no-store";
        return next(httpContext);
    }
}
