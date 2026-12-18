using Microsoft.EntityFrameworkCore;
using ItTaskSystem.Application.Common.Interfaces;
using ItTaskSystem.Application.Common.Models.Work;
using ItTaskSystem.Domain.Work;
using ItTaskSystem.Infrastructure.Data;

namespace ItTaskSystem.Infrastructure.Services;

/// <summary>
/// The single place that decides which work items a user may see and how list filters are applied,
/// shared by lists, the dashboard, reports and exports so they can never disagree.
/// </summary>
public sealed class WorkItemQueries(
    AppDbContext context,
    IUser currentUser,
    IBusinessClock clock,
    IUserDirectory directory)
{
    /// <summary>Managers see everything; everyone else sees items assigned to or created by them.</summary>
    public IQueryable<WorkItem> Visible(WorkItemKind? kind = null)
    {
        // Always typed as WorkItem (never context.Tasks / context.Tickets): the shared filters and
        // projections cast to TaskItem, which EF cannot translate over a Ticket-typed source.
        IQueryable<WorkItem> items = kind switch
        {
            WorkItemKind.Task => context.WorkItems.Where(item => item is TaskItem),
            WorkItemKind.Ticket => context.WorkItems.Where(item => item is Ticket),
            _ => context.WorkItems
        };

        if (!currentUser.IsManager)
        {
            var me = currentUser.Id;
            items = items.Where(item => item.AssignedToId == me || item.CreatedBy == me);
        }

        return items;
    }

    public async Task<IQueryable<WorkItem>> FilterAsync(IQueryable<WorkItem> items, WorkItemQuery filter, CancellationToken ct = default)
    {
        var today = clock.Today;

        if (filter.Status is { } status)
        {
            items = items.Where(item => item.Status == status);
        }

        if (filter.Priority is { } priority)
        {
            items = items.Where(item => item.Priority == priority);
        }

        if (filter.TypeId is { } typeId)
        {
            items = items.Where(item => item.TaskTypeId == typeId);
        }

        if (filter.LocationId is { } locationId)
        {
            items = items.Where(item => item.LocationId == locationId);
        }

        if (filter.AreaId is { } areaId)
        {
            items = items.Where(item => item.LocationAreaId == areaId);
        }

        if (!string.IsNullOrWhiteSpace(filter.AssignedToId))
        {
            items = items.Where(item => item.AssignedToId == filter.AssignedToId);
        }

        if (filter.Unassigned == true)
        {
            items = items.Where(item => item.AssignedToId == null);
        }

        if (filter.Open == true)
        {
            items = items.Where(item => item.Status != WorkStatus.Completed);
        }

        if (filter.Overdue == true)
        {
            items = items.Where(item => item.Status != WorkStatus.Completed && item.DueDate < today);
        }

        if (filter.Attention == true)
        {
            items = items.Where(item =>
                item.Status != WorkStatus.Completed &&
                (item.Priority == WorkPriority.Urgent || item.DueDate < today));
        }

        if (filter.TicketId is { } ticketId)
        {
            items = items.Where(item => item is TaskItem && ((TaskItem)item).TicketId == ticketId);
        }

        if (filter.From is not null || filter.To is not null)
        {
            var from = filter.From ?? DateOnly.MinValue;
            var to = filter.To ?? DateOnly.MaxValue;
            var (start, end) = clock.ToUtcRange(from, to);

            items = filter.Basis switch
            {
                DateBasis.Due => items.Where(item => item.DueDate >= from && item.DueDate <= to),
                DateBasis.Created => items.Where(item => item.CreatedUtc >= start && item.CreatedUtc < end),
                DateBasis.Completed => items.Where(item => item.CompletedAtUtc >= start && item.CompletedAtUtc < end),
                DateBasis.Worked => items.Where(item => context.WorkItemHistory.Any(entry =>
                    entry.WorkItemId == item.Id && entry.ChangedAtUtc >= start && entry.ChangedAtUtc < end)),
                _ => items.Where(item => item.Date >= from && item.Date <= to)
            };
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim();
            var matchingUserIds = await directory.FindIdsByNameAsync(term, ct);

            items = items.Where(item =>
                item.Name.Contains(term) ||
                item.Reference.Contains(term) ||
                (item.Description != null && item.Description.Contains(term)) ||
                (item.AssignedToId != null && matchingUserIds.Contains(item.AssignedToId)));
        }

        return items;
    }

    public static IQueryable<WorkItem> Sort(IQueryable<WorkItem> items, string? sort) => sort?.ToLowerInvariant() switch
    {
        "oldest" => items.OrderBy(item => item.CreatedUtc).ThenBy(item => item.Id),
        "date" => items.OrderByDescending(item => item.Date).ThenByDescending(item => item.Priority).ThenByDescending(item => item.Id),
        "due" => items.OrderBy(item => item.DueDate == null).ThenBy(item => item.DueDate).ThenByDescending(item => item.Priority),
        "priority" => items
            .OrderBy(item => item.Status == WorkStatus.Completed)
            .ThenByDescending(item => item.Priority)
            .ThenBy(item => item.DueDate == null)
            .ThenBy(item => item.DueDate)
            .ThenByDescending(item => item.Id),
        _ => items.OrderByDescending(item => item.CreatedUtc).ThenByDescending(item => item.Id)
    };

    public async Task<List<TDto>> ToDtosAsync<TDto>(IQueryable<WorkItem> items, CancellationToken ct = default)
        where TDto : WorkItemDto, new()
    {
        var rows = await items
            .AsNoTracking()
            .Select(item => new TDto
            {
                Id = item.Id,
                Kind = item is Ticket ? WorkItemKind.Ticket : WorkItemKind.Task,
                Reference = item.Reference,
                Name = item.Name,
                TypeId = item.TaskTypeId,
                TypeName = item.TaskType!.Name,
                TypeNameAr = item.TaskType.NameAr,
                LocationId = item.LocationId,
                LocationName = item.Location!.Name,
                LocationNameAr = item.Location.NameAr,
                AreaId = item.LocationAreaId,
                AreaName = item.LocationArea!.Name,
                AreaNameAr = item.LocationArea.NameAr,
                Date = item.Date,
                DueDate = item.DueDate,
                Status = item.Status,
                Priority = item.Priority,
                AssignedToId = item.AssignedToId,
                SourceId = item.AssignmentSourceId,
                SourceName = item.AssignmentSource!.Name,
                SourceNameAr = item.AssignmentSource.NameAr,
                SourceDetail = item.AssignmentSourceDetail,
                TicketId = item is TaskItem ? ((TaskItem)item).TicketId : null,
                CreatedById = item.CreatedBy,
                CreatedUtc = item.CreatedUtc,
                AssignedAtUtc = item.AssignedAtUtc,
                StartedAtUtc = item.StartedAtUtc,
                CompletedAtUtc = item.CompletedAtUtc,
                LastModifiedUtc = item.LastModifiedUtc
            })
            .ToListAsync(ct);

        var today = clock.Today;
        var people = await directory.GetBriefsAsync(rows.SelectMany(row => new[] { row.AssignedToId, row.CreatedById }), ct);

        foreach (var row in rows)
        {
            row.IsOverdue = row.Status != WorkStatus.Completed && row.DueDate < today;
            row.AssignedToName = row.AssignedToId is not null && people.TryGetValue(row.AssignedToId, out var assignee) ? assignee.FullName : null;
            row.CreatedByName = row.CreatedById is not null && people.TryGetValue(row.CreatedById, out var creator) ? creator.FullName : null;
        }

        return rows;
    }
}
