using System.Text;
using System.Text.Json;
using Aligno.Application.Common;
using Aligno.Application.DTOs.Admin;
using Aligno.Application.Interfaces;
using Aligno.Domain.Entities;
using Aligno.Domain.Enums;
using Aligno.Domain.Exceptions;
using Aligno.Infrastructure.Persistence;
using Aligno.Infrastructure.Realtime;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;

namespace Aligno.Infrastructure.Services;

public class AdminService
{
    private readonly AlignoDbContext _db;
    private readonly IPermissionService _permissions;
    private readonly IRealtimeNotifier _realtime;
    private readonly IFileStorageService _storage;
    private readonly PresenceTracker _presence;
    private readonly ICurrentUserService _currentUser;

    public AdminService(
        AlignoDbContext db,
        IPermissionService permissions,
        IRealtimeNotifier realtime,
        IFileStorageService storage,
        PresenceTracker presence,
        ICurrentUserService currentUser)
    {
        _db = db;
        _permissions = permissions;
        _realtime = realtime;
        _storage = storage;
        _presence = presence;
        _currentUser = currentUser;
    }

    public async Task<AdminDashboardDto> GetDashboardAsync(Guid actorId, CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        var sevenDaysAgo = DateTime.UtcNow.AddDays(-7);

        var totalUsers = await _db.Users.AsNoTracking().CountAsync(ct);
        var activeUsers = await _db.Users.AsNoTracking().CountAsync(u => u.Status == UserStatus.Active, ct);
        var pendingUsers = await _db.Users.AsNoTracking().CountAsync(u => u.Status == UserStatus.PendingVerification, ct);
        var suspendedUsers = await _db.Users.AsNoTracking().CountAsync(u => u.Status == UserStatus.Suspended, ct);
        var totalSystemAdmins = await _db.Users.AsNoTracking()
            .CountAsync(u => u.SystemRole == SystemRole.SystemAdmin && u.Status == UserStatus.Active, ct);

        var totalWorkspaces = await _db.Workspaces.AsNoTracking().CountAsync(ct);
        var deletedWorkspaces = await _db.Workspaces.IgnoreQueryFilters().AsNoTracking()
            .CountAsync(w => w.IsDeleted, ct);

        var totalProjects = await _db.Projects.AsNoTracking().CountAsync(ct);
        var activeProjects = await _db.Projects.AsNoTracking().CountAsync(p => p.Status == ProjectStatus.Active, ct);
        var archivedProjects = await _db.Projects.AsNoTracking().CountAsync(p => p.Status == ProjectStatus.Archived, ct);
        var deletedProjects = await _db.Projects.IgnoreQueryFilters().AsNoTracking()
            .CountAsync(p => p.IsDeleted, ct);

        var totalTasks = await _db.Tasks.AsNoTracking().CountAsync(ct);
        var totalTimeLogs = await _db.TimeLogs.AsNoTracking().CountAsync(ct);

        var newUsersLast7Days = await _db.Users.AsNoTracking()
            .CountAsync(u => u.CreatedAt >= sevenDaysAgo, ct);
        var tasksCompletedLast7Days = await _db.Tasks.AsNoTracking()
            .CountAsync(t => t.Status == WorkTaskStatus.Done && t.CompletedAt != null && t.CompletedAt >= sevenDaysAgo, ct);

        return new AdminDashboardDto(
            totalUsers, activeUsers, pendingUsers, suspendedUsers, totalSystemAdmins,
            totalWorkspaces, deletedWorkspaces,
            totalProjects, activeProjects, archivedProjects, deletedProjects,
            totalTasks, totalTimeLogs,
            newUsersLast7Days, tasksCompletedLast7Days,
            _presence.GetTotalActiveConnections(),
            _storage.CalculateTotalStorageBytes());
    }

    public async Task<PagedResult<AdminUserDto>> GetUsersAsync(
        Guid actorId,
        string? search = null,
        UserStatus? status = null,
        SystemRole? role = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(u => EF.Functions.ILike(u.Email, pattern) || EF.Functions.ILike(u.FullName, pattern));
        }
        if (status.HasValue) query = query.Where(u => u.Status == status.Value);
        if (role.HasValue) query = query.Where(u => u.SystemRole == role.Value);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(u => u.SystemRole)
            .ThenByDescending(u => u.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(u => new AdminUserDto(
                u.Id, u.Email, u.FullName, u.JobTitle, u.SystemRole, u.Status,
                u.EmailVerifiedAt, u.LastLoginAt, u.CreatedAt,
                u.WorkspaceMemberships.Count(wm => wm.IsActive && !wm.Workspace.IsDeleted)))
            .ToListAsync(ct);

        return PagedResult<AdminUserDto>.Create(items, total, page, pageSize);
    }

    public async Task<AdminUserDetailDto> GetUserDetailAsync(Guid actorId, Guid targetUserId, CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        var user = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == targetUserId, ct)
            ?? throw new NotFoundException("Không tìm thấy tài khoản người dùng.");

        var now = DateTime.UtcNow;
        var activeSessions = await _db.RefreshTokens.AsNoTracking()
            .CountAsync(rt => rt.UserId == targetUserId && rt.RevokedAt == null && rt.ExpiresAt > now, ct);

        var assignedTasks = await _db.Tasks.AsNoTracking()
            .CountAsync(t => t.AssigneeId == targetUserId && t.Status != WorkTaskStatus.Cancelled, ct);

        var workspaces = await _db.WorkspaceMembers.IgnoreQueryFilters().AsNoTracking()
            .Where(wm => wm.UserId == targetUserId && wm.IsActive)
            .Include(wm => wm.Workspace)
            .OrderBy(wm => wm.Workspace.IsDeleted)
            .ThenByDescending(wm => wm.JoinedAt)
            .Select(wm => new AdminUserWorkspaceItemDto(
                wm.WorkspaceId,
                wm.Workspace.Name,
                wm.Role,
                wm.Workspace.IsDeleted,
                wm.JoinedAt))
            .ToListAsync(ct);

