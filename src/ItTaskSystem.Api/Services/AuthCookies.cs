using Microsoft.Extensions.Options;
using ItTaskSystem.Application.Common.Models.Identity;

using ItTaskSystem.Infrastructure.Identity;

namespace ItTaskSystem.Api.Services;

public sealed class AuthCookieOptions
{
    public const string SectionName = "AuthCookies";

    /// <summary>Send the cookies over HTTPS only. Must stay true outside local development.</summary>
    public bool Secure { get; set; } = true;

    /// <summary>How long the browser keeps the cookies; matches the refresh token lifetime.</summary>
    public int LifetimeDays { get; set; } = 7;
}

/// <summary>
/// Tokens never reach JavaScript: both travel in HttpOnly, SameSite=Strict cookies. The refresh token is
/// only sent to the auth endpoints.
/// </summary>
public sealed class AuthCookies(IOptions<AuthCookieOptions> options)
{
    public const string RefreshTokenCookie = "its_refresh";

    private const string RefreshPath = "/api/auth";

    public void Write(HttpResponse response, TokenResponse tokens)
    {
        // The access cookie outlives the token inside it on purpose: the expired token names the session
        // that the refresh endpoint has to renew.
        response.Cookies.Append(AuthConstants.AccessTokenCookie, tokens.AccessToken!, Build("/"));

        if (tokens.RefreshToken is not null)
        {
            response.Cookies.Append(RefreshTokenCookie, tokens.RefreshToken, Build(RefreshPath));
        }
    }

    public void Clear(HttpResponse response)
    {
        response.Cookies.Delete(AuthConstants.AccessTokenCookie, Build("/"));
        response.Cookies.Delete(RefreshTokenCookie, Build(RefreshPath));
    }

    private CookieOptions Build(string path) => new()
    {
        HttpOnly = true,
        Secure = options.Value.Secure,
        SameSite = SameSiteMode.Strict,
        Path = path,
        IsEssential = true,
        Expires = DateTimeOffset.UtcNow.AddDays(options.Value.LifetimeDays)
    };
}
