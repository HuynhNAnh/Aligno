using System.Text.Json;
using Aligno.Domain.Entities;
using Aligno.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Aligno.Infrastructure.Persistence;

public static class AdminBootstrapSeeder
{
    public static async Task EnsureSystemAdminAsync(
        AlignoDbContext db,
        IConfiguration config,
        ILogger logger,
        CancellationToken ct = default)
    {
        if (!config.GetValue("AdminBootstrap:Enabled", true))
        {
            return;
        }

        var email = (config["AdminBootstrap:Email"] ?? "admin@aligno.vn").Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(email))
        {
            return;
        }

        var exists = await db.Users.AsNoTracking().AnyAsync(u => u.Email == email, ct);
        if (exists)
        {
            return;
        }

        var password = config["AdminBootstrap:Password"];
        if (string.IsNullOrWhiteSpace(password))
        {
            password = "Admin@Aligno2026!";
        }

        var fullName = (config["AdminBootstrap:FullName"] ?? "Quản trị viên Hệ thống").Trim();
        var now = DateTime.UtcNow;

        var admin = new User
        {
            Email = email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
            FullName = string.IsNullOrWhiteSpace(fullName) ? "Quản trị viên Hệ thống" : fullName,
            JobTitle = "System Administrator",
            SystemRole = SystemRole.SystemAdmin,
            Status = UserStatus.Active,
            EmailVerifiedAt = now,
            CreatedAt = now,
            UpdatedAt = now
        };

        db.Users.Add(admin);

        foreach (var eventType in Enum.GetValues<NotificationEventType>())
        {
            db.NotificationPreferences.Add(new NotificationPreference
            {
                User = admin,
                EventType = eventType,
                EnableInApp = true,
                EnableEmail = true
            });
        }

        db.SystemAuditLogs.Add(new SystemAuditLog
        {
            Actor = admin,
            Action = "SYSTEM_ADMIN_BOOTSTRAPPED",
            TargetEntity = "User",
            TargetEntityId = email,
            MetadataJson = JsonSerializer.Serialize(new { email, source = "AdminBootstrapSeeder" }),
            CreatedAt = now
        });

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Bootstrapped initial System Admin account: {Email}", email);
    }
}
