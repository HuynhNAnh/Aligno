using Aligno.Domain.Entities;
using Aligno.Domain.Enums;

namespace Aligno.Application.Interfaces;

public interface ICurrentUserService
{
    Guid? UserId { get; }
    Guid RequiredUserId { get; }
    string? Email { get; }
    SystemRole SystemRole { get; }
    bool IsAuthenticated { get; }
    string? IpAddress { get; }
    string? UserAgent { get; }
}

public record TokenPair(string AccessToken, DateTime AccessTokenExpiresAt, string RefreshToken, DateTime RefreshTokenExpiresAt);

public interface IJwtTokenService
{
    TokenPair GenerateTokens(User user);
    string HashToken(string rawToken);
    string GenerateSecureRandomToken(int byteLength = 48);
}

public record WorkspaceAccessContext(Workspace Workspace, WorkspaceRole Role);

public record ProjectAccessContext(
    Project Project,
    WorkspaceRole? WorkspaceRole,
    ProjectRole EffectiveProjectRole,
    bool IsWorkspaceAdminOrOwner)
{
    public bool IsPmOrAbove => EffectiveProjectRole == ProjectRole.ProjectManager || IsWorkspaceAdminOrOwner;
    public bool IsMemberOrAbove => EffectiveProjectRole <= ProjectRole.TeamMember || IsWorkspaceAdminOrOwner;
}

public interface IPermissionService
{
    Task EnsureSystemAdminAsync(Guid userId, CancellationToken ct = default);
    Task<WorkspaceAccessContext> EnsureWorkspaceRoleAsync(Guid userId, Guid workspaceId, WorkspaceRole maxAllowedRole = WorkspaceRole.Member, CancellationToken ct = default);
    Task<ProjectAccessContext> EnsureProjectRoleAsync(Guid userId, Guid projectId, ProjectRole maxAllowedRole = ProjectRole.Viewer, bool requireWrite = false, CancellationToken ct = default);
    Task<bool> CanViewProjectAsync(Guid userId, Guid projectId, CancellationToken ct = default);
    void InvalidateUserStatusCache(Guid userId);
}

public record StoredFileResult(string StoredPath, string ContentType, long FileSizeBytes);

public interface IFileStorageService
{
    Task<StoredFileResult> SaveTaskAttachmentAsync(Guid projectId, Guid taskId, IFormFile file, CancellationToken ct = default);
    Task<string> SaveUserAvatarAsync(Guid userId, IFormFile file, CancellationToken ct = default);
    Task<(Stream Content, string ContentType)> OpenReadAsync(string storedPath, string contentType, CancellationToken ct = default);
    Task DeleteAsync(string storedPath, CancellationToken ct = default);
    long CalculateTotalStorageBytes();
}

public interface IEmailService
{
    Task SendAsync(string toEmail, string subject, string htmlBody, CancellationToken ct = default);
}

public interface IRealtimeNotifier
{
    Task SendToProjectAsync(Guid projectId, string eventName, object payload, CancellationToken ct = default);
    Task SendToTaskAsync(Guid taskId, string eventName, object payload, CancellationToken ct = default);
    Task SendToUserAsync(Guid userId, string eventName, object payload, CancellationToken ct = default);
}

public interface INotificationDispatcher
{
    Task NotifyAsync(
        Guid recipientId,
        NotificationEventType eventType,
        string title,
        string message,
        string? actionUrl = null,
        Guid? workspaceId = null,
        Guid? projectId = null,
        Guid? taskId = null,
        CancellationToken ct = default);
}

public record ExportedFile(byte[] Content, string ContentType, string FileName);

public interface IReportExportService
{
    Task<ExportedFile> ExportProjectReportAsync(Guid projectId, string format, CancellationToken ct = default);
}
