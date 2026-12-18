using System.Security.Claims;
using ItTaskSystem.Application.Common.Interfaces;
using ItTaskSystem.Domain.Identity;
using ItTaskSystem.Infrastructure.Identity;

namespace ItTaskSystem.Api.Services;

public sealed class CurrentUser(IHttpContextAccessor httpContextAccessor) : IUser
{
    private ClaimsPrincipal? Principal => httpContextAccessor.HttpContext?.User;

    public string? Id => Principal?.FindFirstValue(ClaimTypes.NameIdentifier);

    public string? UserName => Principal?.FindFirstValue(ClaimTypes.Name);

    public bool IsManager =>
        Principal is not null &&
        (Principal.IsInRole(nameof(Role.Administrator)) || Principal.IsInRole(nameof(Role.Manager)));

    public Guid? SessionId =>
        Guid.TryParse(Principal?.FindFirstValue(TokenProvider.SessionIdClaimType), out var sessionId) ? sessionId : null;

    public string? IpAddress => httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
}
