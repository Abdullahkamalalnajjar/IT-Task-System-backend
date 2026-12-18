using ItTaskSystem.Application.Common.Models;
using ItTaskSystem.Application.Common.Models.Reports;
using ItTaskSystem.Application.Common.Models.Work;
using ItTaskSystem.Domain.Common.Results;

namespace ItTaskSystem.Application.Common.Interfaces;

public interface IDashboardService
{
    Task<DashboardSummaryDto> GetSummaryAsync(DateOnly? date, WorkItemQuery filter, CancellationToken ct = default);

    /// <summary>Managers get every active member; employees get only their own card.</summary>
    Task<List<TeamMemberDto>> GetTeamAsync(DateOnly? date, bool includeInactive = false, CancellationToken ct = default);
}

public interface IReportService
{
    Task<ReportDto> GetReportAsync(WorkItemQuery query, CancellationToken ct = default);

    /// <summary>The rows behind <see cref="GetReportAsync"/>, one page at a time.</summary>
    Task<PagedResult<WorkItemDto>> GetItemsAsync(WorkItemQuery query, CancellationToken ct = default);

    /// <param name="format">xlsx or pdf</param>
    Task<Result<ExportFile>> ExportAsync(WorkItemQuery query, string format, string language, CancellationToken ct = default);
}

public interface IEmployeeService
{
    Task<Result<EmployeeProfileDto>> GetProfileAsync(string userId, DateOnly? from, DateOnly? to, CancellationToken ct = default);
}

public interface IBusinessClock
{
    DateTime UtcNow { get; }

    /// <summary>Today's date in the organisation's time zone.</summary>
    DateOnly Today { get; }

    /// <summary>UTC instants bounding the local days [from, to]: start inclusive, end exclusive.</summary>
    (DateTime StartUtc, DateTime EndUtc) ToUtcRange(DateOnly from, DateOnly to);

    DateTime ToLocal(DateTime utc);
}
