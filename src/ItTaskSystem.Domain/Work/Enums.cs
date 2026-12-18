namespace ItTaskSystem.Domain.Work;

public enum WorkItemKind
{
    Task,
    Ticket
}

public enum WorkStatus
{
    Pending = 0,
    InProgress = 1,
    Completed = 2
}

// Stored as int: a higher value is more urgent, so ordering by it descending puts Urgent first.
public enum WorkPriority
{
    Normal = 0,
    High = 1,
    Urgent = 2
}

public enum HistoryField
{
    Created,
    Status,
    Assignment,
    Priority,
    DueDate,
    Edited,
    Deleted
}

public enum Availability
{
    Available,
    Busy,
    AtCapacity,
    Unavailable
}
