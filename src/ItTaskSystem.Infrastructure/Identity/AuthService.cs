using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ItTaskSystem.Application.Common.Interfaces;
using ItTaskSystem.Application.Common.Models.Identity;
using ItTaskSystem.Application.Common.Security;
using ItTaskSystem.Domain.Common.Results;
using ItTaskSystem.Infrastructure.Common;
using ItTaskSystem.Infrastructure.Data;

namespace ItTaskSystem.Infrastructure.Identity;

public sealed class AuthService(
    AppDbContext context,
    UserManager<AppUser> userManager,
    IdentityService identityService,
    ITokenProvider tokenProvider,
    PasswordPolicy passwordPolicy,
    IUser currentUser,
    IAuditService audit,
    INotificationService email,
    IOptions<AppOptions> appOptions,
    ILogger<AuthService> logger) : IAuthService
{
    private static readonly Error InvalidLogin =
        Error.Unauthorized("Invalid_Login_Attempt", "The username or password is incorrect.");

    public async Task<Result<AuthSession>> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        var identifier = request.Identifier.Trim();
        var normalizedName = userManager.NormalizeName(identifier);
        var normalizedEmail = userManager.NormalizeEmail(identifier);

        var user = await userManager.Users.FirstOrDefaultAsync(
            candidate => !candidate.IsDeleted &&
                         (candidate.NormalizedUserName == normalizedName || candidate.NormalizedEmail == normalizedEmail),
            ct);

        if (user is null)
        {
            await RecordFailedLoginAsync(null, identifier, "Unknown account", ct);
            return InvalidLogin;
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            await RecordFailedLoginAsync(user, identifier, "Account locked", ct);
            return Error.Unauthorized("Account_Locked", "Too many failed attempts. Try again in a few minutes.");
        }

        if (!await userManager.CheckPasswordAsync(user, request.Password))
        {
            // Counts towards the temporary lockout configured in Identity options.
            await userManager.AccessFailedAsync(user);
            await RecordFailedLoginAsync(user, identifier, "Wrong password", ct);
            return InvalidLogin;
        }

        if (!user.IsActive)
        {
            await RecordFailedLoginAsync(user, identifier, "Account inactive", ct);
            return Error.Unauthorized("Account_Inactive", "This account is inactive. Contact your manager.");
        }

        if (user.MustChangePassword && user.TempPasswordExpiresUtc is { } expiry && expiry <= DateTimeOffset.UtcNow)
        {
            await RecordFailedLoginAsync(user, identifier, "Temporary password expired", ct);
            return Error.Unauthorized("Temp_Password_Expired", "The temporary password has expired. Ask your manager to resend your credentials.");
        }

        user.AccessFailedCount = 0;
        user.LastLoginUtc = DateTime.UtcNow;
        await userManager.UpdateAsync(user);

        var appUser = await identityService.BuildAppUserDtoAsync(user);
        var tokens = await tokenProvider.GenerateJwtTokenAsync(appUser, ct);
        if (tokens.IsError)
        {
            return tokens.Errors;
        }

        audit.Add("Auth.Login", "User", user.Id, userId: user.Id, userName: user.UserName);
        await context.SaveChangesAsync(ct);

        return new AuthSession(ToCurrentUser(user, appUser.Roles), tokens.Value);
    }

    public async Task<Result<CurrentUserDto>> GetCurrentAsync(CancellationToken ct = default)
    {
        var user = await FindCurrentAsync(ct);
        if (user is null)
        {
            return Error.Unauthorized("Invalid_Token", "The session is no longer valid.");
        }

        return ToCurrentUser(user, await userManager.GetRolesAsync(user));
    }

    public async Task LogoutAsync(Guid sessionId, CancellationToken ct = default)
    {
        var removed = await context.RefreshTokens.Where(token => token.Id == sessionId).ExecuteDeleteAsync(ct);
        if (removed > 0 && currentUser.Id is not null)
        {
            audit.Add("Auth.Logout", "User", currentUser.Id);
            await context.SaveChangesAsync(ct);
        }
    }

    public async Task ForgotPasswordAsync(string emailAddress, CancellationToken ct = default)
    {
        var normalizedEmail = userManager.NormalizeEmail(emailAddress.Trim());
        var user = await userManager.Users.FirstOrDefaultAsync(
            candidate => candidate.NormalizedEmail == normalizedEmail && !candidate.IsDeleted && candidate.IsActive,
            ct);

        if (user is null)
        {
            return;
        }

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var resetUrl = $"{FrontendUrl}/reset-password?uid={Uri.EscapeDataString(user.Id)}&token={Uri.EscapeDataString(token)}";
        var (subject, body) = EmailTemplates.PasswordReset(user.FullName, resetUrl);

        await TrySendAsync(user.Email!, subject, body, ct);

        audit.Add("Auth.PasswordResetRequested", "User", user.Id, userId: user.Id, userName: user.UserName);
        await context.SaveChangesAsync(ct);
    }

    public async Task<Result<Success>> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct = default)
    {
        var invalidLink = Error.Validation("Reset_Token_Invalid", "The reset link is invalid or has expired. Request a new one.");

        var user = await userManager.Users.FirstOrDefaultAsync(
            candidate => candidate.Id == request.UserId && !candidate.IsDeleted && candidate.IsActive,
            ct);

        if (user is null)
        {
            return invalidLink;
        }

        var policyErrors = await passwordPolicy.ValidateAsync(user, request.NewPassword, ct);
        if (policyErrors.Count > 0)
        {
            return policyErrors;
        }

        var result = await userManager.ResetPasswordAsync(user, request.Token, request.NewPassword);
        if (!result.Succeeded)
        {
            return result.Errors.Any(error => error.Code == nameof(IdentityErrorDescriber.InvalidToken))
                ? invalidLink
                : ToErrors(result.Errors);
        }

        await CompletePasswordChangeAsync(user, keepSessionId: null, "Auth.PasswordReset", ct);
        return Result.Success;
    }

    public async Task<Result<Success>> ChangePasswordAsync(ChangePasswordRequest request, CancellationToken ct = default)
    {
        var user = await FindCurrentAsync(ct);
        if (user is null)
        {
            return Error.Unauthorized("Invalid_Token", "The session is no longer valid.");
        }

        if (!await userManager.CheckPasswordAsync(user, request.CurrentPassword))
        {
            return Error.Validation("Current_Password_Incorrect", "The current password is incorrect.");
        }

        var policyErrors = await passwordPolicy.ValidateAsync(user, request.NewPassword, ct);
        if (policyErrors.Count > 0)
        {
            return policyErrors;
        }

        var result = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
        {
            return ToErrors(result.Errors);
        }

        // Other devices are signed out; the session that made the change stays.
        await CompletePasswordChangeAsync(user, currentUser.SessionId, "Auth.PasswordChanged", ct);
        return Result.Success;
    }

    public async Task<Result<CurrentUserDto>> UpdatePreferencesAsync(PreferencesRequest request, CancellationToken ct = default)
    {
        var user = await FindCurrentAsync(ct);
        if (user is null)
        {
            return Error.Unauthorized("Invalid_Token", "The session is no longer valid.");
        }

        user.Language = request.Language ?? user.Language;
        user.Theme = request.Theme ?? user.Theme;

        if (request.IsUnavailable is { } unavailable && unavailable != user.IsUnavailable)
        {
            user.IsUnavailable = unavailable;
            audit.Add("User.AvailabilityChanged", "User", user.Id, unavailable ? "Marked unavailable" : "Marked available");
        }

        await userManager.UpdateAsync(user);
        await context.SaveChangesAsync(ct);

        return ToCurrentUser(user, await userManager.GetRolesAsync(user));
    }

    private async Task CompletePasswordChangeAsync(AppUser user, Guid? keepSessionId, string auditAction, CancellationToken ct)
    {
        user.MustChangePassword = false;
        user.TempPasswordExpiresUtc = null;
        user.AccessFailedCount = 0;
        user.LockoutEnd = null;
        await userManager.UpdateAsync(user);

        passwordPolicy.Record(user);
        audit.Add(auditAction, "User", user.Id, userId: user.Id, userName: user.UserName);
        await context.SaveChangesAsync(ct);

        await context.RefreshTokens
            .Where(token => token.UserId == user.Id && (keepSessionId == null || token.Id != keepSessionId))
            .ExecuteDeleteAsync(ct);

        var (subject, body) = EmailTemplates.PasswordChanged(user.FullName);
        await TrySendAsync(user.Email!, subject, body, ct);
    }

    private async Task RecordFailedLoginAsync(AppUser? user, string identifier, string reason, CancellationToken ct)
    {
        audit.Add("Auth.LoginFailed", "User", user?.Id, reason, userId: user?.Id, userName: user?.UserName ?? identifier);
        await context.SaveChangesAsync(ct);
    }

    private async Task TrySendAsync(string to, string subject, string body, CancellationToken ct)
    {
        try
        {
            await email.SendEmailAsync(to, subject, body, isBodyHtml: true, ct);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not send the email '{Subject}'.", subject);
        }
    }

    private Task<AppUser?> FindCurrentAsync(CancellationToken ct)
    {
        var id = currentUser.Id;
        return userManager.Users.FirstOrDefaultAsync(user => user.Id == id && !user.IsDeleted && user.IsActive, ct);
    }

    private string FrontendUrl => appOptions.Value.FrontendUrl.TrimEnd('/');

    private static CurrentUserDto ToCurrentUser(AppUser user, IList<string> roles)
    {
        var role = roles.FirstOrDefault() ?? string.Empty;

        return new CurrentUserDto(
            user.Id,
            user.FullName,
            user.Email ?? string.Empty,
            user.UserName ?? string.Empty,
            role,
            Permissions.GetForRole(role),
            user.MustChangePassword,
            user.Language,
            user.Theme,
            user.IsUnavailable,
            user.CreatedUtc,
            user.LastLoginUtc);
    }

    private static List<Error> ToErrors(IEnumerable<IdentityError> identityErrors) =>
        identityErrors
            .Select(error => Error.Validation(
                string.IsNullOrWhiteSpace(error.Code) ? "Identity_Error" : error.Code,
                string.IsNullOrWhiteSpace(error.Description) ? "Identity operation failed." : error.Description))
            .ToList();
}
