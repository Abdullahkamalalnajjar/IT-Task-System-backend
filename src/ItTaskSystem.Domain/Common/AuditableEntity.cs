namespace ItTaskSystem.Domain.Common;

public abstract class AuditableEntity
{
    public DateTime CreatedUtc { get; set; }

    public string? CreatedBy { get; set; }

    public DateTime? LastModifiedUtc { get; set; }

    public string? LastModifiedBy { get; set; }
}
