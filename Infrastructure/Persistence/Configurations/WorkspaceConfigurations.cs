using Aligno.Domain.Entities;
using Aligno.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aligno.Infrastructure.Persistence.Configurations;

public class WorkspaceConfiguration : IEntityTypeConfiguration<Workspace>
{
    public void Configure(EntityTypeBuilder<Workspace> builder)
    {
        builder.ToTable("Workspaces");
        builder.HasKey(w => w.Id);
        builder.Property(w => w.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(w => w.Name).HasMaxLength(150).IsRequired();
        builder.Property(w => w.Slug).HasMaxLength(100).IsRequired();
        builder.HasIndex(w => w.Slug).IsUnique().HasDatabaseName("UX_Workspaces_Slug");
        builder.Property(w => w.Description).HasMaxLength(1000);
        builder.Property(w => w.LogoUrl).HasMaxLength(500);
        builder.Property(w => w.IsDeleted).HasDefaultValue(false);
        builder.Property(w => w.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(w => w.UpdatedAt).HasDefaultValueSql("SYSUTCDATETIME()");

        builder.HasQueryFilter(w => !w.IsDeleted);

        builder.HasOne(w => w.Owner)
            .WithMany()
            .HasForeignKey(w => w.OwnerId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}

public class WorkspaceMemberConfiguration : IEntityTypeConfiguration<WorkspaceMember>
{
    public void Configure(EntityTypeBuilder<WorkspaceMember> builder)
    {
        builder.ToTable("WorkspaceMembers");
        builder.HasKey(wm => wm.Id);
        builder.Property(wm => wm.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(wm => wm.Role).HasConversion<byte>().HasDefaultValue(WorkspaceRole.Member);
        builder.Property(wm => wm.IsActive).HasDefaultValue(true);
        builder.Property(wm => wm.JoinedAt).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.HasIndex(wm => new { wm.WorkspaceId, wm.UserId }).IsUnique().HasDatabaseName("UX_WorkspaceMembers_Workspace_User");

        builder.HasOne(wm => wm.Workspace)
            .WithMany(w => w.Members)
            .HasForeignKey(wm => wm.WorkspaceId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne(wm => wm.User)
            .WithMany(u => u.WorkspaceMemberships)
            .HasForeignKey(wm => wm.UserId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}

public class WorkspaceInvitationConfiguration : IEntityTypeConfiguration<WorkspaceInvitation>
{
    public void Configure(EntityTypeBuilder<WorkspaceInvitation> builder)
    {
        builder.ToTable("WorkspaceInvitations");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(i => i.Email).HasMaxLength(255).IsRequired();
        builder.Property(i => i.WorkspaceRole).HasConversion<byte>().HasDefaultValue(WorkspaceRole.Member);
        builder.Property(i => i.ProjectRole).HasConversion<byte?>();
        builder.Property(i => i.TokenHash).HasMaxLength(255).IsRequired();
        builder.HasIndex(i => i.TokenHash).IsUnique().HasDatabaseName("UX_WorkspaceInvitations_TokenHash");
        builder.Property(i => i.Status).HasConversion<byte>().HasDefaultValue(InvitationStatus.Pending);
        builder.Property(i => i.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");

        builder.HasOne(i => i.Workspace)
            .WithMany(w => w.Invitations)
            .HasForeignKey(i => i.WorkspaceId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne(i => i.Project)
            .WithMany()
            .HasForeignKey(i => i.ProjectId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne(i => i.InvitedBy)
            .WithMany()
            .HasForeignKey(i => i.InvitedById)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
