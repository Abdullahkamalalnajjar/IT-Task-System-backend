using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ItTaskSystem.Application.Common.Interfaces;
using ItTaskSystem.Application.Common.Models.Work;
using ItTaskSystem.Application.Common.Security;
using ItTaskSystem.Domain.Work;
using ItTaskSystem.Infrastructure.Services;

namespace ItTaskSystem.Api.Controllers;

/// <summary>
/// Tasks and tickets expose the same operations. Who may see or change a given item is decided in the
/// service; only deletion is restricted up front.
/// </summary>
[Authorize]
public abstract class WorkItemsController(IWorkItemService workItems, IAttachmentService attachments) : ApiController
{
    protected abstract WorkItemKind Kind { get; }

    protected IWorkItemService WorkItems => workItems;

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] WorkItemQuery query, CancellationToken cancellationToken)
    {
        query.Kind = Kind;
        return Success(await workItems.ListAsync(query, cancellationToken));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id, CancellationToken cancellationToken) =>
        Respond(await workItems.GetAsync(Kind, id, cancellationToken));

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] SaveWorkItemRequest request, CancellationToken cancellationToken) =>
        Respond(await workItems.CreateAsync(Kind, request, cancellationToken), StatusCodes.Status201Created);

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] SaveWorkItemRequest request, CancellationToken cancellationToken) =>
        Respond(await workItems.UpdateAsync(Kind, id, request, cancellationToken));

    [HttpPatch("{id:int}/status")]
    public async Task<IActionResult> ChangeStatus(int id, [FromBody] ChangeStatusRequest request, CancellationToken cancellationToken) =>
        Respond(await workItems.ChangeStatusAsync(Kind, id, request, cancellationToken));

    [HttpDelete("{id:int}")]
    [Authorize(Policy = Permissions.WorkItemsManage)]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken) =>
        Respond(await workItems.DeleteAsync(Kind, id, cancellationToken));

    [HttpPost("{id:int}/attachments")]
    [RequestSizeLimit(AttachmentService.MaxSizeBytes + 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = AttachmentService.MaxSizeBytes + 1024 * 1024)]
    public async Task<IActionResult> Upload(int id, IFormFile file, CancellationToken cancellationToken)
    {
        await using var stream = file.OpenReadStream();
        return Respond(
            await attachments.AddAsync(Kind, id, stream, file.FileName, file.Length, cancellationToken),
            StatusCodes.Status201Created);
    }
}

[Route("api/tasks")]
public sealed class TasksController(IWorkItemService workItems, IAttachmentService attachments)
    : WorkItemsController(workItems, attachments)
{
    protected override WorkItemKind Kind => WorkItemKind.Task;
}

[Route("api/tickets")]
public sealed class TicketsController(IWorkItemService workItems, IAttachmentService attachments)
    : WorkItemsController(workItems, attachments)
{
    protected override WorkItemKind Kind => WorkItemKind.Ticket;

    /// <summary>Raises a task that carries out this ticket; a ticket can have several.</summary>
    [HttpPost("{id:int}/tasks")]
    public async Task<IActionResult> CreateTask(int id, [FromBody] SaveWorkItemRequest request, CancellationToken cancellationToken)
    {
        request.TicketId = id;
        return Respond(await WorkItems.CreateAsync(WorkItemKind.Task, request, cancellationToken), StatusCodes.Status201Created);
    }
}

[Route("api/attachments")]
[Authorize]
public sealed class AttachmentsController(IAttachmentService attachments) : ApiController
{
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Download(int id, CancellationToken cancellationToken)
    {
        var result = await attachments.OpenAsync(id, cancellationToken);
        if (result.IsError)
        {
            return Problem(result.Errors);
        }

        // Always a download, never rendered inline, so an uploaded file cannot run in the app's origin.
        return File(result.Value.Content, result.Value.ContentType, result.Value.FileName);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken) =>
        Respond(await attachments.DeleteAsync(id, cancellationToken));
}
