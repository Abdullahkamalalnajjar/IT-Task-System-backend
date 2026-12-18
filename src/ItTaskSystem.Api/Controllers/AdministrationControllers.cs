using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ItTaskSystem.Application.Common.Interfaces;
using ItTaskSystem.Application.Common.Models.Operations;
using ItTaskSystem.Application.Common.Models.Work;
using ItTaskSystem.Application.Common.Security;
using ItTaskSystem.Domain.Common.Results;
using ItTaskSystem.Domain.Work;

namespace ItTaskSystem.Api.Controllers;

[Route("api/lookups")]
[Authorize]
public sealed class LookupsController(ILookupService lookups, IAvailabilityService availability, IUser currentUser) : ApiController
{
    // Inactive values are only shown to the people who maintain the lists.
    private bool ShowInactive(bool requested) => requested && currentUser.IsManager;

    [HttpGet("task-types")]
    public async Task<IActionResult> TaskTypes([FromQuery] bool includeInactive, CancellationToken cancellationToken) =>
        Success(await lookups.GetTaskTypesAsync(ShowInactive(includeInactive), cancellationToken));

    [HttpGet("locations")]
    public async Task<IActionResult> Locations([FromQuery] bool includeInactive, CancellationToken cancellationToken) =>
        Success(await lookups.GetLocationsAsync(ShowInactive(includeInactive), cancellationToken));

    [HttpGet("assignment-sources")]
    public async Task<IActionResult> AssignmentSources([FromQuery] bool includeInactive, CancellationToken cancellationToken) =>
        Success(await lookups.GetAssignmentSourcesAsync(ShowInactive(includeInactive), cancellationToken));

    [HttpGet("priorities")]
    public IActionResult Priorities() => Success(Enum.GetNames<WorkPriority>().Reverse().ToArray());

    [HttpGet("statuses")]
    public IActionResult Statuses() => Success(Enum.GetNames<WorkStatus>());

    /// <summary>People who can be given work, with their live availability; the available come first.</summary>
    [HttpGet("assignees")]
    public async Task<IActionResult> Assignees(CancellationToken cancellationToken) =>
        Success(await availability.GetAssigneesAsync(cancellationToken));

    [HttpPost("task-types")]
    [Authorize(Policy = Permissions.SettingsManage)]
    public Task<IActionResult> CreateTaskType([FromBody] SaveLookupRequest request, CancellationToken cancellationToken) =>
        Create(LookupKind.TaskType, request, null, cancellationToken);

    [HttpPut("task-types/{id:int}")]
    [Authorize(Policy = Permissions.SettingsManage)]
    public Task<IActionResult> UpdateTaskType(int id, [FromBody] SaveLookupRequest request, CancellationToken cancellationToken) =>
        Update(LookupKind.TaskType, id, request, cancellationToken);

    [HttpPost("assignment-sources")]
    [Authorize(Policy = Permissions.SettingsManage)]
    public Task<IActionResult> CreateSource([FromBody] SaveLookupRequest request, CancellationToken cancellationToken) =>
        Create(LookupKind.AssignmentSource, request, null, cancellationToken);

    [HttpPut("assignment-sources/{id:int}")]
    [Authorize(Policy = Permissions.SettingsManage)]
    public Task<IActionResult> UpdateSource(int id, [FromBody] SaveLookupRequest request, CancellationToken cancellationToken) =>
        Update(LookupKind.AssignmentSource, id, request, cancellationToken);

    [HttpPost("locations")]
    [Authorize(Policy = Permissions.SettingsManage)]
    public Task<IActionResult> CreateLocation([FromBody] SaveLookupRequest request, CancellationToken cancellationToken) =>
        Create(LookupKind.Location, request, null, cancellationToken);

    [HttpPut("locations/{id:int}")]
    [Authorize(Policy = Permissions.SettingsManage)]
    public Task<IActionResult> UpdateLocation(int id, [FromBody] SaveLookupRequest request, CancellationToken cancellationToken) =>
        Update(LookupKind.Location, id, request, cancellationToken);

    [HttpPost("locations/{locationId:int}/areas")]
    [Authorize(Policy = Permissions.SettingsManage)]
    public Task<IActionResult> CreateArea(int locationId, [FromBody] SaveLookupRequest request, CancellationToken cancellationToken) =>
        Create(LookupKind.Area, request, locationId, cancellationToken);

    [HttpPut("areas/{id:int}")]
    [Authorize(Policy = Permissions.SettingsManage)]
    public Task<IActionResult> UpdateArea(int id, [FromBody] SaveLookupRequest request, CancellationToken cancellationToken) =>
        Update(LookupKind.Area, id, request, cancellationToken);

    private async Task<IActionResult> Create(LookupKind kind, SaveLookupRequest request, int? parentId, CancellationToken cancellationToken) =>
        Respond(await lookups.CreateAsync(kind, request, parentId, cancellationToken), StatusCodes.Status201Created);

    private async Task<IActionResult> Update(LookupKind kind, int id, SaveLookupRequest request, CancellationToken cancellationToken) =>
        Respond(await lookups.UpdateAsync(kind, id, request, cancellationToken));
}

[Route("api/settings")]
[Authorize]
public sealed class SettingsController(ISystemSettings settings) : ApiController
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        Success(await settings.GetAsync(cancellationToken));

    [HttpPut]
    [Authorize(Policy = Permissions.SettingsManage)]
    public async Task<IActionResult> Update([FromBody] SystemSettingsDto request, CancellationToken cancellationToken) =>
        Success(await settings.UpdateAsync(request, cancellationToken));
}

[Route("api/notifications")]
[Authorize]
public sealed class NotificationsController(INotificationCenter notifications) : ApiController
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] NotificationQuery query, CancellationToken cancellationToken) =>
        Success(await notifications.ListAsync(query, cancellationToken));

    [HttpGet("unread-count")]
    public async Task<IActionResult> UnreadCount(CancellationToken cancellationToken) =>
        Success(await notifications.GetUnreadCountAsync(cancellationToken));

    [HttpPost("{id:int}/read")]
    public async Task<IActionResult> MarkRead(int id, CancellationToken cancellationToken)
    {
        await notifications.MarkReadAsync(id, cancellationToken);
        return Success(Result.Success);
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> MarkAllRead(CancellationToken cancellationToken)
    {
        await notifications.MarkReadAsync(null, cancellationToken);
        return Success(Result.Success);
    }
}

/// <summary>Managers read the whole log; everyone else gets only their own entries (enforced in the service).</summary>
[Route("api/audit-logs")]
[Authorize]
public sealed class AuditLogsController(IAuditService audit) : ApiController
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] AuditQuery query, CancellationToken cancellationToken) =>
        Success(await audit.ListAsync(query, cancellationToken));
}