        return new AdminUserDetailDto(
            user.Id, user.Email, user.FullName, user.JobTitle, user.TimeZone,
            user.SystemRole, user.Status, user.EmailVerifiedAt, user.LastLoginAt, user.CreatedAt,
            activeSessions, assignedTasks, workspaces);
    }

    public async Task<AdminUserDto> UpdateUserStatusAsync(Guid actorId, Guid targetUserId, UpdateUserStatusRequest req, CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        if (actorId == targetUserId)
            throw new ValidationAppException("Bạn không thể tự thay đổi trạng thái tài khoản của chính mình.");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == targetUserId, ct)
                   ?? throw new NotFoundException("Không tìm thấy tài khoản người dùng.");

        // BR-ADMIN-01: Never lock/deactivate the last remaining active SystemAdmin
        if (user.SystemRole == SystemRole.SystemAdmin && user.Status == UserStatus.Active && req.Status != UserStatus.Active)
        {
            var otherActiveAdmins = await _db.Users.AsNoTracking()
                .CountAsync(u => u.Id != targetUserId && u.SystemRole == SystemRole.SystemAdmin && u.Status == UserStatus.Active, ct);
            if (otherActiveAdmins == 0)
            {
                throw new ValidationAppException("Không thể khóa Quản trị viên Hệ thống đang hoạt động cuối cùng (BR-ADMIN-01).");
            }
        }

        var oldStatus = user.Status;
        var now = DateTime.UtcNow;
        user.Status = req.Status;

        if (req.Status == UserStatus.Active && user.EmailVerifiedAt is null)
        {
            user.EmailVerifiedAt = now;
        }

        if (req.Status == UserStatus.Suspended)
        {
            // Revoke all refresh tokens immediately
            await _db.RefreshTokens
                .Where(rt => rt.UserId == targetUserId && rt.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(rt => rt.RevokedAt, now), ct);
        }

        _db.SystemAuditLogs.Add(new SystemAuditLog
        {
            ActorId = actorId,
            Action = req.Status == UserStatus.Suspended ? "USER_SUSPENDED" : "USER_STATUS_UPDATED",
            TargetEntity = "User",
            TargetEntityId = targetUserId.ToString(),
            IpAddress = _currentUser.IpAddress,
            UserAgent = _currentUser.UserAgent,
            MetadataJson = JsonSerializer.Serialize(new
            {
                targetEmail = user.Email,
                oldStatus = oldStatus.ToString(),
                newStatus = req.Status.ToString(),
                reason = req.Reason?.Trim()
            })
        });

        await _db.SaveChangesAsync(ct);

        // Immediately evict ActiveUserCheckMiddleware cache
        _permissions.InvalidateUserStatusCache(targetUserId);

        if (req.Status == UserStatus.Suspended)
        {
            await _realtime.SendToUserAsync(targetUserId, "ForceLogout", new
            {
                reason = "ACCOUNT_SUSPENDED",
                detail = string.IsNullOrWhiteSpace(req.Reason)
                    ? "Tài khoản của bạn đã bị quản trị viên khóa."
                    : $"Tài khoản của bạn đã bị khóa. Lý do: {req.Reason.Trim()}"
            }, ct);
        }

        var wsCount = await _db.WorkspaceMembers.AsNoTracking()
            .CountAsync(wm => wm.UserId == targetUserId && wm.IsActive && !wm.Workspace.IsDeleted, ct);
        return new AdminUserDto(
            user.Id, user.Email, user.FullName, user.JobTitle, user.SystemRole, user.Status,
            user.EmailVerifiedAt, user.LastLoginAt, user.CreatedAt, wsCount);
    }

    public async Task<AdminUserDto> UpdateUserRoleAsync(Guid actorId, Guid targetUserId, UpdateUserRoleRequest req, CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        if (actorId == targetUserId)
            throw new ValidationAppException("Bạn không thể tự thay đổi vai trò SystemAdmin của chính mình.");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == targetUserId, ct)
                   ?? throw new NotFoundException("Không tìm thấy tài khoản người dùng.");

        if (req.SystemRole == SystemRole.SystemAdmin && user.Status == UserStatus.Suspended)
            throw new ValidationAppException("Không thể cấp quyền SystemAdmin cho tài khoản đang bị khóa.");

        // BR-ADMIN-01: Never demote the last remaining active SystemAdmin
        if (user.SystemRole == SystemRole.SystemAdmin && req.SystemRole != SystemRole.SystemAdmin)
        {
            var otherActiveAdmins = await _db.Users.AsNoTracking()
                .CountAsync(u => u.Id != targetUserId && u.SystemRole == SystemRole.SystemAdmin && u.Status == UserStatus.Active, ct);
            if (otherActiveAdmins == 0)
            {
                throw new ValidationAppException("Không thể hạ quyền Quản trị viên Hệ thống đang hoạt động cuối cùng (BR-ADMIN-01).");
            }
        }

        var oldRole = user.SystemRole;
        if (oldRole != req.SystemRole)
        {
            user.SystemRole = req.SystemRole;

            _db.SystemAuditLogs.Add(new SystemAuditLog
            {
                ActorId = actorId,
                Action = "USER_ROLE_UPDATED",
                TargetEntity = "User",
                TargetEntityId = targetUserId.ToString(),
                IpAddress = _currentUser.IpAddress,
                UserAgent = _currentUser.UserAgent,
                MetadataJson = JsonSerializer.Serialize(new
                {
                    targetEmail = user.Email,
                    oldRole = oldRole.ToString(),
                    newRole = req.SystemRole.ToString(),
                    reason = req.Reason?.Trim()
                })
            });

            await _db.SaveChangesAsync(ct);
        }

        var wsCount = await _db.WorkspaceMembers.AsNoTracking()
            .CountAsync(wm => wm.UserId == targetUserId && wm.IsActive && !wm.Workspace.IsDeleted, ct);
        return new AdminUserDto(
            user.Id, user.Email, user.FullName, user.JobTitle, user.SystemRole, user.Status,
            user.EmailVerifiedAt, user.LastLoginAt, user.CreatedAt, wsCount);
    }

    public async Task<PagedResult<AdminWorkspaceDto>> GetWorkspacesAsync(
        Guid actorId,
        string? search = null,
        string? status = "all",
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.Workspaces.IgnoreQueryFilters().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(w =>
                EF.Functions.ILike(w.Name, pattern) ||
                EF.Functions.ILike(w.Slug, pattern) ||
                EF.Functions.ILike(w.Owner.Email, pattern) ||
                EF.Functions.ILike(w.Owner.FullName, pattern));
        }

        var normalizedStatus = (status ?? "all").Trim().ToLowerInvariant();
        if (normalizedStatus == "active") query = query.Where(w => !w.IsDeleted);
        else if (normalizedStatus == "deleted") query = query.Where(w => w.IsDeleted);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(w => w.IsDeleted)
            .ThenByDescending(w => w.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(w => new AdminWorkspaceDto(
                w.Id, w.Name, w.Slug, w.OwnerId, w.Owner.Email, w.Owner.FullName,
                w.Members.Count(m => m.IsActive),
                w.Projects.Count(p => !p.IsDeleted),
                w.IsDeleted,
                w.CreatedAt))
            .ToListAsync(ct);

        return PagedResult<AdminWorkspaceDto>.Create(items, total, page, pageSize);
    }

    public async Task<AdminWorkspaceDetailDto> GetWorkspaceDetailAsync(Guid actorId, Guid workspaceId, CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        var ws = await _db.Workspaces.IgnoreQueryFilters().AsNoTracking()
            .Include(w => w.Owner)
            .FirstOrDefaultAsync(w => w.Id == workspaceId, ct)
            ?? throw new NotFoundException("Không tìm thấy Workspace / Team.");

        var members = await _db.WorkspaceMembers.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.WorkspaceId == workspaceId && m.IsActive)
            .Include(m => m.User)
            .OrderBy(m => m.Role)
            .ThenBy(m => m.User.FullName)
            .Select(m => new AdminWorkspaceMemberItemDto(
                m.UserId, m.User.FullName, m.User.Email, m.Role, m.User.Status, m.JoinedAt))
            .ToListAsync(ct);

        var projects = await _db.Projects.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.WorkspaceId == workspaceId)
            .OrderBy(p => p.IsDeleted)
            .ThenByDescending(p => p.CreatedAt)
            .Select(p => new AdminWorkspaceProjectItemDto(
                p.Id, p.Name, p.ProjectKey, p.Status, p.Visibility,
                p.Members.Count,
                p.Tasks.Count(t => !t.IsDeleted),
                p.IsDeleted,
                p.CreatedAt))
            .ToListAsync(ct);

        return new AdminWorkspaceDetailDto(
            ws.Id, ws.Name, ws.Slug, ws.Description,
            ws.OwnerId, ws.Owner.Email, ws.Owner.FullName,
            ws.IsDeleted, ws.DeletedAt, ws.CreatedAt,
            members, projects);
    }

    public async Task<AdminWorkspaceDetailDto> TransferWorkspaceOwnershipAsync(
        Guid actorId,
        Guid workspaceId,
        AdminTransferWorkspaceOwnerRequest req,
        CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        var ws = await _db.Workspaces.IgnoreQueryFilters()
            .FirstOrDefaultAsync(w => w.Id == workspaceId, ct)
            ?? throw new NotFoundException("Không tìm thấy Workspace / Team.");

        if (ws.IsDeleted)
            throw new ValidationAppException("Không thể chuyển quyền Owner cho Workspace đã xóa mềm. Hãy khôi phục trước.");

        if (ws.OwnerId == req.NewOwnerUserId)
            throw new ValidationAppException("Thành viên được chọn hiện đã là Chủ sở hữu (Owner) của Workspace này.");

        var targetMember = await _db.WorkspaceMembers
            .Include(m => m.User)
            .FirstOrDefaultAsync(m => m.WorkspaceId == workspaceId && m.UserId == req.NewOwnerUserId && m.IsActive, ct)
            ?? throw new ValidationAppException("Thành viên nhận quyền phải đang là thành viên hoạt động của Workspace này.");

        if (targetMember.User.Status != UserStatus.Active)
            throw new ValidationAppException("Tài khoản nhận quyền Owner phải ở trạng thái Active.");

        var oldOwnerId = ws.OwnerId;

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            var oldOwnerMember = await _db.WorkspaceMembers
                .FirstOrDefaultAsync(m => m.WorkspaceId == workspaceId && m.UserId == oldOwnerId && m.IsActive, ct);

            if (oldOwnerMember is not null)
            {
                oldOwnerMember.Role = WorkspaceRole.Admin;
            }

            targetMember.Role = WorkspaceRole.Owner;
            ws.OwnerId = req.NewOwnerUserId;

            _db.SystemAuditLogs.Add(new SystemAuditLog
            {
                ActorId = actorId,
                Action = "ADMIN_WORKSPACE_OWNER_TRANSFERRED",
                TargetEntity = "Workspace",
                TargetEntityId = workspaceId.ToString(),
                IpAddress = _currentUser.IpAddress,
                UserAgent = _currentUser.UserAgent,
                MetadataJson = JsonSerializer.Serialize(new
                {
                    workspaceName = ws.Name,
                    oldOwnerId,
                    newOwnerId = req.NewOwnerUserId,
                    newOwnerEmail = targetMember.User.Email,
                    reason = req.Reason?.Trim()
                })
            });

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }

        return await GetWorkspaceDetailAsync(actorId, workspaceId, ct);
    }

    public async Task SoftDeleteWorkspaceAsync(
        Guid actorId,
        Guid workspaceId,
        AdminDeleteWorkspaceRequest? req,
        CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        var ws = await _db.Workspaces.IgnoreQueryFilters()
            .FirstOrDefaultAsync(w => w.Id == workspaceId, ct)
            ?? throw new NotFoundException("Không tìm thấy Workspace / Team.");

        if (ws.IsDeleted)
            throw new ConflictException("Workspace này đã ở trạng thái xóa mềm.");

        ws.IsDeleted = true;
        ws.DeletedAt = DateTime.UtcNow;

        _db.SystemAuditLogs.Add(new SystemAuditLog
        {
            ActorId = actorId,
            Action = "ADMIN_WORKSPACE_DELETED",
            TargetEntity = "Workspace",
            TargetEntityId = workspaceId.ToString(),
            IpAddress = _currentUser.IpAddress,
            UserAgent = _currentUser.UserAgent,
            MetadataJson = JsonSerializer.Serialize(new
            {
                workspaceName = ws.Name,
                slug = ws.Slug,
                reason = req?.Reason?.Trim()
            })
        });

        await _db.SaveChangesAsync(ct);
    }

    public async Task RestoreWorkspaceAsync(Guid actorId, Guid workspaceId, CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        var ws = await _db.Workspaces.IgnoreQueryFilters()
            .FirstOrDefaultAsync(w => w.Id == workspaceId, ct)
            ?? throw new NotFoundException("Không tìm thấy Workspace / Team.");

        if (!ws.IsDeleted)
            throw new ConflictException("Workspace này đang hoạt động, không cần khôi phục.");

        ws.IsDeleted = false;
        ws.DeletedAt = null;

        _db.SystemAuditLogs.Add(new SystemAuditLog
        {
            ActorId = actorId,
            Action = "ADMIN_WORKSPACE_RESTORED",
            TargetEntity = "Workspace",
            TargetEntityId = workspaceId.ToString(),
            IpAddress = _currentUser.IpAddress,
            UserAgent = _currentUser.UserAgent,
            MetadataJson = JsonSerializer.Serialize(new
            {
                workspaceName = ws.Name,
                slug = ws.Slug
            })
        });

        await _db.SaveChangesAsync(ct);
    }

    public async Task<PagedResult<SystemAuditLogDto>> GetAuditLogsAsync(
        Guid actorId,
        string? action = null,
        Guid? filterActorId = null,
        DateTime? from = null,
        DateTime? to = null,
        int page = 1,
        int pageSize = 50,
        CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.SystemAuditLogs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(action))
        {
            var pattern = $"%{action.Trim()}%";
            query = query.Where(a =>
                EF.Functions.ILike(a.Action, pattern) ||
                (a.TargetEntity != null && EF.Functions.ILike(a.TargetEntity, pattern)) ||
                (a.Actor != null && EF.Functions.ILike(a.Actor.Email, pattern)));
        }
        if (filterActorId.HasValue) query = query.Where(a => a.ActorId == filterActorId.Value);
        if (from.HasValue)
        {
            var utcFrom = from.Value.Kind == DateTimeKind.Utc ? from.Value : DateTime.SpecifyKind(from.Value, DateTimeKind.Utc);
            query = query.Where(a => a.CreatedAt >= utcFrom);
        }
        if (to.HasValue)
        {
            var utcTo = to.Value.Kind == DateTimeKind.Utc ? to.Value : DateTime.SpecifyKind(to.Value, DateTimeKind.Utc);
            query = query.Where(a => a.CreatedAt <= utcTo);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(a => a.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new SystemAuditLogDto(
                a.Id, a.ActorId, a.Actor != null ? a.Actor.Email : null,
                a.Action, a.TargetEntity, a.TargetEntityId,
                a.IpAddress, a.UserAgent, a.MetadataJson, a.CreatedAt))
            .ToListAsync(ct);

        return PagedResult<SystemAuditLogDto>.Create(items, total, page, pageSize);
    }

    // ==================== UC-45: Advanced Account Administration ====================

    public async Task<AdminUserDto> CreateUserAsync(Guid actorId, AdminCreateUserRequest req, CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        var email = req.Email.Trim().ToLowerInvariant();
        var exists = await _db.Users.AsNoTracking().AnyAsync(u => u.Email == email, ct);
        if (exists)
            throw new ConflictException($"Email '{email}' đã tồn tại trên hệ thống.");

        var now = DateTime.UtcNow;
        var user = new User
        {
            Email = email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.Password),
            FullName = req.FullName.Trim(),
            JobTitle = string.IsNullOrWhiteSpace(req.JobTitle) ? null : req.JobTitle.Trim(),
            SystemRole = req.SystemRole,
            Status = UserStatus.Active,
            EmailVerifiedAt = now,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.Users.Add(user);

        foreach (var eventType in Enum.GetValues<NotificationEventType>())
        {
            _db.NotificationPreferences.Add(new NotificationPreference
            {
                User = user,
                EventType = eventType,
                EnableInApp = true,
                EnableEmail = true
            });
        }

        _db.SystemAuditLogs.Add(new SystemAuditLog
        {
            ActorId = actorId,
            Action = "ADMIN_USER_CREATED",
            TargetEntity = "User",
            TargetEntityId = user.Id.ToString(),
            IpAddress = _currentUser.IpAddress,
            UserAgent = _currentUser.UserAgent,
            MetadataJson = JsonSerializer.Serialize(new
            {
                targetEmail = user.Email,
                fullName = user.FullName,
                systemRole = user.SystemRole.ToString()
            })
        });

        await _db.SaveChangesAsync(ct);

        return new AdminUserDto(
            user.Id, user.Email, user.FullName, user.JobTitle, user.SystemRole, user.Status,
            user.EmailVerifiedAt, user.LastLoginAt, user.CreatedAt, 0);
    }

    public async Task ResetUserPasswordAsync(Guid actorId, Guid targetUserId, AdminResetPasswordRequest req, CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        if (actorId == targetUserId)
            throw new ValidationAppException("Hãy sử dụng mục Hồ sơ & Bảo mật để tự đổi mật khẩu cá nhân.");

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == targetUserId, ct)
                   ?? throw new NotFoundException("Không tìm thấy tài khoản người dùng.");

        var now = DateTime.UtcNow;
        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(req.NewPassword);

        var revokedCount = await _db.RefreshTokens
            .Where(rt => rt.UserId == targetUserId && rt.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(rt => rt.RevokedAt, now), ct);

        _db.SystemAuditLogs.Add(new SystemAuditLog
        {
            ActorId = actorId,
            Action = "ADMIN_PASSWORD_RESET",
            TargetEntity = "User",
            TargetEntityId = targetUserId.ToString(),
            IpAddress = _currentUser.IpAddress,
            UserAgent = _currentUser.UserAgent,
            MetadataJson = JsonSerializer.Serialize(new
            {
                targetEmail = user.Email,
                revokedSessionCount = revokedCount,
                reason = req.Reason?.Trim()
            })
        });

        await _db.SaveChangesAsync(ct);
        _permissions.InvalidateUserStatusCache(targetUserId);

        await _realtime.SendToUserAsync(targetUserId, "ForceLogout", new
        {
            reason = "ADMIN_PASSWORD_RESET",
            detail = "Quản trị viên đã đặt lại mật khẩu tài khoản của bạn. Vui lòng đăng nhập lại bằng mật khẩu mới."
        }, ct);
    }

    public async Task<int> ForceLogoutUserAsync(Guid actorId, Guid targetUserId, AdminForceLogoutRequest? req, CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        if (actorId == targetUserId)
            throw new ValidationAppException("Bạn không thể tự thực hiện Force Logout cho chính mình.");

        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == targetUserId, ct)
                   ?? throw new NotFoundException("Không tìm thấy tài khoản người dùng.");

        var now = DateTime.UtcNow;
        var revokedCount = await _db.RefreshTokens
            .Where(rt => rt.UserId == targetUserId && rt.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(rt => rt.RevokedAt, now), ct);

        _db.SystemAuditLogs.Add(new SystemAuditLog
        {
            ActorId = actorId,
            Action = "ADMIN_FORCE_LOGOUT",
            TargetEntity = "User",
            TargetEntityId = targetUserId.ToString(),
            IpAddress = _currentUser.IpAddress,
            UserAgent = _currentUser.UserAgent,
            MetadataJson = JsonSerializer.Serialize(new
            {
                targetEmail = user.Email,
                revokedSessionCount = revokedCount,
                reason = req?.Reason?.Trim()
            })
        });

        await _db.SaveChangesAsync(ct);

        await _realtime.SendToUserAsync(targetUserId, "ForceLogout", new
        {
            reason = "ADMIN_FORCE_LOGOUT",
            detail = string.IsNullOrWhiteSpace(req?.Reason)
                ? "Phiên đăng nhập của bạn đã bị quản trị viên đăng xuất khỏi tất cả thiết bị. Vui lòng đăng nhập lại."
                : $"Phiên của bạn đã bị quản trị viên đăng xuất. Lý do: {req.Reason.Trim()}"
        }, ct);

        return revokedCount;
    }

    // ==================== UC-44: Global Projects Oversight ====================

    public async Task<PagedResult<AdminProjectDto>> GetProjectsAsync(
        Guid actorId,
        string? search = null,
        Guid? workspaceId = null,
        string? status = "all",
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.Projects.IgnoreQueryFilters().AsNoTracking();
        if (workspaceId.HasValue) query = query.Where(p => p.WorkspaceId == workspaceId.Value);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(p =>
                EF.Functions.ILike(p.Name, pattern) ||
                EF.Functions.ILike(p.ProjectKey, pattern) ||
                EF.Functions.ILike(p.Workspace.Name, pattern));
        }

        var normalized = (status ?? "all").Trim().ToLowerInvariant();
        query = normalized switch
        {
            "active" => query.Where(p => !p.IsDeleted && p.Status == ProjectStatus.Active),
            "onhold" => query.Where(p => !p.IsDeleted && p.Status == ProjectStatus.OnHold),
            "archived" => query.Where(p => !p.IsDeleted && p.Status == ProjectStatus.Archived),
            "deleted" => query.Where(p => p.IsDeleted),
            _ => query
        };

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderBy(p => p.IsDeleted)
            .ThenByDescending(p => p.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(p => new AdminProjectDto(
                p.Id, p.WorkspaceId, p.Workspace.Name, p.Workspace.IsDeleted,
                p.Name, p.ProjectKey, p.Status, p.Visibility,
                p.CreatedBy.FullName,
                p.Members.Count,
                p.Tasks.Count(t => !t.IsDeleted && t.Status != WorkTaskStatus.Cancelled),
                p.Tasks.Count(t => !t.IsDeleted && t.Status == WorkTaskStatus.Done),
                p.IsDeleted, p.DeletedAt, p.CreatedAt))
            .ToListAsync(ct);

        return PagedResult<AdminProjectDto>.Create(items, total, page, pageSize);
    }

    public async Task<AdminProjectDetailDto> GetProjectDetailAsync(Guid actorId, Guid projectId, CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        var p = await _db.Projects.IgnoreQueryFilters().AsNoTracking()
            .Include(x => x.Workspace)
            .Include(x => x.CreatedBy)
            .FirstOrDefaultAsync(x => x.Id == projectId, ct)
            ?? throw new NotFoundException("Không tìm thấy dự án.");

        var taskStatuses = await _db.Tasks.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.ProjectId == projectId && !t.IsDeleted && t.Status != WorkTaskStatus.Cancelled)
            .Select(t => t.Status)
            .ToListAsync(ct);

        var attachments = await _db.TaskAttachments.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.Task.ProjectId == projectId)
            .Select(a => a.FileSizeBytes)
            .ToListAsync(ct);

        var members = await _db.ProjectMembers.IgnoreQueryFilters().AsNoTracking()
            .Where(pm => pm.ProjectId == projectId)
            .Include(pm => pm.User)
            .OrderBy(pm => pm.Role)
            .ThenBy(pm => pm.User.FullName)
            .Select(pm => new AdminProjectMemberItemDto(
                pm.UserId, pm.User.FullName, pm.User.Email, pm.Role, pm.JoinedAt))
            .ToListAsync(ct);

        return new AdminProjectDetailDto(
            p.Id, p.WorkspaceId, p.Workspace.Name, p.Name, p.ProjectKey, p.Description,
            p.Status, p.Visibility, p.CreatedBy.FullName, p.CreatedBy.Email,
            p.IsDeleted, p.DeletedAt, p.CreatedAt,
            taskStatuses.Count,
            taskStatuses.Count(s => s is WorkTaskStatus.Backlog or WorkTaskStatus.ToDo),
            taskStatuses.Count(s => s is WorkTaskStatus.InProgress or WorkTaskStatus.Blocked),
            taskStatuses.Count(s => s == WorkTaskStatus.InReview),
            taskStatuses.Count(s => s == WorkTaskStatus.Done),
            attachments.Count,
            attachments.Sum(),
            members);
    }

    public async Task ArchiveProjectAsync(Guid actorId, Guid projectId, AdminProjectActionRequest? req, CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        var p = await _db.Projects.IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.Id == projectId, ct)
            ?? throw new NotFoundException("Không tìm thấy dự án.");

        if (p.IsDeleted)
            throw new ValidationAppException("Dự án đang ở trạng thái xóa mềm, không thể Lưu trữ.");
        if (p.Status == ProjectStatus.Archived)
            throw new ConflictException("Dự án đã ở trạng thái Lưu trữ (Archived).");

        p.Status = ProjectStatus.Archived;
        _db.SystemAuditLogs.Add(new SystemAuditLog
        {
            ActorId = actorId,
            Action = "ADMIN_PROJECT_ARCHIVED",
            TargetEntity = "Project",
            TargetEntityId = projectId.ToString(),
            IpAddress = _currentUser.IpAddress,
            UserAgent = _currentUser.UserAgent,
            MetadataJson = JsonSerializer.Serialize(new { projectName = p.Name, projectKey = p.ProjectKey, reason = req?.Reason?.Trim() })
        });
        await _db.SaveChangesAsync(ct);
    }

    public async Task RestoreActiveProjectAsync(Guid actorId, Guid projectId, CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        var p = await _db.Projects.IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.Id == projectId, ct)
            ?? throw new NotFoundException("Không tìm thấy dự án.");

        if (p.IsDeleted)
            throw new ValidationAppException("Dự án đang ở trạng thái xóa mềm, hãy khôi phục xóa mềm trước.");
        if (p.Status == ProjectStatus.Active)
            throw new ConflictException("Dự án hiện đang ở trạng thái Active.");

        p.Status = ProjectStatus.Active;
        _db.SystemAuditLogs.Add(new SystemAuditLog
        {
            ActorId = actorId,
            Action = "ADMIN_PROJECT_RESTORED",
            TargetEntity = "Project",
            TargetEntityId = projectId.ToString(),
            IpAddress = _currentUser.IpAddress,
            UserAgent = _currentUser.UserAgent,
            MetadataJson = JsonSerializer.Serialize(new { projectName = p.Name, projectKey = p.ProjectKey })
        });
        await _db.SaveChangesAsync(ct);
    }

    public async Task SoftDeleteProjectAsync(Guid actorId, Guid projectId, AdminProjectActionRequest? req, CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        var p = await _db.Projects.IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.Id == projectId, ct)
            ?? throw new NotFoundException("Không tìm thấy dự án.");

        if (p.IsDeleted)
            throw new ConflictException("Dự án đã ở trạng thái xóa mềm.");

        p.IsDeleted = true;
        p.DeletedAt = DateTime.UtcNow;
        _db.SystemAuditLogs.Add(new SystemAuditLog
        {
            ActorId = actorId,
            Action = "ADMIN_PROJECT_DELETED",
            TargetEntity = "Project",
            TargetEntityId = projectId.ToString(),
            IpAddress = _currentUser.IpAddress,
            UserAgent = _currentUser.UserAgent,
            MetadataJson = JsonSerializer.Serialize(new { projectName = p.Name, projectKey = p.ProjectKey, reason = req?.Reason?.Trim() })
        });
        await _db.SaveChangesAsync(ct);
    }

    public async Task UndeleteProjectAsync(Guid actorId, Guid projectId, CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        var p = await _db.Projects.IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.Id == projectId, ct)
            ?? throw new NotFoundException("Không tìm thấy dự án.");

        if (!p.IsDeleted)
            throw new ConflictException("Dự án này chưa bị xóa mềm.");

        p.IsDeleted = false;
        p.DeletedAt = null;
        _db.SystemAuditLogs.Add(new SystemAuditLog
        {
            ActorId = actorId,
            Action = "ADMIN_PROJECT_UNDELETED",
            TargetEntity = "Project",
            TargetEntityId = projectId.ToString(),
            IpAddress = _currentUser.IpAddress,
            UserAgent = _currentUser.UserAgent,
            MetadataJson = JsonSerializer.Serialize(new { projectName = p.Name, projectKey = p.ProjectKey })
        });
        await _db.SaveChangesAsync(ct);
    }

    // ==================== UC-46: System Broadcast Announcements ====================

    public async Task<AdminAnnouncementResultDto> SendAnnouncementAsync(
        Guid actorId,
        AdminSendAnnouncementRequest req,
        CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        var severity = req.Severity.Trim().ToLowerInvariant() switch
        {
            "warning" => "Warning",
            "maintenance" => "Maintenance",
            _ => "Info"
        };
        var severityPrefix = severity switch
        {
            "Warning" => "Cảnh báo hệ thống",
            "Maintenance" => "Bảo trì hệ thống",
            _ => "Thông báo hệ thống"
        };

        var audience = req.Audience.Trim().ToLowerInvariant() switch
        {
            "workspaceownersonly" => "WorkspaceOwnersOnly",
            "specificworkspace" => "SpecificWorkspace",
            _ => "AllActiveUsers"
        };

        List<Guid> recipientIds;
        string? targetWorkspaceName = null;

        if (audience == "SpecificWorkspace")
        {
            if (!req.TargetWorkspaceId.HasValue)
                throw new ValidationAppException("Vui lòng chọn Workspace mục tiêu.");

            var ws = await _db.Workspaces.AsNoTracking()
                .FirstOrDefaultAsync(w => w.Id == req.TargetWorkspaceId.Value, ct)
                ?? throw new NotFoundException("Không tìm thấy Workspace mục tiêu.");

            targetWorkspaceName = ws.Name;
            recipientIds = await _db.WorkspaceMembers.AsNoTracking()
                .Where(m => m.WorkspaceId == ws.Id && m.IsActive && m.User.Status == UserStatus.Active && m.UserId != actorId)
                .Select(m => m.UserId)
                .Distinct()
                .ToListAsync(ct);
        }
        else if (audience == "WorkspaceOwnersOnly")
        {
            recipientIds = await _db.Workspaces.AsNoTracking()
                .Where(w => w.Owner.Status == UserStatus.Active && w.OwnerId != actorId)
                .Select(w => w.OwnerId)
                .Distinct()
                .ToListAsync(ct);
        }
        else
        {
            recipientIds = await _db.Users.AsNoTracking()
                .Where(u => u.Status == UserStatus.Active && u.Id != actorId)
                .Select(u => u.Id)
                .ToListAsync(ct);
        }

        var now = DateTime.UtcNow;
        var cleanTitle = req.Title.Trim();
        var cleanMessage = req.Message.Trim();
        var notifTitle = $"[{severityPrefix}] {cleanTitle}";
        var createdNotifs = new List<Notification>(recipientIds.Count);

        foreach (var recipientId in recipientIds)
        {
            var notif = new Notification
            {
                RecipientId = recipientId,
                WorkspaceId = audience == "SpecificWorkspace" ? req.TargetWorkspaceId : null,
                EventType = NotificationEventType.SystemAnnouncement,
                Title = notifTitle,
                Message = cleanMessage,
                ActionUrl = $"/system-announcement/{severity.ToLowerInvariant()}",
                IsRead = false,
                CreatedAt = now
            };
            createdNotifs.Add(notif);
            _db.Notifications.Add(notif);
        }

        var audit = new SystemAuditLog
        {
            ActorId = actorId,
            Action = "ADMIN_ANNOUNCEMENT_SENT",
            TargetEntity = "SystemAnnouncement",
            TargetEntityId = audience == "SpecificWorkspace" ? req.TargetWorkspaceId?.ToString() : audience,
            IpAddress = _currentUser.IpAddress,
            UserAgent = _currentUser.UserAgent,
            MetadataJson = JsonSerializer.Serialize(new
            {
                title = cleanTitle,
                message = cleanMessage,
                severity,
                audience,
                targetWorkspaceName,
                recipientCount = recipientIds.Count
            }),
            CreatedAt = now
        };
        _db.SystemAuditLogs.Add(audit);

        await _db.SaveChangesAsync(ct);

        // Best-effort realtime SignalR broadcast
        foreach (var n in createdNotifs)
        {
            try
            {
                await _realtime.SendToUserAsync(n.RecipientId, "NotificationReceived", new
                {
                    notification = new
                    {
                        id = n.Id,
                        eventType = n.EventType.ToString(),
                        title = n.Title,
                        message = n.Message,
                        actionUrl = n.ActionUrl,
                        workspaceId = n.WorkspaceId,
                        projectId = n.ProjectId,
                        taskId = n.TaskId,
                        isRead = false,
                        createdAt = n.CreatedAt
                    }
                }, ct);
            }
            catch
            {
                // Ignore disconnected sockets during broadcast
            }
        }

        return new AdminAnnouncementResultDto(
            audit.Id, cleanTitle, cleanMessage, severity, audience, targetWorkspaceName, recipientIds.Count, now);
    }

    public async Task<PagedResult<AdminAnnouncementHistoryItemDto>> GetAnnouncementsAsync(
        Guid actorId,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.SystemAuditLogs.AsNoTracking()
            .Where(a => a.Action == "ADMIN_ANNOUNCEMENT_SENT");

        var total = await query.CountAsync(ct);
        var raw = await query
            .OrderByDescending(a => a.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new
            {
                a.Id,
                ActorEmail = a.Actor != null ? a.Actor.Email : null,
                a.MetadataJson,
                a.CreatedAt
            })
            .ToListAsync(ct);

        var items = raw.Select(r =>
        {
            string title = "(Thông báo)", message = "", severity = "Info", audience = "AllActiveUsers";
            string? wsName = null;
            int count = 0;

            if (!string.IsNullOrWhiteSpace(r.MetadataJson))
            {
                try
                {
                    using var doc = JsonDocument.Parse(r.MetadataJson);
                    var root = doc.RootElement;
                    if (root.TryGetProperty("title", out var tEl)) title = tEl.GetString() ?? title;
                    if (root.TryGetProperty("message", out var mEl)) message = mEl.GetString() ?? "";
                    if (root.TryGetProperty("severity", out var sEl)) severity = sEl.GetString() ?? "Info";
                    if (root.TryGetProperty("audience", out var aEl)) audience = aEl.GetString() ?? "AllActiveUsers";
                    if (root.TryGetProperty("targetWorkspaceName", out var wEl) && wEl.ValueKind == JsonValueKind.String) wsName = wEl.GetString();
                    if (root.TryGetProperty("recipientCount", out var cEl) && cEl.TryGetInt32(out var cVal)) count = cVal;
                }
                catch { }
            }

            return new AdminAnnouncementHistoryItemDto(
                r.Id, r.ActorEmail, title, message, severity, audience, wsName, count, r.CreatedAt);
        }).ToList();

        return PagedResult<AdminAnnouncementHistoryItemDto>.Create(items, total, page, pageSize);
    }

    // ==================== UC-47: Export Users & System Audit Logs ====================

    public async Task<ExportedFile> ExportUsersAsync(
        Guid actorId,
        string format,
        string? search = null,
        UserStatus? status = null,
        SystemRole? role = null,
        CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        var normalizedFormat = (format ?? "xlsx").Trim().ToLowerInvariant();
        if (normalizedFormat is not ("xlsx" or "csv"))
            throw new ValidationAppException("Định dạng xuất chỉ hỗ trợ 'xlsx' hoặc 'csv'.");

        var query = _db.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(u => EF.Functions.ILike(u.Email, pattern) || EF.Functions.ILike(u.FullName, pattern));
        }
        if (status.HasValue) query = query.Where(u => u.Status == status.Value);
        if (role.HasValue) query = query.Where(u => u.SystemRole == role.Value);

        var rows = await query
            .OrderByDescending(u => u.SystemRole)
            .ThenByDescending(u => u.CreatedAt)
            .Take(5000)
            .Select(u => new
            {
                u.Id,
                u.FullName,
                u.Email,
                u.JobTitle,
                u.SystemRole,
                u.Status,
                WorkspaceCount = u.WorkspaceMemberships.Count(wm => wm.IsActive && !wm.Workspace.IsDeleted),
                u.EmailVerifiedAt,
                u.LastLoginAt,
                u.CreatedAt
            })
            .ToListAsync(ct);

        _db.SystemAuditLogs.Add(new SystemAuditLog
        {
            ActorId = actorId,
            Action = "ADMIN_EXPORT_USERS",
            TargetEntity = "User",
            IpAddress = _currentUser.IpAddress,
            UserAgent = _currentUser.UserAgent,
            MetadataJson = JsonSerializer.Serialize(new { format = normalizedFormat, rowCount = rows.Count, search, status = status?.ToString(), role = role?.ToString() })
        });
        await _db.SaveChangesAsync(ct);

        var stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmm");
        if (normalizedFormat == "csv")
        {
            var sb = new StringBuilder();
            sb.AppendLine("Id,FullName,Email,JobTitle,SystemRole,Status,WorkspaceCount,EmailVerifiedAt,LastLoginAt,CreatedAt");
            foreach (var r in rows)
            {
                sb.AppendLine(string.Join(",",
                    Csv(r.Id.ToString()),
                    Csv(r.FullName),
                    Csv(r.Email),
                    Csv(r.JobTitle ?? ""),
                    Csv(r.SystemRole.ToString()),
                    Csv(r.Status.ToString()),
                    r.WorkspaceCount,
                    Csv(r.EmailVerifiedAt?.ToString("yyyy-MM-dd HH:mm:ss") ?? ""),
                    Csv(r.LastLoginAt?.ToString("yyyy-MM-dd HH:mm:ss") ?? ""),
                    Csv(r.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss"))));
            }
            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
            return new ExportedFile(bytes, "text/csv; charset=utf-8", $"Aligno_Admin_Users_{stamp}.csv");
        }

        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Users");
        var headers = new[] { "ID", "Họ và tên", "Email", "Chức danh", "Vai trò hệ thống", "Trạng thái", "Số Teams", "Xác thực Email (UTC)", "Đăng nhập cuối (UTC)", "Ngày tạo (UTC)" };
        for (int i = 0; i < headers.Length; i++)
        {
            ws.Cell(1, i + 1).Value = headers[i];
            ws.Cell(1, i + 1).Style.Font.Bold = true;
            ws.Cell(1, i + 1).Style.Fill.BackgroundColor = XLColor.LightGray;
        }
        int row = 2;
        foreach (var r in rows)
        {
            ws.Cell(row, 1).Value = r.Id.ToString();
            ws.Cell(row, 2).Value = r.FullName;
            ws.Cell(row, 3).Value = r.Email;
            ws.Cell(row, 4).Value = r.JobTitle ?? "";
            ws.Cell(row, 5).Value = r.SystemRole.ToString();
            ws.Cell(row, 6).Value = r.Status.ToString();
            ws.Cell(row, 7).Value = r.WorkspaceCount;
            ws.Cell(row, 8).Value = r.EmailVerifiedAt?.ToString("yyyy-MM-dd HH:mm:ss") ?? "";
            ws.Cell(row, 9).Value = r.LastLoginAt?.ToString("yyyy-MM-dd HH:mm:ss") ?? "";
            ws.Cell(row, 10).Value = r.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss");
            row++;
        }
        ws.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return new ExportedFile(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"Aligno_Admin_Users_{stamp}.xlsx");
    }

    public async Task<ExportedFile> ExportAuditLogsAsync(
        Guid actorId,
        string format,
        string? action = null,
        DateTime? from = null,
        DateTime? to = null,
        CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        var normalizedFormat = (format ?? "xlsx").Trim().ToLowerInvariant();
        if (normalizedFormat is not ("xlsx" or "csv"))
            throw new ValidationAppException("Định dạng xuất chỉ hỗ trợ 'xlsx' hoặc 'csv'.");

        var query = _db.SystemAuditLogs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(action))
        {
            var pattern = $"%{action.Trim()}%";
            query = query.Where(a =>
                EF.Functions.ILike(a.Action, pattern) ||
                (a.TargetEntity != null && EF.Functions.ILike(a.TargetEntity, pattern)) ||
                (a.Actor != null && EF.Functions.ILike(a.Actor.Email, pattern)));
        }
        if (from.HasValue)
        {
            var utcFrom = from.Value.Kind == DateTimeKind.Utc ? from.Value : DateTime.SpecifyKind(from.Value, DateTimeKind.Utc);
            query = query.Where(a => a.CreatedAt >= utcFrom);
        }
        if (to.HasValue)
        {
            var utcTo = to.Value.Kind == DateTimeKind.Utc ? to.Value : DateTime.SpecifyKind(to.Value, DateTimeKind.Utc);
            query = query.Where(a => a.CreatedAt <= utcTo);
        }

        var rows = await query
            .OrderByDescending(a => a.CreatedAt)
            .Take(5000)
            .Select(a => new
            {
                a.Id,
                a.CreatedAt,
                a.Action,
                ActorEmail = a.Actor != null ? a.Actor.Email : null,
                a.TargetEntity,
                a.TargetEntityId,
                a.IpAddress,
                a.MetadataJson
            })
            .ToListAsync(ct);

        _db.SystemAuditLogs.Add(new SystemAuditLog
        {
            ActorId = actorId,
            Action = "ADMIN_EXPORT_AUDIT_LOGS",
            TargetEntity = "SystemAuditLog",
            IpAddress = _currentUser.IpAddress,
            UserAgent = _currentUser.UserAgent,
            MetadataJson = JsonSerializer.Serialize(new { format = normalizedFormat, rowCount = rows.Count, action, from, to })
        });
        await _db.SaveChangesAsync(ct);

        var stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmm");
        if (normalizedFormat == "csv")
        {
            var sb = new StringBuilder();
            sb.AppendLine("Id,CreatedAtUtc,Action,ActorEmail,TargetEntity,TargetEntityId,IpAddress,MetadataJson");
            foreach (var r in rows)
            {
                sb.AppendLine(string.Join(",",
                    r.Id,
                    Csv(r.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss")),
                    Csv(r.Action),
                    Csv(r.ActorEmail ?? "System"),
                    Csv(r.TargetEntity ?? ""),
                    Csv(r.TargetEntityId ?? ""),
                    Csv(r.IpAddress ?? ""),
                    Csv(r.MetadataJson ?? "")));
            }
            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
            return new ExportedFile(bytes, "text/csv; charset=utf-8", $"Aligno_AuditLogs_{stamp}.csv");
        }

        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("AuditLogs");
        var headers = new[] { "ID", "Thời gian (UTC)", "Hành động", "Người thực hiện", "Đối tượng", "Mã đối tượng", "Địa chỉ IP", "Metadata JSON" };
        for (int i = 0; i < headers.Length; i++)
        {
            ws.Cell(1, i + 1).Value = headers[i];
            ws.Cell(1, i + 1).Style.Font.Bold = true;
            ws.Cell(1, i + 1).Style.Fill.BackgroundColor = XLColor.LightGray;
        }
        int row = 2;
        foreach (var r in rows)
        {
            ws.Cell(row, 1).Value = r.Id;
            ws.Cell(row, 2).Value = r.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss");
            ws.Cell(row, 3).Value = r.Action;
            ws.Cell(row, 4).Value = r.ActorEmail ?? "System";
            ws.Cell(row, 5).Value = r.TargetEntity ?? "";
            ws.Cell(row, 6).Value = r.TargetEntityId ?? "";
            ws.Cell(row, 7).Value = r.IpAddress ?? "";
            ws.Cell(row, 8).Value = r.MetadataJson ?? "";
            row++;
        }
        ws.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return new ExportedFile(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"Aligno_AuditLogs_{stamp}.xlsx");
    }

    private static string Csv(string value)
    {
        if (value.Contains('"') || value.Contains(',') || value.Contains('\n') || value.Contains('\r'))
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }
        return value;
    }
}
