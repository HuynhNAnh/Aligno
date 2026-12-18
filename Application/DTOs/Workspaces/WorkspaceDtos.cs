using Aligno.Domain.Enums;

namespace Aligno.Application.DTOs.Workspaces;

public record CreateWorkspaceRequest(string Name, string? Slug = null, string? Description = null, string? LogoUrl = null);
public record UpdateWorkspaceRequest(string Name, string? Description = null, string? LogoUrl = null);
public record TransferOwnershipRequest(Guid NewOwnerUserId);
public record UpdateWorkspaceMemberRoleRequest(WorkspaceRole Role);

public record CreateInvitationRequest(
    string Email,
    WorkspaceRole WorkspaceRole = WorkspaceRole.Member,
    Guid? ProjectId = null,
    ProjectRole? ProjectRole = null);

public record WorkspaceDto(
    Guid Id,
    string Name,
    string Slug,
    string? Description,
    string? LogoUrl,
    Guid OwnerId,
    string OwnerName,
    WorkspaceRole CurrentUserRole,
    int MemberCount,
    int ProjectCount,
    DateTime CreatedAt);

public record WorkspaceMemberDto(
    Guid UserId,
    string Email,
    string FullName,
    string? AvatarUrl,
    string? JobTitle,
    WorkspaceRole Role,
    bool IsActive,
    DateTime JoinedAt);

public record InvitationDto(
    Guid Id,
    Guid WorkspaceId,
    string WorkspaceName,
    Guid? ProjectId,
    string? ProjectName,
    string Email,
    WorkspaceRole WorkspaceRole,
    ProjectRole? ProjectRole,
    InvitationStatus Status,
    string InvitedByName,
    DateTime ExpiresAt,
    DateTime CreatedAt,
    string? DebugInviteToken = null);
