using System.Data;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ItTaskSystem.Application.Common.Interfaces;
using ItTaskSystem.Application.Common.Models;
using ItTaskSystem.Application.Common.Models.Users;
using ItTaskSystem.Domain.Common.Results;
using ItTaskSystem.Domain.Identity;
using ItTaskSystem.Infrastructure.Common;
using ItTaskSystem.Infrastructure.Data;

namespace ItTaskSystem.Infrastructure.Identity;

public sealed partial class UserManagementService(
    AppDbContext context,
    UserManager<AppUser> userManager,
    PasswordPolicy passwordPolicy,
    ISystemSettings settings,
    IUser currentUser,
    IAuditService audit,
    INotificationService email,
    IOptions<AppOptions> appOptions,
    ILogger<UserManagementService> logger) : IUserManagementService, IUserDirectory
{
    private static readonly string[] PrivilegedRoles = [nameof(Role.Administrator), nameof(Role.Manager)];

    private static readonly Error NotFound = Error.NotFound("User_Not_Found", "The user was not found.");

    private static readonly Error LastPrivileged = Error.Conflict(
        "Last_Privileged_Account",
        "At least one active Administrator or Manager must remain.");

    public async Task<PagedResult<UserDto>> ListAsync(UserQuery query, CancellationToken ct = default)
    {
        var rows = Rows();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            rows = rows.Where(row =>
                row.User.FullName.Contains(term) ||
                row.User.UserName!.Contains(term) ||
                row.User.Email!.Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(query.Role))
        {
            rows = rows.Where(row => row.Role == query.Role);
        }

        if (query.IsActive is { } isActive)
        {
            rows = rows.Where(row => row.User.IsActive == isActive);
        }

        var total = await rows.CountAsync(ct);
        var page = await rows
            .OrderBy(row => row.User.FullName)
            .Skip(query.Skip)
            .Take(query.SafePageSize)
            .AsNoTracking()
            .ToListAsync(ct);

        return new PagedResult<UserDto>(page.Select(row => ToDto(row.User, row.Role)).ToList(), total, query.SafePage, query.SafePageSize);
    }

    public async Task<UserStatsDto> GetStatsAsync(CancellationToken ct = default)
    {
        var groups = await Rows()
            .GroupBy(row => new { row.Role, row.User.IsActive })
            .Select(group => new { group.Key.Role, group.Key.IsActive, Count = group.Count() })
            .ToListAsync(ct);

        return new UserStatsDto(
            groups.Sum(group => group.Count),
            groups.Where(group => group.Role == nameof(Role.Administrator)).Sum(group => group.Count),
            groups.Where(group => group.Role == nameof(Role.Manager)).Sum(group => group.Count),
            groups.Where(group => group.Role == nameof(Role.Employee)).Sum(group => group.Count),
            groups.Where(group => group.IsActive).Sum(group => group.Count),
            groups.Where(group => !group.IsActive).Sum(group => group.Count));
    }

    public async Task<Result<UserDto>> GetAsync(string id, CancellationToken ct = default)
    {
        var row = await Rows().AsNoTracking().FirstOrDefaultAsync(candidate => candidate.User.Id == id, ct);
        return row is null ? NotFound : ToDto(row.User, row.Role);
    }

    public async Task<Result<UserSavedDto>> CreateAsync(SaveUserRequest request, CancellationToken ct = default)
    {
        if (!TryParseRole(request.Role, out var role))
        {
            return InvalidRole();
        }

        var emailAddress = request.Email.Trim();
        if (await userManager.FindByEmailAsync(emailAddress) is not null)
        {
            return Error.Conflict("Email_Already_Exists", "Another account already uses this email address.");
        }

        var userNameResult = await ResolveUserNameAsync(request.UserName, emailAddress, excludeUserId: null, ct);
        if (userNameResult.IsError)
        {
            return userNameResult.Errors;
        }

        var systemSettings = await settings.GetAsync(ct);
        var temporaryPassword = PasswordPolicy.GenerateTemporary();

        var user = new AppUser
        {
            UserName = userNameResult.Value,
            Email = emailAddress,
            FullName = request.FullName.Trim(),
            EmailConfirmed = true,
            IsActive = request.IsActive,
            IsUnavailable = request.IsUnavailable,
            MaxActiveTasks = request.MaxActiveTasks,
            MustChangePassword = true,
            TempPasswordExpiresUtc = DateTimeOffset.UtcNow.AddHours(systemSettings.TempPasswordHours),
            CreatedUtc = DateTime.UtcNow
        };

        await using (var transaction = await context.Database.BeginTransactionAsync(ct))
        {
            var createResult = await userManager.CreateAsync(user, temporaryPassword);
            if (!createResult.Succeeded)
            {
                return ToErrors(createResult.Errors);
            }

            var roleResult = await userManager.AddToRoleAsync(user, role.ToString());
            if (!roleResult.Succeeded)
            {
                return ToErrors(roleResult.Errors);
            }

            passwordPolicy.Record(user);
            audit.Add("User.Created", "User", user.Id, $"{user.FullName} ({user.UserName}) as {role}");
            await context.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        var emailSent = await SendCredentialsAsync(user, temporaryPassword, systemSettings.TempPasswordHours, ct);
        return new UserSavedDto(ToDto(user, role.ToString()), emailSent);
    }

    public async Task<Result<UserDto>> UpdateAsync(string id, SaveUserRequest request, CancellationToken ct = default)
    {
        if (!TryParseRole(request.Role, out var newRole))
        {
            return InvalidRole();
        }

        // Serializable: two concurrent requests must not each remove "the other" last privileged account.
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var row = await Rows().FirstOrDefaultAsync(candidate => candidate.User.Id == id, ct);
        if (row is null)
        {
            return NotFound;
        }

        var user = row.User;
        var oldRole = row.Role;
        var roleChanged = !string.Equals(oldRole, newRole.ToString(), StringComparison.Ordinal);
        var statusChanged = user.IsActive != request.IsActive;

        if (user.Id == currentUser.Id && (roleChanged || statusChanged))
        {
            return Error.Forbidden("Cannot_Modify_Own_Access", "You cannot change your own role or status.");
        }

        var wasPrivileged = user.IsActive && PrivilegedRoles.Contains(oldRole);
        var staysPrivileged = request.IsActive && PrivilegedRoles.Contains(newRole.ToString());
        if (wasPrivileged && !staysPrivileged && !await AnotherActivePrivilegedExistsAsync(user.Id, ct))
        {
            return LastPrivileged;
        }

        var emailAddress = request.Email.Trim();
        if (!string.Equals(user.Email, emailAddress, StringComparison.OrdinalIgnoreCase))
        {
            var owner = await userManager.FindByEmailAsync(emailAddress);
            if (owner is not null && owner.Id != user.Id)
            {
                return Error.Conflict("Email_Already_Exists", "Another account already uses this email address.");
            }
        }

        var userName = user.UserName!;
        if (!string.IsNullOrWhiteSpace(request.UserName) &&
            !string.Equals(request.UserName.Trim(), user.UserName, StringComparison.OrdinalIgnoreCase))
        {
            var userNameResult = await ResolveUserNameAsync(request.UserName, emailAddress, user.Id, ct);
            if (userNameResult.IsError)
            {
                return userNameResult.Errors;
            }

            userName = userNameResult.Value;
        }

        var changes = Changes(
            ("name", user.FullName, request.FullName.Trim()),
            ("email", user.Email, emailAddress),
            ("username", user.UserName, userName),
            ("role", oldRole, newRole.ToString()),
            ("active", user.IsActive.ToString(), request.IsActive.ToString()),
            ("unavailable", user.IsUnavailable.ToString(), request.IsUnavailable.ToString()),
            ("max active tasks", user.MaxActiveTasks?.ToString(), request.MaxActiveTasks?.ToString()));

        user.FullName = request.FullName.Trim();
        user.Email = emailAddress;
        user.UserName = userName;
        user.IsActive = request.IsActive;
        user.IsUnavailable = request.IsUnavailable;
        user.MaxActiveTasks = request.MaxActiveTasks;

        var updateResult = await userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return ToErrors(updateResult.Errors);
        }

        if (roleChanged)
        {
            await userManager.RemoveFromRoleAsync(user, oldRole);
            await userManager.AddToRoleAsync(user, newRole.ToString());
        }

        if (roleChanged || (statusChanged && !request.IsActive))
        {
            // Permissions live in the access token, so the user has to sign in again.
            await EndSessionsAsync(user.Id, ct);
        }

        if (changes.Length > 0)
        {
            audit.Add("User.Updated", "User", user.Id, $"{user.FullName}: {changes}");
        }

        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return ToDto(user, newRole.ToString());
    }

    public async Task<Result<UserDto>> SetStatusAsync(string id, bool isActive, CancellationToken ct = default)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var row = await Rows().FirstOrDefaultAsync(candidate => candidate.User.Id == id, ct);
        if (row is null)
        {
            return NotFound;
        }

        var user = row.User;
        if (user.IsActive == isActive)
        {
            return ToDto(user, row.Role);
        }

        if (!isActive)
        {
            if (user.Id == currentUser.Id)
            {
                return Error.Forbidden("Cannot_Deactivate_Self", "You cannot deactivate your own account.");
            }

            if (PrivilegedRoles.Contains(row.Role) && !await AnotherActivePrivilegedExistsAsync(user.Id, ct))
            {
                return LastPrivileged;
            }
        }

        user.IsActive = isActive;
        var updateResult = await userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return ToErrors(updateResult.Errors);
        }

        if (!isActive)
        {
            await EndSessionsAsync(user.Id, ct);
        }

        audit.Add(isActive ? "User.Activated" : "User.Deactivated", "User", user.Id, $"{user.FullName} ({user.UserName})");
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return ToDto(user, row.Role);
    }

    public async Task<Result<UserSavedDto>> ResendCredentialsAsync(string id, CancellationToken ct = default)
    {
        var row = await Rows().FirstOrDefaultAsync(candidate => candidate.User.Id == id, ct);
        if (row is null)
        {
            return NotFound;
        }

        var user = row.User;
        var systemSettings = await settings.GetAsync(ct);
        var temporaryPassword = PasswordPolicy.GenerateTemporary();

        // Replacing the hash is what invalidates the previous temporary password.
        user.PasswordHash = userManager.PasswordHasher.HashPassword(user, temporaryPassword);
        user.MustChangePassword = true;
        user.TempPasswordExpiresUtc = DateTimeOffset.UtcNow.AddHours(systemSettings.TempPasswordHours);
        user.AccessFailedCount = 0;
        user.LockoutEnd = null;

        var updateResult = await userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return ToErrors(updateResult.Errors);
        }

        await userManager.UpdateSecurityStampAsync(user);
        await EndSessionsAsync(user.Id, ct);

        passwordPolicy.Record(user);
        audit.Add("User.CredentialsResent", "User", user.Id, $"{user.FullName} ({user.UserName})");
        await context.SaveChangesAsync(ct);

        var emailSent = await SendCredentialsAsync(user, temporaryPassword, systemSettings.TempPasswordHours, ct);
        return new UserSavedDto(ToDto(user, row.Role), emailSent);
    }

    public async Task<Result<Deleted>> DeleteAsync(string id, CancellationToken ct = default)
    {
        if (id == currentUser.Id)
        {
            return Error.Forbidden("Cannot_Delete_Self", "You cannot delete your own account.");
        }

        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var row = await Rows().FirstOrDefaultAsync(candidate => candidate.User.Id == id, ct);
        if (row is null)
        {
            return NotFound;
        }

        var user = row.User;
        if (user.IsActive && PrivilegedRoles.Contains(row.Role) && !await AnotherActivePrivilegedExistsAsync(user.Id, ct))
        {
            return LastPrivileged;
        }

        var label = $"{user.FullName} ({user.UserName}, {user.Email})";

        // Soft delete: the row stays so tasks and history keep showing the person's name, while the
        // username and email are released for reuse.
        var suffix = user.Id[..8];
        user.IsDeleted = true;
        user.IsActive = false;
        user.DeletedAtUtc = DateTimeOffset.UtcNow;
        user.UserName = $"deleted-{suffix}-{user.UserName}";
        user.Email = $"deleted-{suffix}-{user.Email}";
        user.LockoutEnabled = true;
        user.LockoutEnd = DateTimeOffset.MaxValue;

        var updateResult = await userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            return ToErrors(updateResult.Errors);
        }

        await userManager.UpdateSecurityStampAsync(user);
        await EndSessionsAsync(user.Id, ct);

        audit.Add("User.Deleted", "User", user.Id, label);
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return Result.Deleted;
    }

    public async Task<Dictionary<string, UserBrief>> GetBriefsAsync(IEnumerable<string?> ids, CancellationToken ct = default)
    {
        var distinct = ids.Where(id => !string.IsNullOrEmpty(id)).Select(id => id!).Distinct().ToList();
        if (distinct.Count == 0)
        {
            return [];
        }

        // Deleted users are included on purpose: old records must still show who did the work.
        var users = await (
            from user in context.Users.AsNoTracking()
            where distinct.Contains(user.Id)
            join userRole in context.UserRoles on user.Id equals userRole.UserId into userRoles
            from userRole in userRoles.DefaultIfEmpty()
            join role in context.Roles on userRole.RoleId equals role.Id into roles
            from role in roles.DefaultIfEmpty()
            select new UserBrief(user.Id, user.FullName, role.Name ?? string.Empty, user.IsActive && !user.IsDeleted))
            .ToListAsync(ct);

        return users.GroupBy(user => user.Id).ToDictionary(group => group.Key, group => group.First());
    }

    public Task<List<string>> FindIdsByNameAsync(string search, CancellationToken ct = default)
    {
        var term = search.Trim();
        return context.Users
            .Where(user => user.FullName.Contains(term) || user.UserName!.Contains(term))
            .Select(user => user.Id)
            .Take(200)
            .ToListAsync(ct);
    }

    private IQueryable<UserRow> Rows() =>
        from user in context.Users
        where !user.IsDeleted
        join userRole in context.UserRoles on user.Id equals userRole.UserId
        join role in context.Roles on userRole.RoleId equals role.Id
        select new UserRow { User = user, Role = role.Name! };

    private Task<bool> AnotherActivePrivilegedExistsAsync(string excludedUserId, CancellationToken ct) =>
        Rows().AnyAsync(row => row.User.Id != excludedUserId && row.User.IsActive && PrivilegedRoles.Contains(row.Role), ct);

    private Task EndSessionsAsync(string userId, CancellationToken ct) =>
        context.RefreshTokens.Where(token => token.UserId == userId).ExecuteDeleteAsync(ct);

    /// <summary>
    /// Uses the requested username when given, otherwise derives one from the part of the email before @
    /// and appends a number until it is free.
    /// </summary>
    private async Task<Result<string>> ResolveUserNameAsync(string? requested, string emailAddress, string? excludeUserId, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(requested))
        {
            var candidate = requested.Trim();
            if (!UserNamePattern().IsMatch(candidate))
            {
                return Error.Validation("UserName_Invalid", "The username must be 3-64 characters: letters, digits, dot, dash or underscore.");
            }

            return await IsUserNameTakenAsync(candidate, excludeUserId, ct)
                ? Error.Conflict("UserName_Already_Exists", "Another account already uses this username.")
                : candidate;
        }

        var baseName = InvalidUserNameCharacters().Replace(emailAddress.Split('@')[0], string.Empty).ToLowerInvariant();
        if (baseName.Length < 3)
        {
            baseName = $"user.{baseName}".TrimEnd('.');
        }

        var generated = baseName;
        for (var suffix = 2; await IsUserNameTakenAsync(generated, excludeUserId, ct); suffix++)
        {
            generated = $"{baseName}{suffix}";
        }

        return generated;
    }

    private Task<bool> IsUserNameTakenAsync(string userName, string? excludeUserId, CancellationToken ct)
    {
        var normalized = userManager.NormalizeName(userName);
        return context.Users.AnyAsync(user => user.NormalizedUserName == normalized && user.Id != excludeUserId, ct);
    }

    private async Task<bool> SendCredentialsAsync(AppUser user, string temporaryPassword, int validHours, CancellationToken ct)
    {
        try
        {
            var loginUrl = $"{appOptions.Value.FrontendUrl.TrimEnd('/')}/login";
            var (subject, body) = EmailTemplates.Credentials(user.FullName, user.UserName!, temporaryPassword, loginUrl, validHours);
            return await email.SendEmailAsync(user.Email!, subject, body, isBodyHtml: true, ct);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not email credentials to user {UserId}.", user.Id);
            return false;
        }
    }

    private static string Changes(params (string Label, string? Old, string? New)[] fields) =>
        string.Join("; ", fields
            .Where(field => !string.Equals(field.Old ?? string.Empty, field.New ?? string.Empty, StringComparison.Ordinal))
            .Select(field => $"{field.Label}: {field.Old ?? "-"} -> {field.New ?? "-"}"));

    private static bool TryParseRole(string value, out Role role) =>
        Enum.TryParse(value, ignoreCase: true, out role) && Enum.IsDefined(role);

    private static Error InvalidRole() =>
        Error.Validation("Role_Invalid", $"Role must be one of: {string.Join(", ", Enum.GetNames<Role>())}.");

    private static UserDto ToDto(AppUser user, string role) => new(
        user.Id,
        user.FullName,
        user.Email ?? string.Empty,
        user.UserName ?? string.Empty,
        role,
        user.IsActive,
        user.MustChangePassword,
        user.IsUnavailable,
        user.MaxActiveTasks,
        user.CreatedUtc,
        user.LastLoginUtc);

    private static List<Error> ToErrors(IEnumerable<IdentityError> identityErrors) =>
        identityErrors
            .Select(error => Error.Validation(
                string.IsNullOrWhiteSpace(error.Code) ? "Identity_Error" : error.Code,
                string.IsNullOrWhiteSpace(error.Description) ? "Identity operation failed." : error.Description))
            .ToList();

    [GeneratedRegex("^[A-Za-z0-9._-]{3,64}$")]
    private static partial Regex UserNamePattern();

    [GeneratedRegex("[^A-Za-z0-9._-]")]
    private static partial Regex InvalidUserNameCharacters();

    private sealed class UserRow
    {
        public AppUser User { get; init; } = null!;

        public string Role { get; init; } = string.Empty;
    }
}
