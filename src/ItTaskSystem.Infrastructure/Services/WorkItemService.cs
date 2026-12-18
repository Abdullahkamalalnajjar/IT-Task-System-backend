using Microsoft.EntityFrameworkCore;
using ItTaskSystem.Application.Common.Interfaces;
using ItTaskSystem.Application.Common.Models;
using ItTaskSystem.Application.Common.Models.Work;
using ItTaskSystem.Domain.Common.Results;
using ItTaskSystem.Domain.Operations;
using ItTaskSystem.Domain.Work;
using ItTaskSystem.Infrastructure.Data;

namespace ItTaskSystem.Infrastructure.Services;

public sealed class WorkItemService(
    AppDbContext context,
    WorkItemQueries queries,
    IUser currentUser,
    IAvailabilityService availability,
    ISystemSettings settings,
    IUserDirectory directory,
    INotificationCenter notifications,
    IAuditService audit,
    IBusinessClock clock) : IWorkItemService
{
    private static readonly Error NotFound = Error.NotFound("WorkItem_Not_Found", "The task or ticket was not found.");

    public async Task<PagedResult<WorkItemDto>> ListAsync(WorkItemQuery query, CancellationToken ct = default)
    {
        var items = await queries.FilterAsync(queries.Visible(query.Kind), query, ct);
        var total = await items.CountAsync(ct);
        var page = WorkItemQueries.Sort(items, query.Sort).Skip(query.Skip).Take(query.SafePageSize);

        return new PagedResult<WorkItemDto>(await queries.ToDtosAsync<WorkItemDto>(page, ct), total, query.SafePage, query.SafePageSize);
    }

    public async Task<Result<WorkItemDetailDto>> GetAsync(WorkItemKind kind, int id, CancellationToken ct = default)
    {
        var detail = (await queries.ToDtosAsync<WorkItemDetailDto>(queries.Visible(kind).Where(item => item.Id == id), ct)).FirstOrDefault();
        if (detail is null)
        {
            return NotFound;
        }

        var extra = await context.WorkItems
            .AsNoTracking()
            .Where(item => item.Id == id)
            .Select(item => new { item.Description, item.OverrideReason })
            .FirstAsync(ct);

        detail.Description = extra.Description;
        detail.OverrideReason = extra.OverrideReason;

        var history = await context.WorkItemHistory
            .AsNoTracking()
            .Where(entry => entry.WorkItemId == id)
            .OrderByDescending(entry => entry.ChangedAtUtc)
            .ThenByDescending(entry => entry.Id)
            .ToListAsync(ct);

        var attachments = await context.Attachments
            .AsNoTracking()
            .Where(file => file.WorkItemId == id)
            .OrderBy(file => file.Id)
            .ToListAsync(ct);

        // Assignment history stores user ids; resolve them (and the actors) to names for display.
        var people = await directory.GetBriefsAsync(
            history.Select(entry => entry.ChangedById)
                .Concat(history.Where(entry => entry.Field == HistoryField.Assignment).SelectMany(entry => new[] { entry.OldValue, entry.NewValue }))
                .Concat(attachments.Select(file => file.UploadedById)),
            ct);

        string? NameOf(string? userId) => userId is not null && people.TryGetValue(userId, out var person) ? person.FullName : null;

        detail.History = history
            .Select(entry => new HistoryDto(
                entry.Id,
                entry.Field,
                entry.Field == HistoryField.Assignment ? NameOf(entry.OldValue) : entry.OldValue,
                entry.Field == HistoryField.Assignment ? NameOf(entry.NewValue) : entry.NewValue,
                entry.Note,
                NameOf(entry.ChangedById),
                entry.ChangedAtUtc))
            .ToList();

        detail.Attachments = attachments
            .Select(file => new AttachmentDto(file.Id, file.FileName, file.ContentType, file.SizeBytes, NameOf(file.UploadedById), file.CreatedUtc))
            .ToList();

        if (kind == WorkItemKind.Ticket)
        {
            detail.LinkedTasks = await queries.ToDtosAsync<WorkItemDto>(
                context.WorkItems.Where(item => item is TaskItem && ((TaskItem)item).TicketId == id).OrderBy(item => item.Id),
                ct);
        }
        else if (detail.TicketId is { } ticketId)
        {
            detail.Ticket = await context.Tickets
                .AsNoTracking()
                .Where(ticket => ticket.Id == ticketId)
                .Select(ticket => new WorkItemLinkDto(ticket.Id, ticket.Reference, ticket.Name))
                .FirstOrDefaultAsync(ct);
        }

        var isMine = detail.AssignedToId == currentUser.Id;
        var isCompleted = detail.Status == WorkStatus.Completed;

        detail.CanReassign = currentUser.IsManager;
        detail.CanEdit = currentUser.IsManager || (isMine && !isCompleted);
        detail.CanChangeStatus = currentUser.IsManager || (isMine && !isCompleted);
        detail.CanDelete = currentUser.IsManager && !isCompleted;

        return detail;
    }

    public async Task<Result<WorkItemDetailDto>> CreateAsync(WorkItemKind kind, SaveWorkItemRequest request, CancellationToken ct = default)
    {
        if (!currentUser.IsManager)
        {
            if (!(await settings.GetAsync(ct)).EmployeesCanCreate)
            {
                return Error.Forbidden("Create_Not_Allowed", "Only managers can create tasks and tickets.");
            }

            // Employees record work for themselves; distributing work is a manager's job.
            if (!string.IsNullOrEmpty(request.AssignedToId) && request.AssignedToId != currentUser.Id)
            {
                return Error.Forbidden("Assign_Not_Allowed", "You can only assign work to yourself.");
            }

            request.AssignedToId = currentUser.Id;
            request.OverrideReason = null;
        }

        var errors = await ValidateReferencesAsync(kind, request, ct);
        if (errors.Count > 0)
        {
            return errors;
        }

        // The capacity check, the insert and its history are stored together or not at all.
        await using var transaction = await context.Database.BeginTransactionAsync(ct);

        if (!string.IsNullOrEmpty(request.AssignedToId) && request.Status != WorkStatus.Completed)
        {
            var assignError = await CheckAssigneeAsync(request.AssignedToId, request.OverrideReason, ct);
            if (assignError is { } error)
            {
                return error;
            }
        }

        var now = clock.UtcNow;
        WorkItem item = kind == WorkItemKind.Ticket
            ? new Ticket()
            : new TaskItem { TicketId = request.TicketId };

        item.Name = request.Name.Trim();
        item.Description = Clean(request.Description);
        item.TaskTypeId = request.TaskTypeId;
        item.LocationId = request.LocationId;
        item.LocationAreaId = request.LocationAreaId;
        item.Date = request.Date == default ? clock.Today : request.Date;
        item.DueDate = request.DueDate;
        item.Status = request.Status;
        item.Priority = request.Priority;
        item.AssignedToId = Clean(request.AssignedToId);
        item.AssignedAtUtc = item.AssignedToId is null ? null : now;
        item.AssignmentSourceId = request.AssignmentSourceId;
        item.AssignmentSourceDetail = Clean(request.AssignmentSourceDetail);
        item.OverrideReason = currentUser.IsManager ? Clean(request.OverrideReason) : null;
        item.StartedAtUtc = request.Status == WorkStatus.Pending ? null : now;
        item.CompletedAtUtc = request.Status == WorkStatus.Completed ? now : null;

        context.WorkItems.Add(item);
        await context.SaveChangesAsync(ct);

        // The reference embeds the generated id, so it can only be set after the first save.
        item.Reference = $"{(kind == WorkItemKind.Ticket ? "TKT" : "TSK")}-{item.Id:D6}";
        AddHistory(item, HistoryField.Created, null, item.Status.ToString(), null);

        if (item.AssignedToId is not null)
        {
            AddHistory(item, HistoryField.Assignment, null, item.AssignedToId, item.OverrideReason);
            NotifyAssignee(item);
        }

        audit.Add($"{kind}.Created", kind.ToString(), item.Id.ToString(), Describe(item));
        if (item.OverrideReason is not null)
        {
            audit.Add($"{kind}.CapacityOverride", kind.ToString(), item.Id.ToString(), $"{item.Reference}: {item.OverrideReason}");
        }

        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return await GetAsync(kind, item.Id, ct);
    }

    public async Task<Result<WorkItemDetailDto>> UpdateAsync(WorkItemKind kind, int id, SaveWorkItemRequest request, CancellationToken ct = default)
    {
        var item = await FindTrackedAsync(kind, id, ct);
        if (item is null)
        {
            return NotFound;
        }

        var newAssigneeId = Clean(request.AssignedToId);

        if (!currentUser.IsManager)
        {
            if (item.AssignedToId != currentUser.Id)
            {
                return Error.Forbidden("Edit_Not_Allowed", "You can only edit work assigned to you.");
            }

            if (item.Status == WorkStatus.Completed)
            {
                return Error.Forbidden("Edit_Completed_Not_Allowed", "Completed work can only be changed by a manager.");
            }

            // Assignment data is the manager's: who it is for, where it came from, which ticket it belongs to.
            var changesAssignment =
                newAssigneeId != item.AssignedToId ||
                request.AssignmentSourceId != item.AssignmentSourceId ||
                Clean(request.AssignmentSourceDetail) != item.AssignmentSourceDetail ||
                (item is TaskItem ownTask && request.TicketId != ownTask.TicketId);

            if (changesAssignment)
            {
                return Error.Forbidden("Assign_Not_Allowed", "Only a manager can change the assignment details.");
            }
        }

        var errors = await ValidateReferencesAsync(kind, request, ct, item);
        if (errors.Count > 0)
        {
            return errors;
        }

        await using var transaction = await context.Database.BeginTransactionAsync(ct);

        var assigneeChanged = newAssigneeId != item.AssignedToId;
        if (assigneeChanged && newAssigneeId is not null && request.Status != WorkStatus.Completed)
        {
            var assignError = await CheckAssigneeAsync(newAssigneeId, request.OverrideReason, ct);
            if (assignError is { } error)
            {
                return error;
            }
        }

        var edits = new List<string>();
        void Track(string label, object? before, object? after)
        {
            if (!Equals(before, after))
            {
                edits.Add(label);
            }
        }

        Track("name", item.Name, request.Name.Trim());
        Track("description", item.Description, Clean(request.Description));
        Track("type", item.TaskTypeId, request.TaskTypeId);
        Track("location", (item.LocationId, item.LocationAreaId), (request.LocationId, request.LocationAreaId));
        Track("date", item.Date, request.Date);
        Track("source", (item.AssignmentSourceId, item.AssignmentSourceDetail), (request.AssignmentSourceId, Clean(request.AssignmentSourceDetail)));

        item.Name = request.Name.Trim();
        item.Description = Clean(request.Description);
        item.TaskTypeId = request.TaskTypeId;
        item.LocationId = request.LocationId;
        item.LocationAreaId = request.LocationAreaId;
        item.Date = request.Date == default ? item.Date : request.Date;
        item.AssignmentSourceId = request.AssignmentSourceId;
        item.AssignmentSourceDetail = Clean(request.AssignmentSourceDetail);

        if (item is TaskItem task && task.TicketId != request.TicketId)
        {
            edits.Add("ticket");
            task.TicketId = request.TicketId;
        }

        if (item.DueDate != request.DueDate)
        {
            AddHistory(item, HistoryField.DueDate, item.DueDate?.ToString("yyyy-MM-dd"), request.DueDate?.ToString("yyyy-MM-dd"), null);
            item.DueDate = request.DueDate;
        }

        if (item.Priority != request.Priority)
        {
            AddHistory(item, HistoryField.Priority, item.Priority.ToString(), request.Priority.ToString(), null);
            item.Priority = request.Priority;
        }

        if (assigneeChanged)
        {
            // The previous assignee stays on record in the history.
            var reason = currentUser.IsManager ? Clean(request.OverrideReason) : null;
            AddHistory(item, HistoryField.Assignment, item.AssignedToId, newAssigneeId, reason);
            item.AssignedToId = newAssigneeId;
            item.AssignedAtUtc = newAssigneeId is null ? null : clock.UtcNow;
            item.OverrideReason = reason;

            audit.Add($"{kind}.Reassigned", kind.ToString(), item.Id.ToString(), item.Reference);
            if (reason is not null)
            {
                audit.Add($"{kind}.CapacityOverride", kind.ToString(), item.Id.ToString(), $"{item.Reference}: {reason}");
            }

            NotifyAssignee(item);
        }

        if (edits.Count > 0)
        {
            AddHistory(item, HistoryField.Edited, null, string.Join(", ", edits), null);
        }

        if (item.Status != request.Status)
        {
            var statusError = ApplyStatus(item, request.Status, null);
            if (statusError is { } error)
            {
                return error;
            }
        }

        audit.Add($"{kind}.Updated", kind.ToString(), item.Id.ToString(), Describe(item));
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return await GetAsync(kind, id, ct);
    }

    public async Task<Result<WorkItemDetailDto>> ChangeStatusAsync(WorkItemKind kind, int id, ChangeStatusRequest request, CancellationToken ct = default)
    {
        var item = await FindTrackedAsync(kind, id, ct);
        if (item is null)
        {
            return NotFound;
        }

        if (!currentUser.IsManager && item.AssignedToId != currentUser.Id)
        {
            return Error.Forbidden("Status_Not_Allowed", "You can only update the status of work assigned to you.");
        }

        if (item.Status != request.Status)
        {
            var statusError = ApplyStatus(item, request.Status, Clean(request.Note));
            if (statusError is { } error)
            {
                return error;
            }

            audit.Add($"{kind}.StatusChanged", kind.ToString(), item.Id.ToString(), $"{item.Reference}: {item.Status}");
            await context.SaveChangesAsync(ct);
        }

        return await GetAsync(kind, id, ct);
    }

    public async Task<Result<Deleted>> DeleteAsync(WorkItemKind kind, int id, CancellationToken ct = default)
    {
        var item = await FindTrackedAsync(kind, id, ct);
        if (item is null)
        {
            return NotFound;
        }

        if (item.Status == WorkStatus.Completed)
        {
            // Finished work has to stay in the historical reports.
            return Error.Conflict("Completed_Cannot_Be_Deleted", "Completed work is kept for reporting and cannot be deleted.");
        }

        item.IsDeleted = true;
        item.DeletedAtUtc = clock.UtcNow;
        item.DeletedBy = currentUser.Id;
        AddHistory(item, HistoryField.Deleted, null, null, null);

        if (item is Ticket)
        {
            // Tasks raised from the ticket survive on their own.
            await context.Tasks.Where(task => task.TicketId == id).ExecuteUpdateAsync(update => update.SetProperty(task => task.TicketId, (int?)null), ct);
        }

        audit.Add($"{kind}.Deleted", kind.ToString(), item.Id.ToString(), Describe(item));
        await context.SaveChangesAsync(ct);

        return Result.Deleted;
    }

    /// <summary>A work item counts as completed only through this explicit transition.</summary>
    private Error? ApplyStatus(WorkItem item, WorkStatus next, string? note)
    {
        if (item.Status == WorkStatus.Completed && !currentUser.IsManager)
        {
            return Error.Forbidden("Reopen_Not_Allowed", "Only a manager can reopen completed work.");
        }

        var previous = item.Status;
        var now = clock.UtcNow;
        item.Status = next;

        switch (next)
        {
            case WorkStatus.Pending:
                item.StartedAtUtc = null;
                item.CompletedAtUtc = null;
                break;
            case WorkStatus.InProgress:
                item.StartedAtUtc ??= now;
                item.CompletedAtUtc = null;
                break;
            case WorkStatus.Completed:
                item.StartedAtUtc ??= now;
                item.CompletedAtUtc = now;
                break;
        }

        AddHistory(item, HistoryField.Status, previous.ToString(), next.ToString(), note);

        // Tell the people involved, except whoever made the change.
        foreach (var recipient in new[] { item.CreatedBy, item.AssignedToId }.Where(id => id is not null && id != currentUser.Id).Distinct())
        {
            notifications.Add(recipient!, NotificationTypes.StatusChanged, item, next.ToString(), currentUser.UserName);
        }

        return null;
    }

    private void NotifyAssignee(WorkItem item)
    {
        if (item.AssignedToId is not null && item.AssignedToId != currentUser.Id)
        {
            notifications.Add(item.AssignedToId, NotificationTypes.Assigned, item, item.Priority.ToString(), currentUser.UserName);
        }
    }

    private void AddHistory(WorkItem item, HistoryField field, string? oldValue, string? newValue, string? note) =>
        item.History.Add(new WorkItemHistory
        {
            Field = field,
            OldValue = oldValue,
            NewValue = newValue,
            Note = note,
            ChangedById = currentUser.Id,
            ChangedAtUtc = clock.UtcNow
        });

    /// <summary>
    /// Being busy never blocks an assignment. A person at capacity or unavailable can still be given work,
    /// but only by a manager who states why; the reason is kept on the item and in the audit log.
    /// </summary>
    private async Task<Error?> CheckAssigneeAsync(string assigneeId, string? overrideReason, CancellationToken ct)
    {
        var assignee = await availability.GetAsync(assigneeId, ct);
        if (assignee is null)
        {
            return Error.Validation("Assignee_Invalid", "Work can only be assigned to an active user.");
        }

        if (!currentUser.IsManager || !string.IsNullOrWhiteSpace(overrideReason))
        {
            return null;
        }

        return assignee.Availability switch
        {
            Availability.AtCapacity => Error.Conflict(
                "Assignee_At_Capacity",
                $"{assignee.FullName} already has {assignee.ActiveCount} of {assignee.MaxActive} open items. Give a reason to assign anyway."),
            Availability.Unavailable => Error.Conflict(
                "Assignee_Unavailable",
                $"{assignee.FullName} is marked unavailable. Give a reason to assign anyway."),
            _ => null
        };
    }

    private async Task<List<Error>> ValidateReferencesAsync(WorkItemKind kind, SaveWorkItemRequest request, CancellationToken ct, WorkItem? existing = null)
    {
        var errors = new List<Error>();

        // An inactive lookup value stays valid on an item that already uses it.
        if (!await context.TaskTypes.AnyAsync(type => type.Id == request.TaskTypeId && (type.IsActive || (existing != null && existing.TaskTypeId == type.Id)), ct))
        {
            errors.Add(Error.Validation("Type_Invalid", "Choose a valid type."));
        }

        if (!await context.Locations.AnyAsync(location => location.Id == request.LocationId && (location.IsActive || (existing != null && existing.LocationId == location.Id)), ct))
        {
            errors.Add(Error.Validation("Location_Invalid", "Choose a valid location."));
        }

        if (request.LocationAreaId is { } areaId &&
            !await context.LocationAreas.AnyAsync(area => area.Id == areaId && area.LocationId == request.LocationId, ct))
        {
            errors.Add(Error.Validation("Area_Invalid", "The area does not belong to the chosen location."));
        }

        if (request.AssignmentSourceId is { } sourceId && !await context.AssignmentSources.AnyAsync(source => source.Id == sourceId, ct))
        {
            errors.Add(Error.Validation("Source_Invalid", "Choose a valid assignment source."));
        }

        if (request.DueDate is { } dueDate && request.Date != default && dueDate < request.Date)
        {
            errors.Add(Error.Validation("DueDate_Before_Date", "The due date cannot be before the date."));
        }

        if (request.TicketId is { } ticketId)
        {
            if (kind == WorkItemKind.Ticket)
            {
                errors.Add(Error.Validation("Ticket_Link_Invalid", "A ticket cannot be linked to another ticket."));
            }
            else if (!await queries.Visible(WorkItemKind.Ticket).AnyAsync(ticket => ticket.Id == ticketId, ct))
            {
                errors.Add(Error.Validation("Ticket_Link_Invalid", "The linked ticket was not found."));
            }
        }

        return errors;
    }

    private Task<WorkItem?> FindTrackedAsync(WorkItemKind kind, int id, CancellationToken ct) =>
        queries.Visible(kind).FirstOrDefaultAsync(item => item.Id == id, ct);

    private static string Describe(WorkItem item) => $"{item.Reference} {item.Name}";

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
