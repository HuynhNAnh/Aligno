using System.Security.Cryptography;
using Aligno.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Aligno.Infrastructure.Persistence;

public class AlignoDbContext : DbContext
{
    public AlignoDbContext(DbContextOptions<AlignoDbContext> options) : base(options)
    {
    }

    // Group A: Identity & Preferences
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<UserVerificationToken> UserVerificationTokens => Set<UserVerificationToken>();
    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();

    // Group B: Multi-Workspace
    public DbSet<Workspace> Workspaces => Set<Workspace>();
    public DbSet<WorkspaceMember> WorkspaceMembers => Set<WorkspaceMember>();
    public DbSet<WorkspaceInvitation> WorkspaceInvitations => Set<WorkspaceInvitation>();

    // Group C: Projects & Kanban Structure
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectMember> ProjectMembers => Set<ProjectMember>();
    public DbSet<BoardColumn> BoardColumns => Set<BoardColumn>();
    public DbSet<Label> Labels => Set<Label>();

    // Group D: Scrum, Tasks & Mandatory Review
    public DbSet<Sprint> Sprints => Set<Sprint>();
    public DbSet<SprintDailySnapshot> SprintDailySnapshots => Set<SprintDailySnapshot>();
    public DbSet<WorkTask> Tasks => Set<WorkTask>();
    public DbSet<TaskReview> TaskReviews => Set<TaskReview>();
    public DbSet<Subtask> Subtasks => Set<Subtask>();
    public DbSet<TaskLabel> TaskLabels => Set<TaskLabel>();
    public DbSet<TaskDependency> TaskDependencies => Set<TaskDependency>();

    // Group E: Time Tracking
    public DbSet<ActiveTimer> ActiveTimers => Set<ActiveTimer>();
    public DbSet<TimeLog> TimeLogs => Set<TimeLog>();

    // Group F: Collaboration, Notifications & Audit
    public DbSet<TaskComment> TaskComments => Set<TaskComment>();
    public DbSet<CommentMention> CommentMentions => Set<CommentMention>();
    public DbSet<TaskAttachment> TaskAttachments => Set<TaskAttachment>();
    public DbSet<ActivityLog> ActivityLogs => Set<ActivityLog>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<SystemAuditLog> SystemAuditLogs => Set<SystemAuditLog>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Npgsql requires DateTimeKind.Utc for all PostgreSQL 'timestamp with time zone' columns & query parameters.
        // Using a ValueConverter guarantees Unspecified/Local DateTimes are always converted to UTC on write & read.
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AlignoDbContext).Assembly);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State == EntityState.Modified && entry.Metadata.FindProperty("UpdatedAt") is not null)
            {
                entry.Property("UpdatedAt").CurrentValue = now;
            }

            // PostgreSQL optimistic concurrency token rotation for WorkTask.RowVersion (BR-08)
            // Keeps OriginalValue intact (including client-provided RowVersion) while writing a new 8-byte token.
            if (entry.Entity is WorkTask task)
            {
                if (entry.State == EntityState.Added)
                {
                    if (task.RowVersion is not { Length: > 0 })
                        task.RowVersion = RandomNumberGenerator.GetBytes(8);
                }
                else if (entry.State == EntityState.Modified)
                {
                    entry.Property(nameof(WorkTask.RowVersion)).CurrentValue = RandomNumberGenerator.GetBytes(8);
                }
            }
        }

        return base.SaveChangesAsync(cancellationToken);
    }

    private sealed class UtcDateTimeConverter : ValueConverter<DateTime, DateTime>
    {
        public UtcDateTimeConverter()
            : base(
                v => v.Kind == DateTimeKind.Utc
                    ? v
                    : (v.Kind == DateTimeKind.Local ? v.ToUniversalTime() : DateTime.SpecifyKind(v, DateTimeKind.Utc)),
                v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
        {
        }
    }
}
