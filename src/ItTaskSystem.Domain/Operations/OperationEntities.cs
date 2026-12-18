using ItTaskSystem.Domain.Work;

namespace ItTaskSystem.Domain.Operations;

public sealed class Notification
{
    public int Id { get; set; }

    public string UserId { get; set; } = string.Empty;

    /// <summary>Machine code (see NotificationTypes); the client renders the localized text.</summary>
    public string Type { get; set; } = string.Empty;

    public int? WorkItemId { get; set; }

    public WorkItemKind? WorkItemKind { get; set; }

    public string? Reference { get; set; }

    public string? Title { get; set; }

    public string? Data { get; set; }

    public string? ActorName { get; set; }

    public bool IsRead { get; set; }

    public DateTime CreatedUtc { get; set; }
}

public static class NotificationTypes
{
    public const string Assigned = "Assigned";
    public const string StatusChanged = "StatusChanged";
    public const string DueSoon = "DueSoon";
    public const string Overdue = "Overdue";
}

public sealed class AuditLog
{
    public long Id { get; set; }

    public string? UserId { get; set; }

    public string? UserName { get; set; }

    public string Action { get; set; } = string.Empty;

    public string? EntityType { get; set; }

    public string? EntityId { get; set; }

    public string? Summary { get; set; }

    public string? IpAddress { get; set; }

    public DateTime CreatedUtc { get; set; }
}

public sealed class SystemSetting
{
    public string Key { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;
}
