using ItTaskSystem.Application.Common.Models;
using ItTaskSystem.Domain.Work;

namespace ItTaskSystem.Application.Common.Models.Operations;

public sealed record NotificationDto(
    int Id,
    string Type,
    int? WorkItemId,
    WorkItemKind? Kind,
    string? Reference,
    string? Title,
    string? Data,
    string? ActorName,
    bool IsRead,
    DateTime CreatedUtc);

public sealed class NotificationQuery : PageQuery
{
    public bool? UnreadOnly { get; set; }
}

public sealed record AuditLogDto(
    long Id,
    string? UserId,
    string? UserName,
    string Action,
    string? EntityType,
    string? EntityId,
    string? Summary,
    string? IpAddress,
    DateTime CreatedUtc);

public sealed class AuditQuery : PageQuery
{
    public string? Search { get; set; }

    public string? Action { get; set; }

    public string? UserId { get; set; }

    public DateOnly? From { get; set; }

    public DateOnly? To { get; set; }
}
