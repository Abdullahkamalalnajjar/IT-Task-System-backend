using System.ComponentModel.DataAnnotations;
using ItTaskSystem.Application.Common.Models;
using ItTaskSystem.Domain.Work;

namespace ItTaskSystem.Application.Common.Models.Work;

/// <summary>Which date a from/to range (or "today") is matched against.</summary>
public enum DateBasis
{
    /// <summary>The working day the item is scheduled for.</summary>
    Scheduled,
    Created,
    Due,
    Completed,
    /// <summary>Any recorded change (creation, status, assignment, edit) happened in the range.</summary>
    Worked
}

public class WorkItemQuery : PageQuery
{
    public WorkItemKind? Kind { get; set; }

    public string? Search { get; set; }

    public WorkStatus? Status { get; set; }

    public WorkPriority? Priority { get; set; }

    public int? TypeId { get; set; }

    public int? LocationId { get; set; }

    public int? AreaId { get; set; }

    public string? AssignedToId { get; set; }

    public bool? Unassigned { get; set; }

    public bool? Overdue { get; set; }

    /// <summary>Not completed.</summary>
    public bool? Open { get; set; }

    /// <summary>Open and (urgent or overdue).</summary>
    public bool? Attention { get; set; }

    public DateOnly? From { get; set; }

    public DateOnly? To { get; set; }

    public DateBasis Basis { get; set; } = DateBasis.Scheduled;

    public int? TicketId { get; set; }

    /// <summary>newest (default) | oldest | due | priority | date</summary>
    public string? Sort { get; set; }
}

public sealed class SaveWorkItemRequest
{
    [Required]
    [MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(4000)]
    public string? Description { get; set; }

    [Range(1, int.MaxValue)]
    public int TaskTypeId { get; set; }

    [Range(1, int.MaxValue)]
    public int LocationId { get; set; }

    public int? LocationAreaId { get; set; }

    public DateOnly Date { get; set; }

    public DateOnly? DueDate { get; set; }

    public WorkStatus Status { get; set; } = WorkStatus.Pending;

    public WorkPriority Priority { get; set; } = WorkPriority.Normal;

    public string? AssignedToId { get; set; }

    public int? AssignmentSourceId { get; set; }

    [MaxLength(200)]
    public string? AssignmentSourceDetail { get; set; }

    /// <summary>Task only: the ticket this task carries out.</summary>
    public int? TicketId { get; set; }

    /// <summary>Required from a manager when the assignee is at capacity or unavailable.</summary>
    [MaxLength(500)]
    public string? OverrideReason { get; set; }
}

public sealed class ChangeStatusRequest
{
    public WorkStatus Status { get; set; }

    [MaxLength(500)]
    public string? Note { get; set; }
}

public class WorkItemDto
{
    public int Id { get; set; }
    public WorkItemKind Kind { get; set; }
    public string Reference { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int TypeId { get; set; }
    public string TypeName { get; set; } = string.Empty;
    public string? TypeNameAr { get; set; }
    public int LocationId { get; set; }
    public string LocationName { get; set; } = string.Empty;
    public string? LocationNameAr { get; set; }
    public int? AreaId { get; set; }
    public string? AreaName { get; set; }
    public string? AreaNameAr { get; set; }
    public DateOnly Date { get; set; }
    public DateOnly? DueDate { get; set; }
    public WorkStatus Status { get; set; }
    public WorkPriority Priority { get; set; }
    public bool IsOverdue { get; set; }
    public string? AssignedToId { get; set; }
    public string? AssignedToName { get; set; }
    public int? SourceId { get; set; }
    public string? SourceName { get; set; }
    public string? SourceNameAr { get; set; }
    public string? SourceDetail { get; set; }
    public int? TicketId { get; set; }
    public string? CreatedById { get; set; }
    public string? CreatedByName { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime? AssignedAtUtc { get; set; }
    public DateTime? StartedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public DateTime? LastModifiedUtc { get; set; }
}

public sealed class WorkItemDetailDto : WorkItemDto
{
    public string? Description { get; set; }
    public string? OverrideReason { get; set; }
    public WorkItemLinkDto? Ticket { get; set; }
    public List<WorkItemDto> LinkedTasks { get; set; } = [];
    public List<HistoryDto> History { get; set; } = [];
    public List<AttachmentDto> Attachments { get; set; } = [];
    public bool CanEdit { get; set; }
    public bool CanChangeStatus { get; set; }
    public bool CanReassign { get; set; }
    public bool CanDelete { get; set; }
}

public sealed record WorkItemLinkDto(int Id, string Reference, string Name);

public sealed record HistoryDto(
    int Id,
    HistoryField Field,
    string? OldValue,
    string? NewValue,
    string? Note,
    string? ChangedByName,
    DateTime ChangedAtUtc);

public sealed record AttachmentDto(
    int Id,
    string FileName,
    string ContentType,
    long SizeBytes,
    string? UploadedByName,
    DateTime CreatedUtc);

public sealed record AttachmentFile(Stream Content, string FileName, string ContentType);

public sealed record AssigneeDto(
    string Id,
    string FullName,
    string Role,
    Availability Availability,
    int ActiveCount,
    int InProgressCount,
    int OverdueCount,
    int MaxActive);
