using ItTaskSystem.Application.Common.Models;
using ItTaskSystem.Application.Common.Models.Operations;
using ItTaskSystem.Domain.Work;

namespace ItTaskSystem.Application.Common.Interfaces;

/// <summary>In-app notifications. (<see cref="INotificationService"/> is the email/SMS channel.)</summary>
public interface INotificationCenter
{
    /// <summary>Queues a notification on the current unit of work; it is stored by the caller's next save.</summary>
    void Add(string userId, string type, WorkItem item, string? data = null, string? actorName = null);

    Task<PagedResult<NotificationDto>> ListAsync(NotificationQuery query, CancellationToken ct = default);

    Task<int> GetUnreadCountAsync(CancellationToken ct = default);

    Task MarkReadAsync(int? id, CancellationToken ct = default);
}

public interface IAuditService
{
    /// <summary>Queues an audit entry on the current unit of work; it is stored by the caller's next save.</summary>
    void Add(string action, string? entityType = null, string? entityId = null, string? summary = null, string? userId = null, string? userName = null);

    /// <summary>Managers see everything; everyone else only their own entries.</summary>
    Task<PagedResult<AuditLogDto>> ListAsync(AuditQuery query, CancellationToken ct = default);
}
