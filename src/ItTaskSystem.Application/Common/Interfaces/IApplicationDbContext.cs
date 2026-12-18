using Microsoft.EntityFrameworkCore;
using ItTaskSystem.Domain.Identity;
using ItTaskSystem.Domain.Lookups;
using ItTaskSystem.Domain.Operations;
using ItTaskSystem.Domain.Work;

namespace ItTaskSystem.Application.Common.Interfaces;

public interface IApplicationDbContext
{
    DbSet<RefreshToken> RefreshTokens { get; }

    DbSet<PasswordHistory> PasswordHistory { get; }

    DbSet<WorkItem> WorkItems { get; }

    DbSet<TaskItem> Tasks { get; }

    DbSet<Ticket> Tickets { get; }

    DbSet<WorkItemHistory> WorkItemHistory { get; }

    DbSet<Attachment> Attachments { get; }

    DbSet<TaskType> TaskTypes { get; }

    DbSet<Location> Locations { get; }

    DbSet<LocationArea> LocationAreas { get; }

    DbSet<AssignmentSource> AssignmentSources { get; }

    DbSet<Notification> Notifications { get; }

    DbSet<AuditLog> AuditLogs { get; }

    DbSet<SystemSetting> SystemSettings { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}
