using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ItTaskSystem.Application.Common.Interfaces;
using ItTaskSystem.Domain.Operations;
using ItTaskSystem.Domain.Work;
using ItTaskSystem.Infrastructure.Data;

namespace ItTaskSystem.Infrastructure.Services;

/// <summary>
/// Periodically notifies assignees about open work that is due today or tomorrow, or already overdue.
/// Each item produces at most one notification of each kind.
/// </summary>
public sealed class DueReminderWorker(IServiceScopeFactory scopeFactory, ILogger<DueReminderWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);

        do
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Due-date reminders failed; will retry at the next interval.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var notifications = scope.ServiceProvider.GetRequiredService<INotificationCenter>();
        var today = scope.ServiceProvider.GetRequiredService<IBusinessClock>().Today;
        var tomorrow = today.AddDays(1);

        var open = context.WorkItems.Where(item => item.Status != WorkStatus.Completed && item.AssignedToId != null);

        var dueSoon = await open
            .Where(item => item.DueDate == today || item.DueDate == tomorrow)
            .Where(item => !context.Notifications.Any(note => note.WorkItemId == item.Id && note.Type == NotificationTypes.DueSoon && note.UserId == item.AssignedToId))
            .OrderBy(item => item.Id)
            .Take(500)
            .ToListAsync(ct);

        var overdue = await open
            .Where(item => item.DueDate < today)
            .Where(item => !context.Notifications.Any(note => note.WorkItemId == item.Id && note.Type == NotificationTypes.Overdue && note.UserId == item.AssignedToId))
            .OrderBy(item => item.Id)
            .Take(500)
            .ToListAsync(ct);

        foreach (var item in dueSoon)
        {
            notifications.Add(item.AssignedToId!, NotificationTypes.DueSoon, item, item.DueDate?.ToString("yyyy-MM-dd"));
        }

        foreach (var item in overdue)
        {
            notifications.Add(item.AssignedToId!, NotificationTypes.Overdue, item, item.DueDate?.ToString("yyyy-MM-dd"));
        }

        if (dueSoon.Count + overdue.Count > 0)
        {
            await context.SaveChangesAsync(ct);
            logger.LogInformation("Sent {DueSoon} due-soon and {Overdue} overdue reminders.", dueSoon.Count, overdue.Count);
        }
    }
}
