using Aligno.Domain.Enums;

namespace Aligno.Application.DTOs.Admin;

public record UpdateUserStatusRequest(UserStatus Status, string? Reason = null);

public record UpdateUserRoleRequest(SystemRole SystemRole, string? Reason = null);

public record AdminCreateUserRequest(
    string FullName,
    string Email,
    string Password,
    string? JobTitle = null,
    SystemRole SystemRole = SystemRole.User);

public record AdminResetPasswordRequest(string NewPassword, string? Reason = null);

public record AdminForceLogoutRequest(string? Reason = null);

public record AdminTransferWorkspaceOwnerRequest(Guid NewOwnerUserId, string? Reason = null);

public record AdminDeleteWorkspaceRequest(string? Reason = null);

public record AdminProjectActionRequest(string? Reason = null);

public record AdminSendAnnouncementRequest(
    string Title,
    string Message,
    string Severity = "Info",
    string Audience = "AllActiveUsers",
    Guid? TargetWorkspaceId = null);

public record AdminProjectDto(
    Guid Id,
    Guid WorkspaceId,
    string WorkspaceName,
    bool IsWorkspaceDeleted,
    string Name,
    string ProjectKey,
    ProjectStatus Status,
    ProjectVisibility Visibility,
    string CreatedByName,
    int MemberCount,
    int TaskCount,
    int DoneTaskCount,
    bool IsDeleted,
    DateTime? DeletedAt,
    DateTime CreatedAt);

public record AdminProjectMemberItemDto(
    Guid UserId,
    string FullName,
    string Email,
    ProjectRole Role,
    DateTime JoinedAt);

public record AdminProjectDetailDto(
    Guid Id,
    Guid WorkspaceId,
    string WorkspaceName,
    string Name,
    string ProjectKey,
    string? Description,
    ProjectStatus Status,
    ProjectVisibility Visibility,
    string CreatedByName,
    string CreatedByEmail,
    bool IsDeleted,
    DateTime? DeletedAt,
    DateTime CreatedAt,
    int TotalTasks,
    int TodoTasks,
    int InProgressTasks,
    int InReviewTasks,
    int DoneTasks,
    int AttachmentCount,
    long AttachmentBytes,
    List<AdminProjectMemberItemDto> Members);

public record AdminAnnouncementResultDto(
    long AuditLogId,
    string Title,
    string Message,
    string Severity,
    string Audience,
    string? TargetWorkspaceName,
    int RecipientCount,
    DateTime SentAt);

public record AdminAnnouncementHistoryItemDto(
    long Id,
    string? ActorEmail,
    string Title,
    string Message,
    string Severity,
    string Audience,
    string? TargetWorkspaceName,
    int RecipientCount,
    DateTime SentAt);

public record AdminDashboardDto(
    int TotalUsers,
    int ActiveUsers,
    int PendingUsers,
    int SuspendedUsers,
    int TotalSystemAdmins,
    int TotalWorkspaces,
    int DeletedWorkspaces,
    int TotalProjects,
    int ActiveProjects,
    int ArchivedProjects,
    int DeletedProjects,
    int TotalTasks,
    int TotalTimeLogs,
    int NewUsersLast7Days,
    int TasksCompletedLast7Days,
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

public record AdminUserWorkspaceItemDto(
    Guid WorkspaceId,
    string WorkspaceName,
    WorkspaceRole Role,
    bool IsWorkspaceDeleted,
    DateTime JoinedAt);

public record AdminUserDetailDto(
    Guid Id,
    string Email,
    string FullName,
    string? JobTitle,
    string TimeZone,
    SystemRole SystemRole,
    UserStatus Status,
    DateTime? EmailVerifiedAt,
    DateTime? LastLoginAt,
    DateTime CreatedAt,
    int ActiveSessionCount,
    int AssignedTaskCount,
    List<AdminUserWorkspaceItemDto> Workspaces);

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

public record AdminWorkspaceMemberItemDto(
    Guid UserId,
    string FullName,
    string Email,
    WorkspaceRole Role,
    UserStatus UserStatus,
    DateTime JoinedAt);

public record AdminWorkspaceProjectItemDto(
    Guid ProjectId,
    string Name,
    string ProjectKey,
    ProjectStatus Status,
    ProjectVisibility Visibility,
    int MemberCount,
    int TaskCount,
    bool IsDeleted,
    DateTime CreatedAt);

public record AdminWorkspaceDetailDto(
    Guid Id,
    string Name,
    string Slug,
    string? Description,
    Guid OwnerId,
    string OwnerEmail,
    string OwnerName,
    bool IsDeleted,
    DateTime? DeletedAt,
    DateTime CreatedAt,
    List<AdminWorkspaceMemberItemDto> Members,
    List<AdminWorkspaceProjectItemDto> Projects);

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
