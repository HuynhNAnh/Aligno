using Aligno.Domain.Entities;
using Aligno.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aligno.Infrastructure.Persistence.Configurations;

public class SprintConfiguration : IEntityTypeConfiguration<Sprint>
{
    public void Configure(EntityTypeBuilder<Sprint> builder)
    {
        builder.ToTable("Sprints", t =>
        {
            t.HasCheckConstraint("CK_Sprints_Dates", "\"EndDate\" > \"StartDate\"");
        });

        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).HasDefaultValueSql("gen_random_uuid()");
        builder.Property(s => s.Name).HasMaxLength(120).IsRequired();
        builder.Property(s => s.Goal).HasMaxLength(1000);
        builder.Property(s => s.Status).HasConversion<byte>().HasDefaultValue(SprintStatus.Planned);
        builder.Property(s => s.CommittedPoints).HasColumnType("decimal(8,2)").HasDefaultValue(0m);
        builder.Property(s => s.CompletedPoints).HasColumnType("decimal(8,2)").HasDefaultValue(0m);
        builder.Property(s => s.CreatedAt).HasDefaultValueSql("now()");
        builder.Property(s => s.UpdatedAt).HasDefaultValueSql("now()");

        // BR-05: Maximum 1 Active Sprint per Project
        builder.HasIndex(s => s.ProjectId)
            .IsUnique()
            .HasFilter("\"Status\" = 1")
            .HasDatabaseName("UX_Sprints_OneActivePerProject");

        builder.HasOne(s => s.Project)
            .WithMany(p => p.Sprints)
            .HasForeignKey(s => s.ProjectId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne(s => s.CreatedBy)
            .WithMany()
            .HasForeignKey(s => s.CreatedById)
            .OnDelete(DeleteBehavior.NoAction);
    }
}

public class SprintDailySnapshotConfiguration : IEntityTypeConfiguration<SprintDailySnapshot>
{
    public void Configure(EntityTypeBuilder<SprintDailySnapshot> builder)
    {
        builder.ToTable("SprintDailySnapshots");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).HasDefaultValueSql("gen_random_uuid()");
        builder.Property(s => s.RemainingPoints).HasColumnType("decimal(8,2)");
        builder.Property(s => s.CompletedPoints).HasColumnType("decimal(8,2)");
        builder.Property(s => s.RemainingEstimateHours).HasColumnType("decimal(8,2)");

        builder.HasIndex(s => new { s.SprintId, s.SnapshotDate })
            .IsUnique()
            .HasDatabaseName("UX_SprintDailySnapshots_Sprint_Date");

