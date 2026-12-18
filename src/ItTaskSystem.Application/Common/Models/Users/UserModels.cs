using System.ComponentModel.DataAnnotations;
using ItTaskSystem.Application.Common.Models;

namespace ItTaskSystem.Application.Common.Models.Users;

public sealed record UserDto(
    string Id,
    string FullName,
    string Email,
    string UserName,
    string Role,
    bool IsActive,
    bool MustChangePassword,
    bool IsUnavailable,
    int? MaxActiveTasks,
    DateTime CreatedUtc,
    DateTime? LastLoginUtc);

public sealed record UserStatsDto(int Total, int Administrators, int Managers, int Employees, int Active, int Inactive);

public sealed record UserSavedDto(UserDto User, bool EmailSent);

public sealed class UserQuery : PageQuery
{
    public string? Search { get; set; }

    public string? Role { get; set; }

    public bool? IsActive { get; set; }
}

public sealed class SaveUserRequest
{
    [Required]
    [MaxLength(150)]
    public string FullName { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    [MaxLength(256)]
    public string Email { get; set; } = string.Empty;

    [MaxLength(64)]
    public string? UserName { get; set; }

    [Required]
    public string Role { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public bool IsUnavailable { get; set; }

    [Range(1, 100)]
    public int? MaxActiveTasks { get; set; }
}

public sealed class SetUserStatusRequest
{
    public bool IsActive { get; set; }
}

/// <summary>Minimal identity of a user for showing names next to records.</summary>
public sealed record UserBrief(string Id, string FullName, string Role, bool IsActive);
