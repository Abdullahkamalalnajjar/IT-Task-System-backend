using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using ItTaskSystem.Application.Common.Interfaces;
using ItTaskSystem.Application.Common.Models.Identity;
using ItTaskSystem.Domain.Common.Results;
using ItTaskSystem.Domain.Identity;

namespace ItTaskSystem.Infrastructure.Identity;

public sealed class TokenProvider(
    IConfiguration configuration,
    IApplicationDbContext context,
    ILogger<TokenProvider> logger,
    IdentityClaimsFactory identityClaimsFactory,
    IIdentityService identityService) : ITokenProvider
{
    public const string SessionIdClaimType = "sid";

    // A second tab may present the token that another tab rotated a moment ago.
    private static readonly TimeSpan RotationGrace = TimeSpan.FromSeconds(60);

    public async Task<Result<TokenResponse>> GenerateJwtTokenAsync(AppUserDto user, CancellationToken ct = default)
    {
        await context.RefreshTokens
            .Where(token => token.UserId == user.UserId && token.ExpiresOnUtc <= DateTimeOffset.UtcNow)
            .ExecuteDeleteAsync(ct);

        var rawRefreshToken = NewRefreshToken();
        var session = new RefreshToken
        {
            Id = Guid.NewGuid(),
            Token = Hash(rawRefreshToken),
            UserId = user.UserId,
            ExpiresOnUtc = DateTimeOffset.UtcNow.Add(RefreshLifetime)
        };

        context.RefreshTokens.Add(session);
        await context.SaveChangesAsync(ct);

        return CreateResponse(user, session.Id, rawRefreshToken);
    }

    public async Task<Result<TokenResponse>> RefreshTokenAsync(string accessToken, string refreshToken, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(accessToken) || string.IsNullOrWhiteSpace(refreshToken))
        {
            return Error.Unauthorized("Refresh_Token_Invalid", "Access token and refresh token are required.");
        }

        var principal = GetPrincipalFromExpiredToken(accessToken);
        var userId = principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId) ||
            !Guid.TryParse(principal?.FindFirstValue(SessionIdClaimType), out var sessionId))
        {
            return Error.Unauthorized("Refresh_Token_Invalid", "Access token is invalid.");
        }

        var session = await context.RefreshTokens
            .FirstOrDefaultAsync(token => token.Id == sessionId && token.UserId == userId, ct);

        if (session is null || session.ExpiresOnUtc <= DateTimeOffset.UtcNow)
        {
            return Error.Unauthorized("Refresh_Token_Invalid", "The session has ended.");
        }

        var presentedHash = Hash(refreshToken);
        var isCurrent = FixedEquals(session.Token, presentedHash);
        var isJustRotated = !isCurrent
            && session.PreviousToken is not null
            && FixedEquals(session.PreviousToken, presentedHash)
            && session.RotatedAtUtc > DateTimeOffset.UtcNow.Subtract(RotationGrace);

        if (!isCurrent && !isJustRotated)
        {
            // An old refresh token was replayed: treat the session as compromised.
            logger.LogWarning("Refresh token reuse detected for session {SessionId}; the session was revoked.", sessionId);
            context.RefreshTokens.Remove(session);
            await context.SaveChangesAsync(ct);
            return Error.Unauthorized("Refresh_Token_Invalid", "The session has ended.");
        }

        var userResult = await identityService.GetUserByIdAsync(userId);
        if (userResult.IsError)
        {
            return userResult.Errors;
        }

        if (isJustRotated)
        {
            return CreateResponse(userResult.Value, session.Id, rawRefreshToken: null);
        }

        var rawRefreshToken = NewRefreshToken();
        session.PreviousToken = session.Token;
        session.RotatedAtUtc = DateTimeOffset.UtcNow;
        session.Token = Hash(rawRefreshToken);
        session.ExpiresOnUtc = DateTimeOffset.UtcNow.Add(RefreshLifetime);
        await context.SaveChangesAsync(ct);

        return CreateResponse(userResult.Value, session.Id, rawRefreshToken);
    }

    public ClaimsPrincipal? GetPrincipalFromExpiredToken(string token)
    {
        var tokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["JwtSettings:Secret"]!)),
            ValidateIssuer = true,
            ValidIssuer = configuration["JwtSettings:Issuer"],
            ValidateAudience = true,
            ValidAudience = configuration["JwtSettings:Audience"],
            ValidateLifetime = false,
            ClockSkew = TimeSpan.Zero
        };

        try
        {
            var tokenHandler = new JwtSecurityTokenHandler();
            var principal = tokenHandler.ValidateToken(token, tokenValidationParameters, out var securityToken);

            if (securityToken is not JwtSecurityToken jwtSecurityToken ||
                !jwtSecurityToken.Header.Alg.Equals(SecurityAlgorithms.HmacSha256, StringComparison.InvariantCultureIgnoreCase))
            {
                logger.LogWarning("Expired access token used an invalid security algorithm.");
                return null;
            }

            return principal;
        }
        catch (Exception exception) when (exception is SecurityTokenException or ArgumentException)
        {
            logger.LogWarning(exception, "Expired access token validation failed.");
            return null;
        }
    }

    private TimeSpan RefreshLifetime =>
        TimeSpan.FromDays(int.TryParse(configuration["JwtSettings:RefreshTokenDays"], out var days) && days > 0 ? days : 7);

    private TokenResponse CreateResponse(AppUserDto user, Guid sessionId, string? rawRefreshToken)
    {
        var jwtSettings = configuration.GetSection("JwtSettings");
        var expires = DateTime.UtcNow.AddMinutes(int.Parse(jwtSettings["TokenExpirationInMinutes"]!));

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.UserId),
            new(ClaimTypes.NameIdentifier, user.UserId),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(ClaimTypes.Name, user.UserName),
            new(SessionIdClaimType, sessionId.ToString())
        };

        foreach (var role in user.Roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        foreach (var claim in identityClaimsFactory.Create(user.Roles, user.Claims))
        {
            if (claims.All(existingClaim => existingClaim.Type != claim.Type || existingClaim.Value != claim.Value))
            {
                claims.Add(claim);
            }
        }

        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Expires = expires,
            Issuer = jwtSettings["Issuer"]!,
            Audience = jwtSettings["Audience"]!,
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings["Secret"]!)),
                SecurityAlgorithms.HmacSha256Signature)
        };

        var tokenHandler = new JwtSecurityTokenHandler();

        return new TokenResponse
        {
            AccessToken = tokenHandler.WriteToken(tokenHandler.CreateToken(descriptor)),
            RefreshToken = rawRefreshToken,
            ExpiresOnUtc = expires
        };
    }

    private static string NewRefreshToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static bool FixedEquals(string left, string right) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(left), Encoding.UTF8.GetBytes(right));
}
