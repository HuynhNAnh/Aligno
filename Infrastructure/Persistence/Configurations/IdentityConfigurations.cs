using Aligno.Domain.Entities;
using Aligno.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Aligno.Infrastructure.Persistence.Configurations;

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("Users");
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(u => u.Email).HasMaxLength(255).IsRequired();
        builder.HasIndex(u => u.Email).IsUnique().HasDatabaseName("UX_Users_Email");
        builder.Property(u => u.PasswordHash).HasMaxLength(500).IsRequired();
        builder.Property(u => u.FullName).HasMaxLength(150).IsRequired();
        builder.Property(u => u.AvatarUrl).HasMaxLength(500);
        builder.Property(u => u.JobTitle).HasMaxLength(100);
        builder.Property(u => u.TimeZone).HasMaxLength(64).IsRequired().HasDefaultValue("Asia/Ho_Chi_Minh");
        builder.Property(u => u.SystemRole).HasConversion<byte>().HasDefaultValue(SystemRole.User);
        builder.Property(u => u.Status).HasConversion<byte>().HasDefaultValue(UserStatus.PendingVerification);
        builder.Property(u => u.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(u => u.UpdatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
    }
}

public class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("RefreshTokens");
        builder.HasKey(rt => rt.Id);
        builder.Property(rt => rt.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(rt => rt.TokenHash).HasMaxLength(255).IsRequired();
        builder.HasIndex(rt => rt.TokenHash).IsUnique().HasDatabaseName("UX_RefreshTokens_TokenHash");
        builder.Property(rt => rt.DeviceInfo).HasMaxLength(255);
        builder.Property(rt => rt.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");

        builder.HasOne(rt => rt.User)
            .WithMany(u => u.RefreshTokens)
            .HasForeignKey(rt => rt.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class UserVerificationTokenConfiguration : IEntityTypeConfiguration<UserVerificationToken>
{
    public void Configure(EntityTypeBuilder<UserVerificationToken> builder)
    {
        builder.ToTable("UserVerificationTokens");
        builder.HasKey(vt => vt.Id);
        builder.Property(vt => vt.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(vt => vt.TokenHash).HasMaxLength(255).IsRequired();
        builder.HasIndex(vt => vt.TokenHash).IsUnique().HasDatabaseName("UX_UserVerificationTokens_TokenHash");
        builder.Property(vt => vt.TokenType).HasConversion<byte>();
        builder.Property(vt => vt.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");

        builder.HasOne(vt => vt.User)
            .WithMany(u => u.VerificationTokens)
            .HasForeignKey(vt => vt.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class NotificationPreferenceConfiguration : IEntityTypeConfiguration<NotificationPreference>
{
    public void Configure(EntityTypeBuilder<NotificationPreference> builder)
    {
        builder.ToTable("NotificationPreferences");
        builder.HasKey(np => np.Id);
        builder.Property(np => np.Id).HasDefaultValueSql("NEWSEQUENTIALID()");
        builder.Property(np => np.EventType).HasConversion<byte>();
        builder.Property(np => np.EnableInApp).HasDefaultValue(true);
        builder.Property(np => np.EnableEmail).HasDefaultValue(true);
        builder.HasIndex(np => new { np.UserId, np.EventType }).IsUnique().HasDatabaseName("UX_NotificationPreferences_User_Event");

        builder.HasOne(np => np.User)
            .WithMany(u => u.NotificationPreferences)
            .HasForeignKey(np => np.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
