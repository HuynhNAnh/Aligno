using Aligno.Domain.Enums;

namespace Aligno.Application.DTOs.Admin;

public record UpdateUserStatusRequest(UserStatus Status, string? Reason = null);

public record AdminDashboardDto(
    int TotalUsers,
    int ActiveUsers,
    int PendingUsers,
    int SuspendedUsers,
    int TotalWorkspaces,
    int TotalProjects,
    int ActiveProjects,
    int ArchivedProjects,
    int TotalTasks,
    int TotalTimeLogs,
    int ActiveRealtimeConnections,
    long TotalStorageBytes);

public record AdminUserDto(
    Guid Id,
    string Email,
    string FullName,
    string? JobTitle,
    SystemRole SystemRole,
    UserStatus Status,
    DateTime? EmailVerifiedAt,
    DateTime? LastLoginAt,
    DateTime CreatedAt,
    int WorkspaceCount);

public record AdminWorkspaceDto(
    Guid Id,
    string Name,
    string Slug,
    Guid OwnerId,
    string OwnerEmail,
    string OwnerName,
    int MemberCount,
    int ProjectCount,
    bool IsDeleted,
    DateTime CreatedAt);

public record SystemAuditLogDto(
    long Id,
    Guid? ActorId,
    string? ActorEmail,
    string Action,
    string? TargetEntity,
    string? TargetEntityId,
    string? IpAddress,
    string? UserAgent,
    string? MetadataJson,
    DateTime CreatedAt);
