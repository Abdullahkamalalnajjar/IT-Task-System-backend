using Microsoft.EntityFrameworkCore;
using ItTaskSystem.Application.Common.Interfaces;
using ItTaskSystem.Application.Common.Models.Reports;
using ItTaskSystem.Application.Common.Models.Work;
using ItTaskSystem.Domain.Common.Results;
using ItTaskSystem.Domain.Work;
using ItTaskSystem.Infrastructure.Data;

namespace ItTaskSystem.Infrastructure.Services;

public sealed class DashboardService(
    AppDbContext context,
    WorkItemQueries queries,
    IUser currentUser,
    ISystemSettings settings,
    IBusinessClock clock) : IDashboardService, IEmployeeService
{
    public async Task<DashboardSummaryDto> GetSummaryAsync(DateOnly? date, WorkItemQuery filter, CancellationToken ct = default)
    {
        var day = date ?? clock.Today;

        // Only the "which items" filters apply; the day and the statuses are what the cards themselves split by.
        var scope = new WorkItemQuery
        {
            LocationId = filter.LocationId,
            AreaId = filter.AreaId,
            TypeId = filter.TypeId,
            Priority = filter.Priority,
            AssignedToId = filter.AssignedToId
        };

        var tasks = await SummariseAsync(await queries.FilterAsync(queries.Visible(WorkItemKind.Task), scope, ct), day, ct);
        var tickets = await SummariseAsync(await queries.FilterAsync(queries.Visible(WorkItemKind.Ticket), scope, ct), day, ct);

        return new DashboardSummaryDto(day, tasks, tickets);
    }

    public async Task<List<TeamMemberDto>> GetTeamAsync(DateOnly? date, bool includeInactive = false, CancellationToken ct = default)
    {
        var onlyUserId = currentUser.IsManager ? null : currentUser.Id;
        return await LoadMembersAsync(date ?? clock.Today, onlyUserId, includeInactive, ct);
    }

    public async Task<Result<EmployeeProfileDto>> GetProfileAsync(string userId, DateOnly? from, DateOnly? to, CancellationToken ct = default)
    {
        if (!currentUser.IsManager && userId != currentUser.Id)
        {
            return Error.Forbidden("Profile_Not_Allowed", "You can only open your own profile.");
        }

        var member = (await LoadMembersAsync(clock.Today, userId, includeInactive: true, ct)).FirstOrDefault();
        if (member is null)
        {
            return Error.NotFound("User_Not_Found", "The user was not found.");
        }

        var today = clock.Today;
        var rangeTo = to ?? today;
        var rangeFrom = from ?? rangeTo.AddDays(-29);
        if (rangeFrom > rangeTo)
        {
            (rangeFrom, rangeTo) = (rangeTo, rangeFrom);
        }

        // The period looks at the working day each item was scheduled for.
        var items = context.WorkItems.Where(item => item.AssignedToId == userId && item.Date >= rangeFrom && item.Date <= rangeTo);

        var summary = await items
            .GroupBy(item => 1)
            .Select(group => new StatusCounts
            {
                Total = group.Count(),
                Completed = group.Count(item => item.Status == WorkStatus.Completed),
                InProgress = group.Count(item => item.Status == WorkStatus.InProgress),
                Pending = group.Count(item => item.Status == WorkStatus.Pending),
                Overdue = group.Count(item => item.Status != WorkStatus.Completed && item.DueDate < today),
                Urgent = group.Count(item => item.Priority == WorkPriority.Urgent)
            })
            .FirstOrDefaultAsync(ct) ?? new StatusCounts();

        var tickets = await context.Tickets.CountAsync(item => item.AssignedToId == userId && item.Date >= rangeFrom && item.Date <= rangeTo, ct);

        var averageMinutes = await items
            .Where(item => item.CompletedAtUtc != null && item.AssignedAtUtc != null)
            .Select(item => (double?)EF.Functions.DateDiffMinute(item.AssignedAtUtc!.Value, item.CompletedAtUtc!.Value))
            .AverageAsync(ct);

        var days = await items
            .GroupBy(item => item.Date)
            .Select(group => new DayCountsDto(
                group.Key,
                group.Count(),
                group.Count(item => item.Status == WorkStatus.Completed),
                group.Count(item => item.Status == WorkStatus.InProgress),
                group.Count(item => item.Status == WorkStatus.Pending)))
            .ToListAsync(ct);

        return new EmployeeProfileDto
        {
            Member = member,
            From = rangeFrom,
            To = rangeTo,
            Summary = summary,
            Tasks = summary.Total - tickets,
            Tickets = tickets,
            CompletionRate = summary.Total == 0 ? 0 : Math.Round(100.0 * summary.Completed / summary.Total, 1),
            AverageCompletionHours = averageMinutes is { } minutes ? Math.Round(Math.Max(minutes, 0) / 60.0, 1) : null,
            Days = days.OrderByDescending(entry => entry.Date).ToList()
        };
    }

    private async Task<DaySummary> SummariseAsync(IQueryable<WorkItem> items, DateOnly day, CancellationToken ct)
    {
        var today = clock.Today;
        var (start, end) = clock.ToUtcRange(day, day);

        return await items
            .GroupBy(item => 1)
            .Select(group => new DaySummary
            {
                TotalToday = group.Count(item => item.Date == day),
                Completed = group.Count(item => item.Date == day && item.Status == WorkStatus.Completed),
                InProgress = group.Count(item => item.Date == day && item.Status == WorkStatus.InProgress),
                Pending = group.Count(item => item.Date == day && item.Status == WorkStatus.Pending),
                Overdue = group.Count(item => item.Status != WorkStatus.Completed && item.DueDate < today),
                Urgent = group.Count(item => item.Status != WorkStatus.Completed && item.Priority == WorkPriority.Urgent),
                Unassigned = group.Count(item => item.Status != WorkStatus.Completed && item.AssignedToId == null),
                DueToday = group.Count(item => item.DueDate == day),
                CreatedToday = group.Count(item => item.CreatedUtc >= start && item.CreatedUtc < end),
                CompletedToday = group.Count(item => item.CompletedAtUtc >= start && item.CompletedAtUtc < end)
            })
            .FirstOrDefaultAsync(ct) ?? new DaySummary();
    }

    private async Task<List<TeamMemberDto>> LoadMembersAsync(DateOnly day, string? onlyUserId, bool includeInactive, CancellationToken ct)
    {
        var defaultMax = (await settings.GetAsync(ct)).MaxActiveTasks;
        var today = clock.Today;
        var (start, end) = clock.ToUtcRange(day, day);

        var users = await (
            from user in context.Users.AsNoTracking()
            where !user.IsDeleted && (includeInactive || user.IsActive) && (onlyUserId == null || user.Id == onlyUserId)
            join userRole in context.UserRoles on user.Id equals userRole.UserId
            join role in context.Roles on userRole.RoleId equals role.Id
            orderby user.FullName
            select new { user.Id, user.FullName, user.Email, user.UserName, Role = role.Name!, user.IsActive, user.IsUnavailable, user.MaxActiveTasks })
            .ToListAsync(ct);

        var loads = await context.WorkItems
            .Where(item => item.AssignedToId != null && (onlyUserId == null || item.AssignedToId == onlyUserId))
            .Where(item => item.Status != WorkStatus.Completed || (item.CompletedAtUtc >= start && item.CompletedAtUtc < end))
            .GroupBy(item => item.AssignedToId!)
            .Select(group => new
            {
                UserId = group.Key,
                Completed = group.Count(item => item.Status == WorkStatus.Completed),
                InProgress = group.Count(item => item.Status == WorkStatus.InProgress),
                Pending = group.Count(item => item.Status == WorkStatus.Pending),
                Overdue = group.Count(item => item.Status != WorkStatus.Completed && item.DueDate < today)
            })
            .ToDictionaryAsync(load => load.UserId, ct);

        return users
            .Select(user =>
            {
                loads.TryGetValue(user.Id, out var load);
                var inProgress = load?.InProgress ?? 0;
                var pending = load?.Pending ?? 0;
                var completed = load?.Completed ?? 0;
                var max = user.MaxActiveTasks ?? defaultMax;

                return new TeamMemberDto
                {
                    UserId = user.Id,
                    FullName = user.FullName,
                    Email = user.Email ?? string.Empty,
                    UserName = user.UserName ?? string.Empty,
                    Role = user.Role,
                    IsActive = user.IsActive,
                    Availability = AvailabilityService.Compute(user.IsUnavailable || !user.IsActive, inProgress + pending, inProgress, max),
                    MaxActive = max,
                    Assigned = completed + inProgress + pending,
                    Completed = completed,
                    InProgress = inProgress,
                    Pending = pending,
                    Overdue = load?.Overdue ?? 0
                };
            })
            .ToList();
    }
}
