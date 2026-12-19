using Aligno.Application.Common;
using Aligno.Application.DTOs.Workspaces;
using Aligno.Application.Interfaces;
using Aligno.Domain.Entities;
using Aligno.Domain.Enums;
using Aligno.Domain.Exceptions;
using Aligno.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aligno.Infrastructure.Services;

public class InvitationService
{
    private readonly AlignoDbContext _db;
    private readonly IPermissionService _permissions;
    private readonly IJwtTokenService _jwt;
    private readonly IEmailService _email;
    private readonly INotificationDispatcher _notifications;
    private readonly IWebHostEnvironment _env;
    private readonly IConfiguration _config;

    public InvitationService(
        AlignoDbContext db,
        IPermissionService permissions,
        IJwtTokenService jwt,
        IEmailService email,
        INotificationDispatcher notifications,
        IWebHostEnvironment env,
        IConfiguration config)
    {
        _db = db;
        _permissions = permissions;
        _jwt = jwt;
        _email = email;
        _notifications = notifications;
        _env = env;
        _config = config;
    }

    public async Task<InvitationDto> CreateInvitationAsync(Guid actorId, Guid workspaceId, CreateInvitationRequest req, CancellationToken ct = default)
    {
        var access = await _permissions.EnsureWorkspaceRoleAsync(actorId, workspaceId, WorkspaceRole.Admin, ct);

        if (req.WorkspaceRole == WorkspaceRole.Owner)
        {
            throw new ValidationAppException("Không thể gửi lời mời trực tiếp với vai trò Owner.");
        }

        Project? project = null;
        if (req.ProjectId.HasValue)
        {
            project = await _db.Projects.FirstOrDefaultAsync(p => p.Id == req.ProjectId.Value && p.WorkspaceId == workspaceId, ct)
                      ?? throw new NotFoundException("Dự án mục tiêu không tồn tại trong Workspace này.");
        }

        var email = req.Email.Trim().ToLowerInvariant();
        var rawToken = _jwt.GenerateSecureRandomToken(32);
        var now = DateTime.UtcNow;

        var inviter = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == actorId, ct);
        var existingUser = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Email == email, ct);

        // If the invited user is ALREADY an active member of this Workspace and a target Project was selected,
        // enroll them into the project immediately so they appear right away without needing a second invite link.
        var alreadyInWorkspace = existingUser is not null && await _db.WorkspaceMembers.AsNoTracking()
            .AnyAsync(wm => wm.WorkspaceId == workspaceId && wm.UserId == existingUser.Id && wm.IsActive, ct);

        if (alreadyInWorkspace && project is not null && existingUser is not null)
        {
            var desiredRole = req.ProjectRole ?? ProjectRole.TeamMember;
            var existingPrjMember = await _db.ProjectMembers
                .FirstOrDefaultAsync(pm => pm.ProjectId == project.Id && pm.UserId == existingUser.Id, ct);
            if (existingPrjMember is null)
            {
                _db.ProjectMembers.Add(new ProjectMember
                {
                    ProjectId = project.Id,
                    UserId = existingUser.Id,
                    Role = desiredRole,
                    JoinedAt = now
                });
            }
            else
            {
                existingPrjMember.Role = desiredRole;
            }

            var autoAccepted = new WorkspaceInvitation
            {
                WorkspaceId = workspaceId,
                ProjectId = project.Id,
                Email = email,
                WorkspaceRole = req.WorkspaceRole,
                ProjectRole = desiredRole,
                TokenHash = _jwt.HashToken(rawToken),
                Status = InvitationStatus.Accepted,
                InvitedById = actorId,
                ExpiresAt = now.AddDays(7),
                RespondedAt = now,
                CreatedAt = now
            };
            _db.WorkspaceInvitations.Add(autoAccepted);
            await _db.SaveChangesAsync(ct);

            return new InvitationDto(
                autoAccepted.Id,
                workspaceId,
                access.Workspace.Name,
                project.Id,
                project.Name,
                autoAccepted.Email,
                autoAccepted.WorkspaceRole,
                autoAccepted.ProjectRole,
                autoAccepted.Status,
                inviter.FullName,
                autoAccepted.ExpiresAt,
                autoAccepted.CreatedAt,
                null);
        }

        var invitation = new WorkspaceInvitation
        {
            WorkspaceId = workspaceId,
            ProjectId = project?.Id,
            Email = email,
            WorkspaceRole = req.WorkspaceRole,
            ProjectRole = project is not null ? (req.ProjectRole ?? ProjectRole.TeamMember) : null,
            TokenHash = _jwt.HashToken(rawToken),
            Status = InvitationStatus.Pending,
            InvitedById = actorId,
            ExpiresAt = now.AddDays(7), // BR-12: 7 days expiry
            CreatedAt = now
        };

        _db.WorkspaceInvitations.Add(invitation);
        await _db.SaveChangesAsync(ct);

        var baseUrl = _config["Email:FrontendBaseUrl"] ?? "http://localhost:5039";
        await _email.SendAsync(
            email,
            $"[Aligno] Lời mời tham gia Workspace {access.Workspace.Name}",
            $"<p>{System.Net.WebUtility.HtmlEncode(inviter.FullName)} đã mời bạn tham gia <b>{System.Net.WebUtility.HtmlEncode(access.Workspace.Name)}</b>.</p><p><a href='{baseUrl}/app/?invite={rawToken}'>Chấp nhận lời mời</a> (Token: <code>{rawToken}</code>)</p>",
            ct);

        if (existingUser is not null)
        {
            await _notifications.NotifyAsync(
                existingUser.Id,
                NotificationEventType.Invitation,
                $"Lời mời tham gia {access.Workspace.Name}",
                project is not null
                    ? $"{inviter.FullName} đã mời bạn vào Team {access.Workspace.Name} · Dự án {project.Name}."
                    : $"{inviter.FullName} đã mời bạn tham gia Team {access.Workspace.Name}.",
                $"/invite-id/{invitation.Id}",
                workspaceId,
                project?.Id,
                null,
                ct);
        }

        return new InvitationDto(
            invitation.Id,
            workspaceId,
            access.Workspace.Name,
            project?.Id,
            project?.Name,
            invitation.Email,
            invitation.WorkspaceRole,
            invitation.ProjectRole,
            invitation.Status,
            inviter.FullName,
            invitation.ExpiresAt,
            invitation.CreatedAt,
            ShouldExposeInlineToken() ? rawToken : null);
    }

    public async Task<List<InvitationDto>> GetWorkspaceInvitationsAsync(Guid actorId, Guid workspaceId, CancellationToken ct = default)
    {
        await _permissions.EnsureWorkspaceRoleAsync(actorId, workspaceId, WorkspaceRole.Admin, ct);

        return await _db.WorkspaceInvitations.AsNoTracking()
            .Where(i => i.WorkspaceId == workspaceId)
            .Include(i => i.Workspace)
            .Include(i => i.Project)
            .Include(i => i.InvitedBy)
            .OrderByDescending(i => i.CreatedAt)
            .Select(i => new InvitationDto(
                i.Id,
                i.WorkspaceId,
                i.Workspace.Name,
                i.ProjectId,
                i.Project != null ? i.Project.Name : null,
                i.Email,
                i.WorkspaceRole,
                i.ProjectRole,
                i.Status == InvitationStatus.Pending && i.ExpiresAt < DateTime.UtcNow ? InvitationStatus.Expired : i.Status,
                i.InvitedBy.FullName,
                i.ExpiresAt,
                i.CreatedAt,
                null))
            .ToListAsync(ct);
    }

    public async Task RevokeInvitationAsync(Guid actorId, Guid workspaceId, Guid invitationId, CancellationToken ct = default)
    {
        await _permissions.EnsureWorkspaceRoleAsync(actorId, workspaceId, WorkspaceRole.Admin, ct);

        var invitation = await _db.WorkspaceInvitations
            .FirstOrDefaultAsync(i => i.Id == invitationId && i.WorkspaceId == workspaceId, ct)
            ?? throw new NotFoundException("Không tìm thấy lời mời.");

        if (invitation.Status != InvitationStatus.Pending)
        {
            throw new ConflictException("Chỉ có thể thu hồi lời mời đang ở trạng thái Pending.");
        }

        invitation.Status = InvitationStatus.Revoked;
        invitation.RespondedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
    }

    public async Task<InvitationDto> PreviewInvitationAsync(string rawToken, CancellationToken ct = default)
    {
        var hash = _jwt.HashToken(rawToken.Trim());
        var i = await _db.WorkspaceInvitations.AsNoTracking()
            .Include(x => x.Workspace)
            .Include(x => x.Project)
            .Include(x => x.InvitedBy)
            .FirstOrDefaultAsync(x => x.TokenHash == hash, ct)
            ?? throw new NotFoundException("Lời mời không tồn tại.", ErrorCodes.TokenInvalid);

        var effectiveStatus = i.Status == InvitationStatus.Pending && i.ExpiresAt < DateTime.UtcNow
            ? InvitationStatus.Expired
            : i.Status;

        return new InvitationDto(
            i.Id, i.WorkspaceId, i.Workspace.Name, i.ProjectId, i.Project?.Name,
            i.Email, i.WorkspaceRole, i.ProjectRole, effectiveStatus,
            i.InvitedBy.FullName, i.ExpiresAt, i.CreatedAt);
    }

    public async Task<List<InvitationDto>> GetMyPendingInvitationsAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct)
                   ?? throw new NotFoundException("Không tìm thấy tài khoản.");

        var now = DateTime.UtcNow;
        var emailLower = user.Email.Trim().ToLowerInvariant();

        var list = await _db.WorkspaceInvitations.AsNoTracking()
            .Include(i => i.Workspace)
            .Include(i => i.Project)
            .Include(i => i.InvitedBy)
            .Where(i => i.Email.ToLower() == emailLower && i.Status == InvitationStatus.Pending && i.ExpiresAt >= now)
            .OrderByDescending(i => i.CreatedAt)
            .ToListAsync(ct);

        return list.Select(i => new InvitationDto(
            i.Id, i.WorkspaceId, i.Workspace.Name, i.ProjectId, i.Project?.Name,
            i.Email, i.WorkspaceRole, i.ProjectRole, i.Status,
            i.InvitedBy.FullName, i.ExpiresAt, i.CreatedAt)).ToList();
    }

    public async Task<InvitationDto> AcceptInvitationAsync(Guid userId, string rawToken, CancellationToken ct = default)
    {
        var hash = _jwt.HashToken(rawToken.Trim());
        var invitation = await _db.WorkspaceInvitations
            .Include(x => x.Workspace)
            .Include(x => x.Project)
            .Include(x => x.InvitedBy)
            .FirstOrDefaultAsync(x => x.TokenHash == hash, ct)
            ?? throw new NotFoundException("Lời mời không tồn tại.", ErrorCodes.TokenInvalid);

        return await AcceptInvitationCoreAsync(userId, invitation, ct);
    }

    public async Task<InvitationDto> AcceptInvitationByIdAsync(Guid userId, Guid invitationId, CancellationToken ct = default)
    {
        var invitation = await _db.WorkspaceInvitations
            .Include(x => x.Workspace)
            .Include(x => x.Project)
            .Include(x => x.InvitedBy)
            .FirstOrDefaultAsync(x => x.Id == invitationId, ct)
            ?? throw new NotFoundException("Lời mời không tồn tại.", ErrorCodes.TokenInvalid);

        return await AcceptInvitationCoreAsync(userId, invitation, ct);
    }

    private async Task<InvitationDto> AcceptInvitationCoreAsync(Guid userId, WorkspaceInvitation invitation, CancellationToken ct)
    {
        if (invitation.Status != InvitationStatus.Pending || invitation.ExpiresAt < DateTime.UtcNow)
        {
            if (invitation.Status == InvitationStatus.Pending && invitation.ExpiresAt < DateTime.UtcNow)
            {
                invitation.Status = InvitationStatus.Expired;
                await _db.SaveChangesAsync(ct);
            }
            throw new ConflictException("Lời mời đã hết hạn, đã được sử dụng hoặc đã bị thu hồi (BR-12).", ErrorCodes.TokenInvalid);
        }

        var user = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == userId, ct);
        if (!string.Equals(user.Email, invitation.Email, StringComparison.OrdinalIgnoreCase))
        {
            throw new ForbiddenException("Email tài khoản hiện tại không khớp với email được mời.");
        }

        var now = DateTime.UtcNow;
        var wsMember = await _db.WorkspaceMembers
            .FirstOrDefaultAsync(m => m.WorkspaceId == invitation.WorkspaceId && m.UserId == userId, ct);

        if (wsMember is null)
        {
            _db.WorkspaceMembers.Add(new WorkspaceMember
            {
                WorkspaceId = invitation.WorkspaceId,
                UserId = userId,
                Role = invitation.WorkspaceRole,
                IsActive = true,
                JoinedAt = now
            });
        }
        else
        {
            wsMember.IsActive = true;
            if (invitation.WorkspaceRole < wsMember.Role)
            {
                wsMember.Role = invitation.WorkspaceRole;
            }
        }

        if (invitation.ProjectId.HasValue)
        {
            var prjMember = await _db.ProjectMembers
                .FirstOrDefaultAsync(pm => pm.ProjectId == invitation.ProjectId.Value && pm.UserId == userId, ct);

            if (prjMember is null)
            {
                _db.ProjectMembers.Add(new ProjectMember
                {
                    ProjectId = invitation.ProjectId.Value,
                    UserId = userId,
                    Role = invitation.ProjectRole ?? ProjectRole.TeamMember,
                    JoinedAt = now
                });
            }
        }

        // Also auto-enroll the new workspace member into all Workspace-visible active projects in this workspace
        var workspaceVisibleProjectIds = await _db.Projects.AsNoTracking()
            .Where(p => p.WorkspaceId == invitation.WorkspaceId && p.Visibility == ProjectVisibility.Workspace && p.Status == ProjectStatus.Active)
            .Select(p => p.Id)
            .ToListAsync(ct);

        if (workspaceVisibleProjectIds.Count > 0)
        {
            var alreadyEnrolled = await _db.ProjectMembers.AsNoTracking()
                .Where(pm => workspaceVisibleProjectIds.Contains(pm.ProjectId) && pm.UserId == userId)
                .Select(pm => pm.ProjectId)
                .ToListAsync(ct);
            var enrolledSet = alreadyEnrolled.ToHashSet();
            if (invitation.ProjectId.HasValue) enrolledSet.Add(invitation.ProjectId.Value);

            var defaultRole = invitation.WorkspaceRole is WorkspaceRole.Owner or WorkspaceRole.Admin
                ? ProjectRole.ProjectManager
                : ProjectRole.TeamMember;

            foreach (var pid in workspaceVisibleProjectIds)
            {
                if (enrolledSet.Contains(pid)) continue;
                _db.ProjectMembers.Add(new ProjectMember
                {
                    ProjectId = pid,
                    UserId = userId,
                    Role = defaultRole,
                    JoinedAt = now
                });
            }
        }

        invitation.Status = InvitationStatus.Accepted;
        invitation.RespondedAt = now;

        // Mark matching invitation notifications as read automatically
        await _db.Notifications
            .Where(n => n.RecipientId == userId && n.WorkspaceId == invitation.WorkspaceId && n.EventType == NotificationEventType.Invitation && !n.IsRead)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true).SetProperty(n => n.ReadAt, now), ct);

        await _db.SaveChangesAsync(ct);

        if (invitation.InvitedById != userId)
        {
            await _notifications.NotifyAsync(
                invitation.InvitedById,
                NotificationEventType.Invitation,
                $"{user.FullName} đã tham gia {invitation.Workspace.Name}",
                invitation.Project is not null
                    ? $"{user.FullName} đã chấp nhận lời mời vào Team {invitation.Workspace.Name} · Dự án {invitation.Project.Name}."
                    : $"{user.FullName} đã chấp nhận lời mời gia nhập Team {invitation.Workspace.Name}.",
                $"/workspaces/{invitation.WorkspaceId}",
                invitation.WorkspaceId,
                invitation.ProjectId,
                null,
                ct);
        }

        return new InvitationDto(
            invitation.Id, invitation.WorkspaceId, invitation.Workspace.Name,
            invitation.ProjectId, invitation.Project?.Name,
            invitation.Email, invitation.WorkspaceRole, invitation.ProjectRole,
            invitation.Status, invitation.InvitedBy.FullName, invitation.ExpiresAt, invitation.CreatedAt);
    }

    public async Task DeclineInvitationAsync(Guid userId, string rawToken, CancellationToken ct = default)
    {
        var hash = _jwt.HashToken(rawToken.Trim());
        var invitation = await _db.WorkspaceInvitations
            .Include(x => x.Workspace)
            .FirstOrDefaultAsync(x => x.TokenHash == hash, ct)
            ?? throw new NotFoundException("Lời mời không tồn tại.", ErrorCodes.TokenInvalid);

        await DeclineInvitationCoreAsync(userId, invitation, ct);
    }

    public async Task DeclineInvitationByIdAsync(Guid userId, Guid invitationId, CancellationToken ct = default)
    {
        var invitation = await _db.WorkspaceInvitations
            .Include(x => x.Workspace)
            .FirstOrDefaultAsync(x => x.Id == invitationId, ct)
            ?? throw new NotFoundException("Lời mời không tồn tại.", ErrorCodes.TokenInvalid);

        await DeclineInvitationCoreAsync(userId, invitation, ct);
    }

    private async Task DeclineInvitationCoreAsync(Guid userId, WorkspaceInvitation invitation, CancellationToken ct)
    {
        var user = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == userId, ct);
        if (!string.Equals(user.Email, invitation.Email, StringComparison.OrdinalIgnoreCase))
        {
            throw new ForbiddenException("Email tài khoản hiện tại không khớp với email được mời.");
        }

        if (invitation.Status != InvitationStatus.Pending)
        {
            throw new ConflictException("Lời mời này không còn ở trạng thái Pending.");
        }

        var now = DateTime.UtcNow;
        invitation.Status = InvitationStatus.Declined;
        invitation.RespondedAt = now;

        await _db.Notifications
            .Where(n => n.RecipientId == userId && n.WorkspaceId == invitation.WorkspaceId && n.EventType == NotificationEventType.Invitation && !n.IsRead)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true).SetProperty(n => n.ReadAt, now), ct);

        await _db.SaveChangesAsync(ct);

        if (invitation.InvitedById != userId)
        {
            await _notifications.NotifyAsync(
                invitation.InvitedById,
                NotificationEventType.Invitation,
                $"{user.FullName} đã từ chối lời mời",
                $"{user.FullName} đã từ chối lời mời gia nhập Team {invitation.Workspace.Name}.",
                $"/workspaces/{invitation.WorkspaceId}",
                invitation.WorkspaceId,
                invitation.ProjectId,
                null,
                ct);
        }
    }

    private bool ShouldExposeInlineToken() =>
        _env.IsDevelopment() ||
        (string.IsNullOrWhiteSpace(_config["Email:SmtpHost"]) && _config.GetValue("Email:ExposeInlineTokensWhenNoSmtp", true));
}
