using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ItTaskSystem.Api.Services;
using ItTaskSystem.Application.Common.Interfaces;
using ItTaskSystem.Application.Common.Models.Identity;
using ItTaskSystem.Domain.Common.Results;
using ItTaskSystem.Infrastructure.Identity;

namespace ItTaskSystem.Api.Controllers;

[Route("api/auth")]
public sealed class AuthController(IAuthService authService, ITokenProvider tokenProvider, AuthCookies cookies) : ApiController
{
    public const string RateLimitPolicy = "auth";

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicy)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        // "Switch user" signs in while another session is still open. That session is kept until the new
        // sign-in succeeds, so cancelling returns to it untouched.
        var previousSessionId = ReadSessionIdFromCookie();

        var result = await authService.LoginAsync(request, cancellationToken);
        if (result.IsError)
        {
            return Problem(result.Errors);
        }

        if (previousSessionId is { } sessionId)
        {
            await authService.LogoutAsync(sessionId, cancellationToken);
        }

        cookies.Write(Response, result.Value.Tokens);
        return Success(result.Value.User);
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<IActionResult> Refresh(CancellationToken cancellationToken)
    {
        Request.Cookies.TryGetValue(AuthConstants.AccessTokenCookie, out var accessToken);
        Request.Cookies.TryGetValue(AuthCookies.RefreshTokenCookie, out var refreshToken);

        var result = await tokenProvider.RefreshTokenAsync(accessToken ?? string.Empty, refreshToken ?? string.Empty, cancellationToken);
        if (result.IsError)
        {
            cookies.Clear(Response);
            return Problem(result.Errors);
        }

        cookies.Write(Response, result.Value);
        return Success(Result.Success);
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        // Works with an expired access token too: signing out must always be possible.
        if (ReadSessionIdFromCookie() is { } sessionId)
        {
            await authService.LogoutAsync(sessionId, cancellationToken);
        }

        cookies.Clear(Response);
        return Success(Result.Success);
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<IActionResult> Me(CancellationToken cancellationToken) =>
        Respond(await authService.GetCurrentAsync(cancellationToken));

    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicy)]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequest request, CancellationToken cancellationToken)
    {
        // Same answer whether or not the address is registered.
        await authService.ForgotPasswordAsync(request.Email, cancellationToken);
        return Success(Result.Success);
    }

    [HttpPost("reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicy)]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request, CancellationToken cancellationToken) =>
        Respond(await authService.ResetPasswordAsync(request, cancellationToken));

    [HttpPost("change-password")]
    [Authorize]
    [EnableRateLimiting(RateLimitPolicy)]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken cancellationToken) =>
        Respond(await authService.ChangePasswordAsync(request, cancellationToken));

    [HttpPut("preferences")]
    [Authorize]
    public async Task<IActionResult> UpdatePreferences([FromBody] PreferencesRequest request, CancellationToken cancellationToken) =>
        Respond(await authService.UpdatePreferencesAsync(request, cancellationToken));

    private Guid? ReadSessionIdFromCookie()
    {
        if (!Request.Cookies.TryGetValue(AuthConstants.AccessTokenCookie, out var accessToken) ||
            string.IsNullOrEmpty(accessToken))
        {
            return null;
        }

        var principal = tokenProvider.GetPrincipalFromExpiredToken(accessToken);
        return Guid.TryParse(principal?.FindFirstValue(TokenProvider.SessionIdClaimType), out var sessionId) ? sessionId : null;
    }
}
