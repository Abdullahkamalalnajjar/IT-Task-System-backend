using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ItTaskSystem.Application.Common.Interfaces;
using ItTaskSystem.Application.Common.Models;
using ItTaskSystem.Application.Common.Models.Operations;
using ItTaskSystem.Application.Common.Models.Work;
using ItTaskSystem.Domain.Operations;
using ItTaskSystem.Domain.Work;
using ItTaskSystem.Infrastructure.Common;
using ItTaskSystem.Infrastructure.Data;

namespace ItTaskSystem.Infrastructure.Services;

public sealed class BusinessClock(IOptions<AppOptions> options) : IBusinessClock
{
    private static readonly DateOnly MinDate = new(2000, 1, 1);
    private static readonly DateOnly MaxDate = new(2100, 1, 1);

    private readonly TimeZoneInfo _zone = TimeZoneInfo.FindSystemTimeZoneById(options.Value.TimeZone);

    public DateTime UtcNow => DateTime.UtcNow;

    public DateOnly Today => DateOnly.FromDateTime(ToLocal(UtcNow));

    public (DateTime StartUtc, DateTime EndUtc) ToUtcRange(DateOnly from, DateOnly to)
    {
        from = from < MinDate ? MinDate : from;
        to = to > MaxDate ? MaxDate : to;

        return (ToUtc(from), ToUtc(to.AddDays(1)));
    }

    public DateTime ToLocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _zone);

    private DateTime ToUtc(DateOnly localDay)
    {
        var local = localDay.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);

        // Midnight can fall in a daylight-saving gap; the day then starts at the first valid instant.
        while (_zone.IsInvalidTime(local))
        {
            local = local.AddMinutes(30);
        }

        return TimeZoneInfo.ConvertTimeToUtc(local, _zone);
    }
}

public sealed class SystemSettingsService(AppDbContext context, IAuditService audit) : ISystemSettings
{
    private SystemSettingsDto? _cached;

    public async Task<SystemSettingsDto> GetAsync(CancellationToken ct = default)
    {
        if (_cached is not null)
        {
            return _cached;
        }

        var values = await context.SystemSettings.AsNoTracking().ToDictionaryAsync(setting => setting.Key, setting => setting.Value, ct);
        var defaults = new SystemSettingsDto();

        return _cached = new SystemSettingsDto
        {
            MaxActiveTasks = Int(values, nameof(SystemSettingsDto.MaxActiveTasks), defaults.MaxActiveTasks),
            EmployeesCanCreate = Bool(values, nameof(SystemSettingsDto.EmployeesCanCreate), defaults.EmployeesCanCreate),
            PasswordHistoryCount = Int(values, nameof(SystemSettingsDto.PasswordHistoryCount), defaults.PasswordHistoryCount),
            TempPasswordHours = Int(values, nameof(SystemSettingsDto.TempPasswordHours), defaults.TempPasswordHours)
        };
    }

    public async Task<SystemSettingsDto> UpdateAsync(SystemSettingsDto settings, CancellationToken ct = default)
    {
        var values = new Dictionary<string, string>
        {
            [nameof(SystemSettingsDto.MaxActiveTasks)] = settings.MaxActiveTasks.ToString(CultureInfo.InvariantCulture),
            [nameof(SystemSettingsDto.EmployeesCanCreate)] = settings.EmployeesCanCreate.ToString(),
            [nameof(SystemSettingsDto.PasswordHistoryCount)] = settings.PasswordHistoryCount.ToString(CultureInfo.InvariantCulture),
            [nameof(SystemSettingsDto.TempPasswordHours)] = settings.TempPasswordHours.ToString(CultureInfo.InvariantCulture)
        };

        var stored = await context.SystemSettings.ToDictionaryAsync(setting => setting.Key, ct);
        var changes = new List<string>();

        foreach (var (key, value) in values)
        {
            if (stored.TryGetValue(key, out var row))
            {
                if (row.Value != value)
                {
                    changes.Add($"{key}: {row.Value} -> {value}");
                    row.Value = value;
                }
            }
            else
            {
                changes.Add($"{key}: {value}");
                context.SystemSettings.Add(new SystemSetting { Key = key, Value = value });
            }
        }

        if (changes.Count > 0)
        {
            audit.Add("Settings.Updated", "Settings", null, string.Join("; ", changes));
            await context.SaveChangesAsync(ct);
        }

        _cached = null;
        return await GetAsync(ct);
    }

