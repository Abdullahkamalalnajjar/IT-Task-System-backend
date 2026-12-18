using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ItTaskSystem.Domain.Operations;
using ItTaskSystem.Infrastructure.Identity;

namespace ItTaskSystem.Infrastructure.Data.Configurations;

public sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("Notifications");
        builder.Property(note => note.UserId).HasMaxLength(450).IsRequired();
        builder.Property(note => note.Type).HasMaxLength(40).IsRequired();
        builder.Property(note => note.Reference).HasMaxLength(20);
        builder.Property(note => note.Title).HasMaxLength(200);
        builder.Property(note => note.Data).HasMaxLength(200);
        builder.Property(note => note.ActorName).HasMaxLength(150);
        builder.HasIndex(note => new { note.UserId, note.IsRead, note.CreatedUtc });
        builder.HasIndex(note => new { note.WorkItemId, note.Type });
        builder.HasOne<AppUser>().WithMany().HasForeignKey(note => note.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("AuditLogs");
        builder.Property(log => log.UserId).HasMaxLength(450);
        builder.Property(log => log.UserName).HasMaxLength(256);
        builder.Property(log => log.Action).HasMaxLength(60).IsRequired();
        builder.Property(log => log.EntityType).HasMaxLength(40);
        builder.Property(log => log.EntityId).HasMaxLength(450);
        builder.Property(log => log.Summary).HasMaxLength(1000);
        builder.Property(log => log.IpAddress).HasMaxLength(64);
        builder.HasIndex(log => log.CreatedUtc);
        builder.HasIndex(log => new { log.UserId, log.CreatedUtc });
    }
}

public sealed class SystemSettingConfiguration : IEntityTypeConfiguration<SystemSetting>
{
    public void Configure(EntityTypeBuilder<SystemSetting> builder)
    {
        builder.ToTable("SystemSettings");
        builder.HasKey(setting => setting.Key);
        builder.Property(setting => setting.Key).HasMaxLength(60);
        builder.Property(setting => setting.Value).HasMaxLength(400).IsRequired();
    }
}
