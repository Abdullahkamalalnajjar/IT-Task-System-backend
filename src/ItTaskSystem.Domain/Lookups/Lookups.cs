namespace ItTaskSystem.Domain.Lookups;

public abstract class LookupEntity
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? NameAr { get; set; }

    public bool IsActive { get; set; } = true;

    public int SortOrder { get; set; }
}

public sealed class TaskType : LookupEntity;

public sealed class AssignmentSource : LookupEntity;

public sealed class Location : LookupEntity
{
    public List<LocationArea> Areas { get; set; } = [];
}

public sealed class LocationArea : LookupEntity
{
    public int LocationId { get; set; }

    public Location? Location { get; set; }
}
