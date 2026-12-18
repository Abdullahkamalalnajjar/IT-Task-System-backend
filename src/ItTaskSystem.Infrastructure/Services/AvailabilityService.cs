using Microsoft.EntityFrameworkCore;
using ItTaskSystem.Application.Common.Interfaces;
using ItTaskSystem.Application.Common.Models.Work;
using ItTaskSystem.Domain.Work;
using ItTaskSystem.Infrastructure.Data;

namespace ItTaskSystem.Infrastructure.Services;

/// <summary>
/// Availability is always computed from the stored work items:
/// Unavailable = flagged as not taking work; At capacity = open items reached the cap;
/// Busy = at least one item in progress; otherwise Available.
/// </summary>
public sealed class AvailabilityService(
    AppDbContext context,
    IUser currentUser,
    ISystemSettings settings,
    IBusinessClock clock) : IAvailabilityService
{
    public async Task<List<AssigneeDto>> GetAssigneesAsync(CancellationToken ct = default)
    {
        // Employees can only assign work to themselves, so that is all they get.
        var onlyUserId = currentUser.IsManager ? null : currentUser.Id;
        return await LoadAsync(onlyUserId, ct);
    }

    public async Task<AssigneeDto?> GetAsync(string userId, CancellationToken ct = default) =>
        (await LoadAsync(userId, ct)).FirstOrDefault();

    public static Availability Compute(bool isUnavailable, int active, int inProgress, int maxActive)
    {
        if (isUnavailable)
        {
            return Availability.Unavailable;
        }

        if (active >= maxActive)
        {
            return Availability.AtCapacity;
        }

        return inProgress > 0 ? Availability.Busy : Availability.Available;
    }

    private async Task<List<AssigneeDto>> LoadAsync(string? onlyUserId, CancellationToken ct)
    {
        var defaultMax = (await settings.GetAsync(ct)).MaxActiveTasks;
        var today = clock.Today;

        var users = await (
            from user in context.Users.AsNoTracking()
            where user.IsActive && !user.IsDeleted && (onlyUserId == null || user.Id == onlyUserId)
            join userRole in context.UserRoles on user.Id equals userRole.UserId
            join role in context.Roles on userRole.RoleId equals role.Id
            select new { user.Id, user.FullName, Role = role.Name!, user.IsUnavailable, user.MaxActiveTasks })
            .ToListAsync(ct);

        var loads = await context.WorkItems
            .Where(item => item.AssignedToId != null && item.Status != WorkStatus.Completed)
            .Where(item => onlyUserId == null || item.AssignedToId == onlyUserId)
            .GroupBy(item => item.AssignedToId!)
            .Select(group => new
            {
                UserId = group.Key,
                Active = group.Count(),
                InProgress = group.Count(item => item.Status == WorkStatus.InProgress),
                Overdue = group.Count(item => item.DueDate < today)
            })
            .ToDictionaryAsync(load => load.UserId, ct);

        return users
            .Select(user =>
            {
                loads.TryGetValue(user.Id, out var load);
                var active = load?.Active ?? 0;
                var inProgress = load?.InProgress ?? 0;
                var max = user.MaxActiveTasks ?? defaultMax;

                return new AssigneeDto(
                    user.Id,
                    user.FullName,
                    user.Role,
                    Compute(user.IsUnavailable, active, inProgress, max),
                    active,
                    inProgress,
                    load?.Overdue ?? 0,
                    max);
            })
            .OrderBy(assignee => assignee.Availability)
            .ThenBy(assignee => assignee.ActiveCount)
            .ThenBy(assignee => assignee.FullName)
            .ToList();
    }
}