    private static int Int(Dictionary<string, string> values, string key, int fallback) =>
        values.TryGetValue(key, out var raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : fallback;

    private static bool Bool(Dictionary<string, string> values, string key, bool fallback) =>
        values.TryGetValue(key, out var raw) && bool.TryParse(raw, out var parsed) ? parsed : fallback;
}

public sealed class AuditService(AppDbContext context, IUser user, IBusinessClock clock) : IAuditService
{
    public void Add(string action, string? entityType = null, string? entityId = null, string? summary = null, string? userId = null, string? userName = null)
    {
        context.AuditLogs.Add(new AuditLog
        {
            UserId = userId ?? user.Id,
            UserName = userName ?? user.UserName,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Summary = summary is { Length: > 1000 } ? summary[..1000] : summary,
            IpAddress = user.IpAddress,
            CreatedUtc = DateTime.UtcNow
        });
    }

    public async Task<PagedResult<AuditLogDto>> ListAsync(AuditQuery query, CancellationToken ct = default)
    {
        var logs = context.AuditLogs.AsNoTracking();

        if (!user.IsManager)
        {
            var me = user.Id;
            logs = logs.Where(log => log.UserId == me);
        }
        else if (!string.IsNullOrWhiteSpace(query.UserId))
        {
            logs = logs.Where(log => log.UserId == query.UserId);
        }

        if (!string.IsNullOrWhiteSpace(query.Action))
        {
            logs = logs.Where(log => log.Action.StartsWith(query.Action));
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            logs = logs.Where(log =>
                log.Action.Contains(term) ||
                (log.UserName != null && log.UserName.Contains(term)) ||
                (log.Summary != null && log.Summary.Contains(term)) ||
                (log.EntityId != null && log.EntityId.Contains(term)));
        }

        if (query.From is not null || query.To is not null)
        {
            var (start, end) = clock.ToUtcRange(query.From ?? DateOnly.MinValue, query.To ?? DateOnly.MaxValue);
            logs = logs.Where(log => log.CreatedUtc >= start && log.CreatedUtc < end);
        }

        var total = await logs.CountAsync(ct);
        var items = await logs
            .OrderByDescending(log => log.Id)
            .Skip(query.Skip)
            .Take(query.SafePageSize)
            .Select(log => new AuditLogDto(log.Id, log.UserId, log.UserName, log.Action, log.EntityType, log.EntityId, log.Summary, log.IpAddress, log.CreatedUtc))
            .ToListAsync(ct);

        return new PagedResult<AuditLogDto>(items, total, query.SafePage, query.SafePageSize);
    }
}

public sealed class NotificationCenter(AppDbContext context, IUser user) : INotificationCenter
{
    public void Add(string userId, string type, WorkItem item, string? data = null, string? actorName = null)
    {
        context.Notifications.Add(new Notification
        {
            UserId = userId,
            Type = type,
            WorkItemId = item.Id,
            WorkItemKind = item is Ticket ? WorkItemKind.Ticket : WorkItemKind.Task,
            Reference = item.Reference,
            Title = item.Name,
            Data = data,
            ActorName = actorName,
            CreatedUtc = DateTime.UtcNow
        });
    }

    public async Task<PagedResult<NotificationDto>> ListAsync(NotificationQuery query, CancellationToken ct = default)
    {
        var me = user.Id;
        var notes = context.Notifications.AsNoTracking().Where(note => note.UserId == me);

        if (query.UnreadOnly == true)
        {
            notes = notes.Where(note => !note.IsRead);
        }

        var total = await notes.CountAsync(ct);
        var items = await notes
            .OrderByDescending(note => note.Id)
            .Skip(query.Skip)
            .Take(query.SafePageSize)
            .Select(note => new NotificationDto(
                note.Id, note.Type, note.WorkItemId, note.WorkItemKind, note.Reference, note.Title, note.Data, note.ActorName, note.IsRead, note.CreatedUtc))
            .ToListAsync(ct);

        return new PagedResult<NotificationDto>(items, total, query.SafePage, query.SafePageSize);
    }

    public Task<int> GetUnreadCountAsync(CancellationToken ct = default)
    {
        var me = user.Id;
        return context.Notifications.CountAsync(note => note.UserId == me && !note.IsRead, ct);
    }

    public Task MarkReadAsync(int? id, CancellationToken ct = default)
    {
        var me = user.Id;
        return context.Notifications
            .Where(note => note.UserId == me && !note.IsRead && (id == null || note.Id == id))
            .ExecuteUpdateAsync(update => update.SetProperty(note => note.IsRead, true), ct);
    }
}
