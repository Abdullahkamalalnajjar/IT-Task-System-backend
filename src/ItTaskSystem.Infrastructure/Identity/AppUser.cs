using Microsoft.AspNetCore.Identity;

namespace ItTaskSystem.Infrastructure.Identity;

public sealed class AppUser : IdentityUser
{
    public string FullName { get; set; } = string.Empty;

    /// <summary>Inactive accounts cannot sign in; their records are kept.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>Set while the account still has a system-generated temporary password.</summary>
    public bool MustChangePassword { get; set; }

    public DateTimeOffset? TempPasswordExpiresUtc { get; set; }

    public DateTime CreatedUtc { get; set; }

    public DateTime? LastLoginUtc { get; set; }

    /// <summary>On leave or otherwise not taking new work.</summary>
    public bool IsUnavailable { get; set; }

    /// <summary>Per-user override of the system-wide cap on open items.</summary>
    public int? MaxActiveTasks { get; set; }

    public string? Language { get; set; }

    public string? Theme { get; set; }

    public bool IsDeleted { get; set; }

    public DateTimeOffset? DeletedAtUtc { get; set; }
}
