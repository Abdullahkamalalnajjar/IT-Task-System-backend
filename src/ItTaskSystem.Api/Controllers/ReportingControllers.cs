using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ItTaskSystem.Application.Common.Interfaces;
using ItTaskSystem.Application.Common.Models.Work;

namespace ItTaskSystem.Api.Controllers;

// Every endpoint here is open to all signed-in users; the services narrow the data to what the caller may
// see (employees: only their own work).

[Route("api/dashboard")]
[Authorize]
public sealed class DashboardController(IDashboardService dashboard) : ApiController
{
    [HttpGet("summary")]
    public async Task<IActionResult> Summary([FromQuery] DateOnly? date, [FromQuery] WorkItemQuery filter, CancellationToken cancellationToken) =>
        Success(await dashboard.GetSummaryAsync(date, filter, cancellationToken));

    [HttpGet("team")]
    public async Task<IActionResult> Team([FromQuery] DateOnly? date, CancellationToken cancellationToken) =>
        Success(await dashboard.GetTeamAsync(date, includeInactive: false, cancellationToken));
}

[Route("api/reports")]
[Authorize]
public sealed class ReportsController(IReportService reports) : ApiController
{
    /// <summary>One day's work, broken down by employee, location, type and priority.</summary>
    [HttpGet("daily")]
    public async Task<IActionResult> Daily([FromQuery] DateOnly? date, [FromQuery] WorkItemQuery query, CancellationToken cancellationToken)
    {
        query.From = query.To = date ?? query.From;
        return Success(await reports.GetReportAsync(query, cancellationToken));
    }

    [HttpGet("by-location")]
    public async Task<IActionResult> ByLocation([FromQuery] WorkItemQuery query, CancellationToken cancellationToken) =>
        Success(await reports.GetReportAsync(query, cancellationToken));

    [HttpGet("by-employee")]
    public async Task<IActionResult> ByEmployee([FromQuery] WorkItemQuery query, CancellationToken cancellationToken) =>
        Success(await reports.GetReportAsync(query, cancellationToken));

    [HttpGet("items")]
    public async Task<IActionResult> Items([FromQuery] WorkItemQuery query, CancellationToken cancellationToken) =>
        Success(await reports.GetItemsAsync(query, cancellationToken));

    [HttpGet("export")]
    public async Task<IActionResult> Export(
        [FromQuery] WorkItemQuery query,
        [FromQuery] string format = "xlsx",
        [FromQuery] string lang = "en",
        CancellationToken cancellationToken = default)
    {
        var result = await reports.ExportAsync(query, format, lang, cancellationToken);
        return result.IsError
            ? Problem(result.Errors)
            : File(result.Value.Content, result.Value.ContentType, result.Value.FileName);
    }
}

[Route("api/employees")]
[Authorize]
public sealed class EmployeesController(
    IDashboardService dashboard,
    IEmployeeService employees,
    IWorkItemService workItems,
    IUser currentUser) : ApiController
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] DateOnly? date, CancellationToken cancellationToken) =>
        Success(await dashboard.GetTeamAsync(date, includeInactive: true, cancellationToken));

    [HttpGet("{id}")]
    public async Task<IActionResult> Profile(string id, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken cancellationToken) =>
        Respond(await employees.GetProfileAsync(id, from, to, cancellationToken));

    /// <summary>The work assigned to one person, newest working day first.</summary>
    [HttpGet("{id}/activity")]
    public async Task<IActionResult> Activity(string id, [FromQuery] WorkItemQuery query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsManager && id != currentUser.Id)
        {
            return Forbid();
        }

        query.AssignedToId = id;
        query.Sort ??= "date";
        return Success(await workItems.ListAsync(query, cancellationToken));
    }
}
