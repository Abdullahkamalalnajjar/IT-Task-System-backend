using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ItTaskSystem.Domain.Lookups;
using ItTaskSystem.Domain.Work;
using ItTaskSystem.Infrastructure.Identity;

namespace ItTaskSystem.Infrastructure.Data.Configurations;

public sealed class WorkItemConfiguration : IEntityTypeConfiguration<WorkItem>
{
    public void Configure(EntityTypeBuilder<WorkItem> builder)
    {
        // Tasks and Tickets are separate tables that share one id sequence.
        builder.UseTpcMappingStrategy();
        builder.HasKey(item => item.Id);

        builder.Property(item => item.Reference).HasMaxLength(20).IsRequired();
        builder.Property(item => item.Name).HasMaxLength(200).IsRequired();
        builder.Property(item => item.Description).HasMaxLength(4000);
        builder.Property(item => item.AssignedToId).HasMaxLength(450);
        builder.Property(item => item.AssignmentSourceDetail).HasMaxLength(200);
        builder.Property(item => item.OverrideReason).HasMaxLength(500);
        builder.Property(item => item.CreatedBy).HasMaxLength(450);
        builder.Property(item => item.LastModifiedBy).HasMaxLength(450);
        builder.Property(item => item.DeletedBy).HasMaxLength(450);

        builder.HasOne(item => item.TaskType).WithMany().HasForeignKey(item => item.TaskTypeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(item => item.Location).WithMany().HasForeignKey(item => item.LocationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(item => item.LocationArea).WithMany().HasForeignKey(item => item.LocationAreaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(item => item.AssignmentSource).WithMany().HasForeignKey(item => item.AssignmentSourceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(item => item.AssignedToId).OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(item => item.History).WithOne().HasForeignKey(entry => entry.WorkItemId);
        builder.HasMany(item => item.Attachments).WithOne().HasForeignKey(file => file.WorkItemId);

        // Soft delete: deleted items disappear from every query unless filters are ignored explicitly.
        builder.HasQueryFilter(item => !item.IsDeleted);

        builder.HasIndex(item => item.Reference);
        builder.HasIndex(item => new { item.Status, item.Date });
        builder.HasIndex(item => new { item.AssignedToId, item.Status });
        builder.HasIndex(item => item.DueDate);
        builder.HasIndex(item => item.LocationId);
        builder.HasIndex(item => item.CreatedUtc);
        builder.HasIndex(item => item.CompletedAtUtc);
    }
}

public sealed class TaskItemConfiguration : IEntityTypeConfiguration<TaskItem>
{
    public void Configure(EntityTypeBuilder<TaskItem> builder)
    {
        builder.ToTable("Tasks");
        builder.HasOne(task => task.Ticket).WithMany(ticket => ticket.Tasks).HasForeignKey(task => task.TicketId).OnDelete(DeleteBehavior.NoAction);
    }
}

public sealed class TicketConfiguration : IEntityTypeConfiguration<Ticket>
{
    public void Configure(EntityTypeBuilder<Ticket> builder) => builder.ToTable("Tickets");
}

public sealed class WorkItemHistoryConfiguration : IEntityTypeConfiguration<WorkItemHistory>
{
    public void Configure(EntityTypeBuilder<WorkItemHistory> builder)
    {
        builder.ToTable("WorkItemHistory");
        builder.Property(entry => entry.OldValue).HasMaxLength(450);
        builder.Property(entry => entry.NewValue).HasMaxLength(450);
        builder.Property(entry => entry.Note).HasMaxLength(500);
        builder.Property(entry => entry.ChangedById).HasMaxLength(450);
        builder.HasIndex(entry => new { entry.WorkItemId, entry.ChangedAtUtc });
        builder.HasIndex(entry => entry.ChangedAtUtc);
    }
}

public sealed class AttachmentConfiguration : IEntityTypeConfiguration<Attachment>
{
    public void Configure(EntityTypeBuilder<Attachment> builder)
    {
        builder.ToTable("Attachments");
        builder.Property(file => file.FileName).HasMaxLength(255).IsRequired();
        builder.Property(file => file.ContentType).HasMaxLength(100).IsRequired();
        builder.Property(file => file.StoredName).HasMaxLength(100).IsRequired();
        builder.Property(file => file.UploadedById).HasMaxLength(450);
        builder.HasIndex(file => file.WorkItemId);
    }
}

public sealed class TaskTypeConfiguration : IEntityTypeConfiguration<TaskType>
{
    public void Configure(EntityTypeBuilder<TaskType> builder)
    {
        builder.ToTable("TaskTypes");
        builder.Property(type => type.Name).HasMaxLength(100).IsRequired();
        builder.Property(type => type.NameAr).HasMaxLength(100);
        builder.HasIndex(type => type.Name).IsUnique();
    }
}

public sealed class AssignmentSourceConfiguration : IEntityTypeConfiguration<AssignmentSource>
{
    public void Configure(EntityTypeBuilder<AssignmentSource> builder)
    {
        builder.ToTable("AssignmentSources");
        builder.Property(source => source.Name).HasMaxLength(100).IsRequired();
        builder.Property(source => source.NameAr).HasMaxLength(100);
        builder.HasIndex(source => source.Name).IsUnique();
    }
}

public sealed class LocationConfiguration : IEntityTypeConfiguration<Location>
{
    public void Configure(EntityTypeBuilder<Location> builder)
    {
        builder.ToTable("Locations");
        builder.Property(location => location.Name).HasMaxLength(100).IsRequired();
        builder.Property(location => location.NameAr).HasMaxLength(100);
        builder.HasIndex(location => location.Name).IsUnique();
        builder.HasMany(location => location.Areas).WithOne(area => area.Location).HasForeignKey(area => area.LocationId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class LocationAreaConfiguration : IEntityTypeConfiguration<LocationArea>
{
    public void Configure(EntityTypeBuilder<LocationArea> builder)
    {
        builder.ToTable("LocationAreas");
        builder.Property(area => area.Name).HasMaxLength(100).IsRequired();
        builder.Property(area => area.NameAr).HasMaxLength(100);
        builder.HasIndex(area => new { area.LocationId, area.Name }).IsUnique();
    }
}
