using System.ComponentModel.DataAnnotations;

namespace ItTaskSystem.Application.Common.Models.Identity;

public sealed class LoginRequest
{
    /// <summary>Username or email.</summary>
    [Required]
    [MaxLength(256)]
    public string Identifier { get; set; } = string.Empty;

    [Required]
    [MaxLength(256)]
    public string Password { get; set; } = string.Empty;
}

public sealed class ForgotPasswordRequest
{
    [Required]
    [EmailAddress]
    [MaxLength(256)]
    public string Email { get; set; } = string.Empty;
}

public sealed class ResetPasswordRequest
{
    [Required]
    public string UserId { get; set; } = string.Empty;

    [Required]
    public string Token { get; set; } = string.Empty;

    [Required]
    [MaxLength(256)]
    public string NewPassword { get; set; } = string.Empty;
}

public sealed class ChangePasswordRequest
{
    [Required]
    [MaxLength(256)]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required]
    [MaxLength(256)]
    public string NewPassword { get; set; } = string.Empty;
}

public sealed class PreferencesRequest
{
    [RegularExpression("^(en|ar)$")]
    public string? Language { get; set; }

    [RegularExpression("^(light|dark)$")]
    public string? Theme { get; set; }

    public bool? IsUnavailable { get; set; }
}

public sealed record CurrentUserDto(
    string Id,
    string FullName,
    string Email,
    string UserName,
    string Role,
    IReadOnlyCollection<string> Permissions,
    bool MustChangePassword,
    string? Language,
    string? Theme,
    bool IsUnavailable,
    DateTime CreatedUtc,
    DateTime? LastLoginUtc);

public sealed record AuthSession(CurrentUserDto User, TokenResponse Tokens);
