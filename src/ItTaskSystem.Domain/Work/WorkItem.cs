using ItTaskSystem.Domain.Common;
using ItTaskSystem.Domain.Lookups;

namespace ItTaskSystem.Domain.Work;

/// <summary>
/// Fields shared by tasks and tickets. Mapped table-per-concrete-type: Tasks and Tickets are
/// separate tables that share one id sequence, so a work item id is unique across both.
/// </summary>
public abstract class WorkItem : AuditableEntity
{
    public int Id { get; set; }

    /// <summary>Human reference, e.g. TSK-000042 or TKT-000043.</summary>
    public string Reference { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public int TaskTypeId { get; set; }

    public TaskType? TaskType { get; set; }

    public int LocationId { get; set; }

    public Location? Location { get; set; }

    public int? LocationAreaId { get; set; }

    public LocationArea? LocationArea { get; set; }

    /// <summary>The working day the item is scheduled for.</summary>
    public DateOnly Date { get; set; }

    public DateOnly? DueDate { get; set; }

    public WorkStatus Status { get; set; }

    public WorkPriority Priority { get; set; }

    public string? AssignedToId { get; set; }

    public int? AssignmentSourceId { get; set; }

    public AssignmentSource? AssignmentSource { get; set; }

    /// <summary>Optional person name or ticket number that goes with the assignment source.</summary>
    public string? AssignmentSourceDetail { get; set; }

    public DateTime? AssignedAtUtc { get; set; }

    public DateTime? StartedAtUtc { get; set; }

    public DateTime? CompletedAtUtc { get; set; }

    /// <summary>Why a manager assigned this item to someone at capacity or unavailable.</summary>
    public string? OverrideReason { get; set; }

    public bool IsDeleted { get; set; }

    public DateTime? DeletedAtUtc { get; set; }

    public string? DeletedBy { get; set; }

    public List<WorkItemHistory> History { get; set; } = [];

    public List<Attachment> Attachments { get; set; } = [];
}

public sealed class TaskItem : WorkItem
{
    public int? TicketId { get; set; }

    public Ticket? Ticket { get; set; }
}

public sealed class Ticket : WorkItem
{
    public List<TaskItem> Tasks { get; set; } = [];
}

public sealed class WorkItemHistory
{
    public int Id { get; set; }

    public int WorkItemId { get; set; }

    public HistoryField Field { get; set; }

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }

    public string? Note { get; set; }

    public string? ChangedById { get; set; }

    public DateTime ChangedAtUtc { get; set; }
}

public sealed class Attachment
{
    public int Id { get; set; }

    public int WorkItemId { get; set; }

    public string FileName { get; set; } = string.Empty;

    public string ContentType { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    /// <summary>Random file name on disk; never derived from user input.</summary>
    public string StoredName { get; set; } = string.Empty;

    public string? UploadedById { get; set; }

    public DateTime CreatedUtc { get; set; }
}
