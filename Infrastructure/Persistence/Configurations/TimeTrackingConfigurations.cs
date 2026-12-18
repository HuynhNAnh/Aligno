using Aligno.Domain.Entities;
using Aligno.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aligno.Infrastructure.Persistence.Configurations;

public class ActiveTimerConfiguration : IEntityTypeConfiguration<ActiveTimer>
{
    public void Configure(EntityTypeBuilder<ActiveTimer> builder)
    {
        builder.ToTable("ActiveTimers");
        builder.HasKey(at => at.Id);
        builder.Property(at => at.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(at => at.StartedAt).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(at => at.AccumulatedSeconds).HasDefaultValue(0);
        builder.Property(at => at.IsPaused).HasDefaultValue(false);
        builder.Property(at => at.Note).HasMaxLength(500);
        builder.Property(at => at.AutoPausedBySystem).HasDefaultValue(false);

        // BR-07: Maximum 1 Active Work Timer per User
        builder.HasIndex(at => at.UserId).IsUnique().HasDatabaseName("UX_ActiveTimers_UserId");

        builder.HasOne(at => at.User)
            .WithOne(u => u.ActiveTimer)
            .HasForeignKey<ActiveTimer>(at => at.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(at => at.Task)
            .WithMany(t => t.ActiveTimers)
            .HasForeignKey(at => at.TaskId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}

public class TimeLogConfiguration : IEntityTypeConfiguration<TimeLog>
{
    public void Configure(EntityTypeBuilder<TimeLog> builder)
    {
        builder.ToTable("TimeLogs", t =>
        {
            t.HasCheckConstraint("CK_TimeLogs_DurationMinutes", "[DurationMinutes] > 0");
        });

        builder.HasKey(tl => tl.Id);
        builder.Property(tl => tl.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(tl => tl.Description).HasMaxLength(1000);
        builder.Property(tl => tl.Source).HasConversion<byte>().HasDefaultValue(TimeLogSource.Manual);
        builder.Property(tl => tl.IsLocked).HasDefaultValue(false);
        builder.Property(tl => tl.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(tl => tl.UpdatedAt).HasDefaultValueSql("SYSUTCDATETIME()");

        builder.HasIndex(tl => new { tl.UserId, tl.WorkDate })
            .IncludeProperties(tl => new { tl.TaskId, tl.SprintId, tl.DurationMinutes })
            .HasDatabaseName("IX_TimeLogs_User_WorkDate");

        builder.HasIndex(tl => new { tl.SprintId, tl.TaskId })
            .IncludeProperties(tl => new { tl.UserId, tl.DurationMinutes })
            .HasDatabaseName("IX_TimeLogs_Sprint_Task");

        builder.HasOne(tl => tl.Task)
            .WithMany(t => t.TimeLogs)
            .HasForeignKey(tl => tl.TaskId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne(tl => tl.Sprint)
            .WithMany()
            .HasForeignKey(tl => tl.SprintId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne(tl => tl.User)
            .WithMany()
            .HasForeignKey(tl => tl.UserId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
