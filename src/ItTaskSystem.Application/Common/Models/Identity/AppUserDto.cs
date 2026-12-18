using System.Security.Claims;

namespace ItTaskSystem.Application.Common.Models.Identity;

public sealed record AppUserDto(
    string UserId,
    string Email,
    IList<string> Roles,
    IList<Claim> Claims,
    string UserName,
    string FullName);
