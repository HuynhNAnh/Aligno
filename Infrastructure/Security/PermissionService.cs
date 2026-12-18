using Aligno.Application.Common;
using Aligno.Application.Interfaces;
using Aligno.Domain.Enums;
using Aligno.Domain.Exceptions;
using Aligno.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Aligno.Infrastructure.Security;

public class PermissionService : IPermissionService
{
    private readonly AlignoDbContext _db;
    private readonly IMemoryCache _cache;

    public PermissionService(AlignoDbContext db, IMemoryCache cache)
    {
        _db = db;
        _cache = cache;
    }

    public async Task EnsureSystemAdminAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await _db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.SystemRole, u.Status })
            .FirstOrDefaultAsync(ct);

        if (user is null || user.Status != UserStatus.Active || user.SystemRole != SystemRole.SystemAdmin)
        {
            throw new ForbiddenException("Chức năng này chỉ dành cho Quản trị viên Hệ thống (System Admin).", ErrorCodes.Forbidden);
        }
    }

    public async Task<WorkspaceAccessContext> EnsureWorkspaceRoleAsync(
        Guid userId,
        Guid workspaceId,
        WorkspaceRole maxAllowedRole = WorkspaceRole.Member,
        CancellationToken ct = default)
    {
        var workspace = await _db.Workspaces.FirstOrDefaultAsync(w => w.Id == workspaceId, ct)
                        ?? throw new NotFoundException("Không tìm thấy không gian làm việc (Workspace).");

        var member = await _db.WorkspaceMembers.AsNoTracking()
            .FirstOrDefaultAsync(m => m.WorkspaceId == workspaceId && m.UserId == userId && m.IsActive, ct);

        if (member is null)
        {
            throw new ForbiddenException("Bạn không phải là thành viên của không gian làm việc này.");
        }

        if (member.Role > maxAllowedRole)
        {
            throw new ForbiddenException("Bạn không có đủ quyền trên không gian làm việc này.");
        }

        return new WorkspaceAccessContext(workspace, member.Role);
    }

    public async Task<ProjectAccessContext> EnsureProjectRoleAsync(
        Guid userId,
        Guid projectId,
        ProjectRole maxAllowedRole = ProjectRole.Viewer,
        bool requireWrite = false,
        CancellationToken ct = default)
    {
        var project = await _db.Projects
            .FirstOrDefaultAsync(p => p.Id == projectId, ct)
            ?? throw new NotFoundException("Không tìm thấy dự án.");

        var wsMember = await _db.WorkspaceMembers.AsNoTracking()
            .FirstOrDefaultAsync(m => m.WorkspaceId == project.WorkspaceId && m.UserId == userId && m.IsActive, ct);

        var prjMember = await _db.ProjectMembers.AsNoTracking()
            .FirstOrDefaultAsync(m => m.ProjectId == projectId && m.UserId == userId, ct);

        var isWsAdminOrOwner = wsMember?.Role is WorkspaceRole.Owner or WorkspaceRole.Admin;

        ProjectRole effectiveRole;
        if (isWsAdminOrOwner)
        {
            effectiveRole = ProjectRole.ProjectManager;
        }
        else if (prjMember is not null)
        {
            effectiveRole = prjMember.Role;
        }
        else if (wsMember is not null && project.Visibility == ProjectVisibility.Workspace)
        {
            effectiveRole = ProjectRole.Viewer;
        }
        else
        {
            throw new ForbiddenException("Bạn không có quyền truy cập vào dự án này.");
        }

        if (effectiveRole > maxAllowedRole)
        {
            throw new ForbiddenException("Bạn không có đủ quyền thực hiện thao tác này trong dự án.");
        }

        // BR-14: Archived project is strictly read-only
        if (requireWrite && project.Status == ProjectStatus.Archived)
        {
            throw new ForbiddenException(
                "Dự án đã ở trạng thái lưu trữ (Archived) nên chỉ cho phép xem (Read-only).",
                ErrorCodes.ProjectArchived);
        }

        return new ProjectAccessContext(project, wsMember?.Role, effectiveRole, isWsAdminOrOwner);
    }

    public async Task<bool> CanViewProjectAsync(Guid userId, Guid projectId, CancellationToken ct = default)
    {
        try
        {
            await EnsureProjectRoleAsync(userId, projectId, ProjectRole.Viewer, requireWrite: false, ct);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void InvalidateUserStatusCache(Guid userId)
    {
        _cache.Remove($"user_status:{userId}");
    }
}