        builder.HasOne(s => s.Sprint)
            .WithMany(sp => sp.DailySnapshots)
            .HasForeignKey(s => s.SprintId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class WorkTaskConfiguration : IEntityTypeConfiguration<WorkTask>
{
    public void Configure(EntityTypeBuilder<WorkTask> builder)
    {
        builder.ToTable("Tasks", t =>
        {
            t.HasCheckConstraint("CK_Tasks_Dates", "\"DueDate\" IS NULL OR \"StartDate\" IS NULL OR \"DueDate\" >= \"StartDate\"");
            t.HasCheckConstraint("CK_Tasks_StoryPoints", "\"StoryPoints\" IS NULL OR \"StoryPoints\" >= 0");
            t.HasCheckConstraint("CK_Tasks_EstimateHours", "\"EstimateHours\" IS NULL OR \"EstimateHours\" >= 0");
            t.HasCheckConstraint("CK_Tasks_TotalLoggedMinutes", "\"TotalLoggedMinutes\" >= 0");
        });

        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).HasDefaultValueSql("gen_random_uuid()");
        builder.Property(t => t.TaskCode).HasMaxLength(20).IsRequired();
        builder.Property(t => t.Title).HasMaxLength(255).IsRequired();
        builder.Property(t => t.TaskType).HasConversion<byte>().HasDefaultValue(TaskType.Task);
        builder.Property(t => t.Priority).HasConversion<byte>().HasDefaultValue(TaskPriority.Medium);
        builder.Property(t => t.Status).HasConversion<byte>().HasDefaultValue(WorkTaskStatus.Backlog);
        builder.Property(t => t.StoryPoints).HasColumnType("decimal(6,2)");
        builder.Property(t => t.EstimateHours).HasColumnType("decimal(8,2)");
        builder.Property(t => t.TotalLoggedMinutes).HasDefaultValue(0);
        builder.Property(t => t.BacklogRank).HasColumnType("decimal(18,6)").HasDefaultValue(0m);
        builder.Property(t => t.BoardOrder).HasColumnType("decimal(18,6)").HasDefaultValue(0m);
        builder.Property(t => t.ReopenCount).HasDefaultValue(0);
        builder.Property(t => t.IsLocked).HasDefaultValue(false);
        builder.Property(t => t.IsDeleted).HasDefaultValue(false);
        builder.Property(t => t.RowVersion)
            .IsConcurrencyToken()
            .IsRequired()
            .HasDefaultValueSql("'\\x0000000000000001'::bytea");
        builder.Property(t => t.CreatedAt).HasDefaultValueSql("now()");
        builder.Property(t => t.UpdatedAt).HasDefaultValueSql("now()");

        builder.HasQueryFilter(t => !t.IsDeleted);

        builder.HasIndex(t => new { t.ProjectId, t.TaskCode })
            .IsUnique()
            .HasDatabaseName("UX_Tasks_Project_TaskCode");

        // Covering & filtered indexes from Database Design
        builder.HasIndex(t => new { t.ProjectId, t.SprintId, t.ColumnId, t.BoardOrder })
            .IncludeProperties(t => new { t.TaskCode, t.Title, t.Priority, t.TaskType, t.AssigneeId, t.DueDate, t.TotalLoggedMinutes })
            .HasFilter("\"IsDeleted\" = false")
            .HasDatabaseName("IX_Tasks_KanbanBoard");

        builder.HasIndex(t => new { t.ProjectId, t.BacklogRank })
            .HasFilter("\"SprintId\" IS NULL AND \"IsDeleted\" = false")
            .HasDatabaseName("IX_Tasks_ProductBacklog");

        builder.HasIndex(t => new { t.AssigneeId, t.Status, t.DueDate })
            .HasFilter("\"IsDeleted\" = false AND \"AssigneeId\" IS NOT NULL")
            .HasDatabaseName("IX_Tasks_MyTasks");

        builder.HasIndex(t => new { t.DueDate, t.Status })
            .HasFilter("\"IsDeleted\" = false AND \"Status\" <> 5 AND \"Status\" <> 6 AND \"DueDate\" IS NOT NULL")
            .HasDatabaseName("IX_Tasks_DeadlineScan");

        builder.HasOne(t => t.Project)
            .WithMany(p => p.Tasks)
            .HasForeignKey(t => t.ProjectId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne(t => t.Sprint)
            .WithMany(s => s.Tasks)
            .HasForeignKey(t => t.SprintId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne(t => t.Column)
            .WithMany(c => c.Tasks)
            .HasForeignKey(t => t.ColumnId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne(t => t.Assignee)
            .WithMany()
            .HasForeignKey(t => t.AssigneeId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne(t => t.Reporter)
            .WithMany()
            .HasForeignKey(t => t.ReporterId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne(t => t.ReviewedBy)
            .WithMany()
            .HasForeignKey(t => t.ReviewedById)
            .OnDelete(DeleteBehavior.NoAction);
    }
}

public class TaskReviewConfiguration : IEntityTypeConfiguration<TaskReview>
{
    public void Configure(EntityTypeBuilder<TaskReview> builder)
    {
        // BR-04: Reject MUST include a non-empty ReviewNote
        builder.ToTable("TaskReviews", t =>
        {
            t.HasCheckConstraint(
                "CK_TaskReviews_RejectNoteRequired",
                "\"Decision\" <> 2 OR (\"ReviewNote\" IS NOT NULL AND length(btrim(\"ReviewNote\")) > 0)");
        });

        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).HasDefaultValueSql("gen_random_uuid()");
        builder.Property(r => r.SubmittedAt).HasDefaultValueSql("now()");
        builder.Property(r => r.Decision).HasConversion<byte>().HasDefaultValue(ReviewDecision.Pending);
        builder.Property(r => r.ReviewNote).HasMaxLength(2000);

        builder.HasOne(r => r.Task)
            .WithMany(t => t.Reviews)
            .HasForeignKey(r => r.TaskId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(r => r.SubmittedBy)
            .WithMany()
            .HasForeignKey(r => r.SubmittedById)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne(r => r.Reviewer)
            .WithMany()
            .HasForeignKey(r => r.ReviewerId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}

public class SubtaskConfiguration : IEntityTypeConfiguration<Subtask>
{
    public void Configure(EntityTypeBuilder<Subtask> builder)
    {
        builder.ToTable("Subtasks");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).HasDefaultValueSql("gen_random_uuid()");
        builder.Property(s => s.Title).HasMaxLength(255).IsRequired();
        builder.Property(s => s.IsCompleted).HasDefaultValue(false);
        builder.Property(s => s.SortOrder).HasDefaultValue(0);
        builder.Property(s => s.CreatedAt).HasDefaultValueSql("now()");

        builder.HasOne(s => s.Task)
            .WithMany(t => t.Subtasks)
            .HasForeignKey(s => s.TaskId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(s => s.Assignee)
            .WithMany()
            .HasForeignKey(s => s.AssigneeId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}

public class TaskLabelConfiguration : IEntityTypeConfiguration<TaskLabel>
{
    public void Configure(EntityTypeBuilder<TaskLabel> builder)
    {
        builder.ToTable("TaskLabels");
        builder.HasKey(tl => new { tl.TaskId, tl.LabelId });

        builder.HasOne(tl => tl.Task)
            .WithMany(t => t.TaskLabels)
            .HasForeignKey(tl => tl.TaskId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(tl => tl.Label)
            .WithMany(l => l.TaskLabels)
            .HasForeignKey(tl => tl.LabelId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}

public class TaskDependencyConfiguration : IEntityTypeConfiguration<TaskDependency>
{
    public void Configure(EntityTypeBuilder<TaskDependency> builder)
    {
        builder.ToTable("TaskDependencies", t =>
        {
            t.HasCheckConstraint("CK_TaskDependencies_NotSelf", "\"TaskId\" <> \"DependsOnTaskId\"");
        });

        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).HasDefaultValueSql("gen_random_uuid()");
        builder.Property(d => d.DependencyType).HasConversion<byte>().HasDefaultValue(DependencyType.BlockedBy);
        builder.Property(d => d.CreatedAt).HasDefaultValueSql("now()");
        builder.HasIndex(d => new { d.TaskId, d.DependsOnTaskId }).IsUnique().HasDatabaseName("UX_TaskDependencies_Pair");

        builder.HasOne(d => d.Task)
            .WithMany(t => t.Dependencies)
            .HasForeignKey(d => d.TaskId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne(d => d.DependsOnTask)
            .WithMany(t => t.DependentOnThis)
            .HasForeignKey(d => d.DependsOnTaskId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
