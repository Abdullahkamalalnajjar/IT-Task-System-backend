using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using ItTaskSystem.Application.Common.Interfaces;
using ItTaskSystem.Domain.Identity;
using ItTaskSystem.Domain.Lookups;
using ItTaskSystem.Domain.Operations;
using ItTaskSystem.Domain.Work;
using ItTaskSystem.Infrastructure.Identity;

namespace ItTaskSystem.Infrastructure.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole, string>(options), IApplicationDbContext
{
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<PasswordHistory> PasswordHistory => Set<PasswordHistory>();
    public DbSet<WorkItem> WorkItems => Set<WorkItem>();
    public DbSet<TaskItem> Tasks => Set<TaskItem>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<WorkItemHistory> WorkItemHistory => Set<WorkItemHistory>();
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<TaskType> TaskTypes => Set<TaskType>();
    public DbSet<Location> Locations => Set<Location>();
    public DbSet<LocationArea> LocationAreas => Set<LocationArea>();
    public DbSet<AssignmentSource> AssignmentSources => Set<AssignmentSource>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
