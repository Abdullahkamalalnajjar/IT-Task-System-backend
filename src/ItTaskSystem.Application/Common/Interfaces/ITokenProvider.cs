using System.Security.Claims;
using ItTaskSystem.Application.Common.Models.Identity;
using ItTaskSystem.Domain.Common.Results;

namespace ItTaskSystem.Application.Common.Interfaces;

public interface ITokenProvider
{
    /// <summary>Starts a new session for the user and returns its access and refresh tokens.</summary>
    Task<Result<TokenResponse>> GenerateJwtTokenAsync(AppUserDto user, CancellationToken ct = default);

    /// <summary>
    /// Rotates the refresh token of the session named in the (possibly expired) access token.
    /// <see cref="TokenResponse.RefreshToken"/> is null when the caller presented the just-replaced
    /// token inside the grace window: the newer token is already in the browser.
    /// </summary>
    Task<Result<TokenResponse>> RefreshTokenAsync(string accessToken, string refreshToken, CancellationToken ct = default);

    ClaimsPrincipal? GetPrincipalFromExpiredToken(string token);
}
