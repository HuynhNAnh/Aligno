using Aligno.Domain.Entities;
using Aligno.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aligno.Infrastructure.Persistence.Configurations;

public class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> builder)
    {
        builder.ToTable("Projects", t =>
        {
            t.HasCheckConstraint("CK_Projects_Dates", "\"EndDate\" IS NULL OR \"StartDate\" IS NULL OR \"EndDate\" >= \"StartDate\"");
            t.HasCheckConstraint("CK_Projects_DefaultSprintDays", "\"DefaultSprintDays\" > 0");
        });

        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).HasDefaultValueSql("gen_random_uuid()");
        builder.Property(p => p.Name).HasMaxLength(150).IsRequired();
        builder.Property(p => p.ProjectKey).HasMaxLength(10).IsRequired();
        builder.Property(p => p.Description).HasMaxLength(2000);
        builder.Property(p => p.BoardBackgroundImageUrl).HasMaxLength(2048);
        builder.Property(p => p.Visibility).HasConversion<byte>().HasDefaultValue(ProjectVisibility.Private);
        builder.Property(p => p.Status).HasConversion<byte>().HasDefaultValue(ProjectStatus.Active);
        builder.Property(p => p.DefaultSprintDays).HasDefaultValue(14);
        builder.Property(p => p.TaskSequence).HasDefaultValue(0);
        builder.Property(p => p.IsDeleted).HasDefaultValue(false);
        builder.Property(p => p.CreatedAt).HasDefaultValueSql("now()");
        builder.Property(p => p.UpdatedAt).HasDefaultValueSql("now()");

        builder.HasQueryFilter(p => !p.IsDeleted);

        builder.HasIndex(p => new { p.WorkspaceId, p.ProjectKey })
            .IsUnique()
            .HasFilter("\"IsDeleted\" = false")
            .HasDatabaseName("UX_Projects_Workspace_Key");

        builder.HasOne(p => p.Workspace)
            .WithMany(w => w.Projects)
            .HasForeignKey(p => p.WorkspaceId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne(p => p.CreatedBy)
            .WithMany()
            .HasForeignKey(p => p.CreatedById)
            .OnDelete(DeleteBehavior.NoAction);
    }
}

public class ProjectMemberConfiguration : IEntityTypeConfiguration<ProjectMember>
{
    public void Configure(EntityTypeBuilder<ProjectMember> builder)
    {
        builder.ToTable("ProjectMembers");
        builder.HasKey(pm => pm.Id);
        builder.Property(pm => pm.Id).HasDefaultValueSql("gen_random_uuid()");
        builder.Property(pm => pm.Role).HasConversion<byte>().HasDefaultValue(ProjectRole.TeamMember);
        builder.Property(pm => pm.JoinedAt).HasDefaultValueSql("now()");
        builder.HasIndex(pm => new { pm.ProjectId, pm.UserId }).IsUnique().HasDatabaseName("UX_ProjectMembers_Project_User");

        builder.HasOne(pm => pm.Project)
            .WithMany(p => p.Members)
            .HasForeignKey(pm => pm.ProjectId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne(pm => pm.User)
            .WithMany(u => u.ProjectMemberships)
            .HasForeignKey(pm => pm.UserId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}

public class BoardColumnConfiguration : IEntityTypeConfiguration<BoardColumn>
{
    public void Configure(EntityTypeBuilder<BoardColumn> builder)
    {
        builder.ToTable("BoardColumns", t =>
        {
            t.HasCheckConstraint("CK_BoardColumns_WipLimit", "\"WipLimit\" IS NULL OR \"WipLimit\" > 0");
        });

        builder.HasKey(bc => bc.Id);
        builder.Property(bc => bc.Id).HasDefaultValueSql("gen_random_uuid()");
        builder.Property(bc => bc.Name).HasMaxLength(80).IsRequired();
        builder.Property(bc => bc.ColumnCategory).HasConversion<byte>();
        builder.Property(bc => bc.IsSystemColumn).HasDefaultValue(false);
        builder.Property(bc => bc.ColorHex).HasMaxLength(7);
        builder.Property(bc => bc.CreatedAt).HasDefaultValueSql("now()");
        builder.HasIndex(bc => new { bc.ProjectId, bc.Name }).IsUnique().HasDatabaseName("UX_BoardColumns_Project_Name");

        builder.HasOne(bc => bc.Project)
            .WithMany(p => p.Columns)
            .HasForeignKey(bc => bc.ProjectId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}

public class LabelConfiguration : IEntityTypeConfiguration<Label>
{
    public void Configure(EntityTypeBuilder<Label> builder)
    {
        builder.ToTable("Labels");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Id).HasDefaultValueSql("gen_random_uuid()");
        builder.Property(l => l.Name).HasMaxLength(50).IsRequired();
        builder.Property(l => l.ColorHex).HasMaxLength(7).IsRequired();
        builder.HasIndex(l => new { l.ProjectId, l.Name }).IsUnique().HasDatabaseName("UX_Labels_Project_Name");

        builder.HasOne(l => l.Project)
            .WithMany(p => p.Labels)
            .HasForeignKey(l => l.ProjectId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
