using System.ComponentModel.DataAnnotations;

namespace ItTaskSystem.Application.Common.Models.Work;

public record LookupDto(int Id, string Name, string? NameAr, bool IsActive, int SortOrder);

public sealed record LocationDto(int Id, string Name, string? NameAr, bool IsActive, int SortOrder, List<LookupDto> Areas)
    : LookupDto(Id, Name, NameAr, IsActive, SortOrder);

public sealed class SaveLookupRequest
{
    [Required]
    [MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(100)]
    public string? NameAr { get; set; }

    public bool IsActive { get; set; } = true;

    public int SortOrder { get; set; }
}

public sealed class SystemSettingsDto
{
    /// <summary>Default cap on a person's open (pending + in progress) items; can be overridden per user.</summary>
    [Range(1, 100)]
    public int MaxActiveTasks { get; set; } = 5;

    /// <summary>Whether employees may create tasks and tickets for themselves.</summary>
    public bool EmployeesCanCreate { get; set; } = true;

    /// <summary>How many previous passwords may not be reused.</summary>
    [Range(0, 24)]
    public int PasswordHistoryCount { get; set; } = 5;

    /// <summary>Lifetime of a temporary password, in hours.</summary>
    [Range(1, 720)]
    public int TempPasswordHours { get; set; } = 72;
}
