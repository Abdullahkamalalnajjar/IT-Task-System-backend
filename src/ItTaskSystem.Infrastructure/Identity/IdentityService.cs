using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ItTaskSystem.Application.Common.Interfaces;
using ItTaskSystem.Application.Common.Models.Identity;
using ItTaskSystem.Domain.Common.Results;

namespace ItTaskSystem.Infrastructure.Identity;

public sealed class IdentityService(
    UserManager<AppUser> userManager,
    IUserClaimsPrincipalFactory<AppUser> userClaimsPrincipalFactory,
    IAuthorizationService authorizationService,
    IdentityClaimsFactory identityClaimsFactory) : IIdentityService
{
    public async Task<bool> IsInRoleAsync(string userId, string role)
    {
        var user = await FindActiveUserByIdAsync(userId);
        return user is not null && await userManager.IsInRoleAsync(user, role);
    }

    public async Task<bool> AuthorizeAsync(string userId, string? policyName)
    {
        if (string.IsNullOrWhiteSpace(policyName))
        {
            return false;
        }

        var user = await FindActiveUserByIdAsync(userId);
        if (user is null)
        {
            return false;
        }

        var principal = await userClaimsPrincipalFactory.CreateAsync(user);
        var roles = await userManager.GetRolesAsync(user);
        var storedClaims = await userManager.GetClaimsAsync(user);
        var effectiveClaims = identityClaimsFactory.Create(roles, storedClaims);

        if (principal.Identity is ClaimsIdentity identity)
        {
            identityClaimsFactory.AddMissingClaims(identity, effectiveClaims);
        }

        var result = await authorizationService.AuthorizeAsync(principal, null, policyName);
        return result.Succeeded;
    }

    public async Task<Result<AppUserDto>> GetUserByIdAsync(string userId)
    {
        var user = await FindActiveUserByIdAsync(userId);
        if (user is null)
        {
            return Error.NotFound("User_Not_Found", "The user was not found.");
        }

        return await BuildAppUserDtoAsync(user);
    }

    public async Task<string?> GetUserNameAsync(string userId)
    {
        var user = await FindActiveUserByIdAsync(userId);
        return user?.UserName;
    }

    public async Task<Dictionary<string, string?>> GetUserNamesAsync(List<string> userIds)
    {
        ArgumentNullException.ThrowIfNull(userIds);

        var distinctIds = userIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct()
            .ToList();

        if (distinctIds.Count == 0)
        {
            return new Dictionary<string, string?>();
        }

        var users = await userManager.Users
            .Where(user => distinctIds.Contains(user.Id) && !user.IsDeleted)
            .Select(user => new { user.Id, user.UserName })
            .ToListAsync();

        return users.ToDictionary(user => user.Id, user => user.UserName);
    }

    public async Task<AppUserDto> BuildAppUserDtoAsync(AppUser user)
    {
        var roles = await userManager.GetRolesAsync(user);
        var storedClaims = await userManager.GetClaimsAsync(user);
        var effectiveClaims = identityClaimsFactory.Create(roles, storedClaims);

        return new AppUserDto(
            user.Id,
            user.Email ?? string.Empty,
            roles,
            effectiveClaims,
            user.UserName ?? string.Empty,
            user.FullName);
    }

    private Task<AppUser?> FindActiveUserByIdAsync(string userId)
        => userManager.Users.FirstOrDefaultAsync(user => user.Id == userId && !user.IsDeleted && user.IsActive);
}
