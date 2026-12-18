using ItTaskSystem.Application.Common.Models.Work;
using ItTaskSystem.Domain.Work;

namespace ItTaskSystem.Application.Common.Models.Reports;

public class StatusCounts
{
    public int Total { get; set; }
    public int Completed { get; set; }
    public int InProgress { get; set; }
    public int Pending { get; set; }
    public int Overdue { get; set; }
    public int Urgent { get; set; }
}

/// <summary>
/// "Today" cards count items scheduled for the day, so Completed + InProgress + Pending = TotalToday.
/// Overdue, Urgent and Unassigned count open items regardless of day. The remaining figures are
/// separate, explicitly named indicators.
/// </summary>
public sealed class DaySummary
{
    public int TotalToday { get; set; }
    public int Completed { get; set; }
    public int InProgress { get; set; }
    public int Pending { get; set; }
    public int Overdue { get; set; }
    public int Urgent { get; set; }
    public int Unassigned { get; set; }
    public int DueToday { get; set; }
    public int CreatedToday { get; set; }
    public int CompletedToday { get; set; }
}

public sealed record DashboardSummaryDto(DateOnly Date, DaySummary Tasks, DaySummary Tickets);

/// <summary>
/// For the chosen day: Completed = completed that day; InProgress / Pending = currently open;
/// Assigned = Completed + InProgress + Pending; Overdue = open and past due.
/// </summary>
public sealed class TeamMemberDto
{
    public string UserId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public Availability Availability { get; set; }
    public int MaxActive { get; set; }
    public int Assigned { get; set; }
    public int Completed { get; set; }
    public int InProgress { get; set; }
    public int Pending { get; set; }
    public int Overdue { get; set; }
}

public sealed class ReportGroupDto : StatusCounts
{
    public string Key { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? NameAr { get; set; }
}

public sealed class ReportDto
{
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public DateBasis Basis { get; set; }
    public StatusCounts Totals { get; set; } = new();
    public List<ReportGroupDto> ByEmployee { get; set; } = [];
    public List<ReportGroupDto> ByLocation { get; set; } = [];
    public List<ReportGroupDto> ByType { get; set; } = [];
    public List<ReportGroupDto> ByPriority { get; set; } = [];
}

public sealed record DayCountsDto(DateOnly Date, int Total, int Completed, int InProgress, int Pending);

public sealed class EmployeeProfileDto
{
    public TeamMemberDto Member { get; set; } = new();
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public StatusCounts Summary { get; set; } = new();
    public int Tasks { get; set; }
    public int Tickets { get; set; }
    public double CompletionRate { get; set; }
    public double? AverageCompletionHours { get; set; }
    public List<DayCountsDto> Days { get; set; } = [];
}

public sealed record ExportFile(byte[] Content, string ContentType, string FileName);
