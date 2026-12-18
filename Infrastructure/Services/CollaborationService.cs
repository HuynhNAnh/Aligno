using System.Text.Json;
using System.Text.RegularExpressions;
using Aligno.Application.Common;
using Aligno.Application.DTOs.Collaboration;
using Aligno.Application.DTOs.Tasks;
using Aligno.Application.Interfaces;
using Aligno.Domain.Entities;
using Aligno.Domain.Enums;
using Aligno.Domain.Exceptions;
using Aligno.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aligno.Infrastructure.Services;

public partial class CollaborationService
{
    private readonly AlignoDbContext _db;
    private readonly IPermissionService _permissions;
    private readonly IFileStorageService _storage;
    private readonly IRealtimeNotifier _realtime;
    private readonly INotificationDispatcher _notifications;

    [GeneratedRegex(@"@([a-zA-Z0-9._%+\-]+(?:@[a-zA-Z0-9.\-]+\.[a-zA-Z]{2,})?)", RegexOptions.Compiled)]
    private static partial Regex MentionRegex();

    public CollaborationService(
        AlignoDbContext db,
        IPermissionService permissions,
        IFileStorageService storage,
        IRealtimeNotifier realtime,
        INotificationDispatcher notifications)
    {
        _db = db;
        _permissions = permissions;
        _storage = storage;
        _realtime = realtime;
        _notifications = notifications;
    }

    // --- Comments (UC-31) ---

    public async Task<PagedResult<TaskCommentDto>> GetCommentsAsync(Guid userId, Guid taskId, int page = 1, int pageSize = 50, CancellationToken ct = default)
    {
        var task = await _db.Tasks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == taskId, ct)
                   ?? throw new NotFoundException("Không tìm thấy công việc.");

        await _permissions.EnsureProjectRoleAsync(userId, task.ProjectId, ProjectRole.Viewer, requireWrite: false, ct);

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var rootQuery = _db.TaskComments.AsNoTracking()
            .Where(c => c.TaskId == taskId && c.ParentCommentId == null);

        var total = await rootQuery.CountAsync(ct);

        var roots = await rootQuery
            .Include(c => c.Author)
            .Include(c => c.Mentions).ThenInclude(m => m.MentionedUser)
            .Include(c => c.Replies).ThenInclude(r => r.Author)
            .Include(c => c.Replies).ThenInclude(r => r.Mentions).ThenInclude(m => m.MentionedUser)
            .OrderBy(c => c.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = roots.Select(MapComment).ToList();
        return PagedResult<TaskCommentDto>.Create(items, total, page, pageSize);
    }

    public async Task<TaskCommentDto> CreateCommentAsync(Guid userId, Guid taskId, CreateCommentRequest req, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.Content))
            throw new ValidationAppException("Nội dung bình luận không được để trống.");

        var task = await _db.Tasks.AsNoTracking()
            .Include(t => t.Project)
            .FirstOrDefaultAsync(t => t.Id == taskId, ct)
            ?? throw new NotFoundException("Không tìm thấy công việc.");

        // RBAC matrix: Viewer can comment, unless project is Archived (BR-14)
        await _permissions.EnsureProjectRoleAsync(userId, task.ProjectId, ProjectRole.Viewer, requireWrite: true, ct);

        if (req.ParentCommentId.HasValue)
        {
            var parentExists = await _db.TaskComments.AsNoTracking()
                .AnyAsync(c => c.Id == req.ParentCommentId.Value && c.TaskId == taskId, ct);
            if (!parentExists)
                throw new NotFoundException("Bình luận cha không tồn tại.");
        }

        var now = DateTime.UtcNow;
        var comment = new TaskComment
        {
            TaskId = taskId,
            AuthorId = userId,
            ParentCommentId = req.ParentCommentId,
            Content = req.Content.Trim(),
            IsSystemComment = false,
            CreatedAt = now,
            UpdatedAt = now
        };
        _db.TaskComments.Add(comment);

        // Parse @mentions matching project/workspace members by email or email prefix
        var mentionTokens = MentionRegex().Matches(comment.Content)
            .Select(m => m.Groups[1].Value.ToLowerInvariant())
            .Distinct()
            .ToList();

        var mentionedUsers = new List<User>();
        if (mentionTokens.Count > 0)
        {
            var candidateUsers = await _db.WorkspaceMembers.AsNoTracking()
                .Where(wm => wm.WorkspaceId == task.Project.WorkspaceId && wm.IsActive)
                .Select(wm => wm.User)
                .ToListAsync(ct);

            foreach (var candidate in candidateUsers)
            {
                var emailLower = candidate.Email.ToLowerInvariant();
                var prefix = emailLower.Split('@')[0];
                if (mentionTokens.Contains(emailLower) || mentionTokens.Contains(prefix))
                {
                    mentionedUsers.Add(candidate);
                    _db.CommentMentions.Add(new CommentMention { Comment = comment, MentionedUserId = candidate.Id });
                }
            }
        }

        _db.ActivityLogs.Add(new ActivityLog
        {
            WorkspaceId = task.Project.WorkspaceId,
            ProjectId = task.ProjectId,
            TaskId = taskId,
            ActorId = userId,
            ActionType = "COMMENT_ADDED",
            NewValueJson = JsonSerializer.Serialize(new { commentId = comment.Id, mentionCount = mentionedUsers.Count })
        });

        await _db.SaveChangesAsync(ct);

        var author = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == userId, ct);
        comment.Author = author;
        var dto = new TaskCommentDto(
            comment.Id, comment.TaskId,
            new UserChipDto(author.Id, author.FullName, author.Email, author.AvatarUrl),
            comment.ParentCommentId, comment.Content, comment.IsSystemComment, comment.IsEdited,
            mentionedUsers.Select(u => new UserChipDto(u.Id, u.FullName, u.Email, u.AvatarUrl)).ToList(),
            comment.CreatedAt, comment.UpdatedAt, []);

        await _realtime.SendToTaskAsync(taskId, "CommentAdded", new { comment = dto, mentions = dto.Mentions }, ct);

        foreach (var mu in mentionedUsers.Where(u => u.Id != userId))
        {
            await _notifications.NotifyAsync(
                mu.Id,
                NotificationEventType.Mentioned,
                $"{author.FullName} đã nhắc đến bạn ở {task.TaskCode}",
                comment.Content.Length > 180 ? comment.Content[..180] + "..." : comment.Content,
                $"/projects/{task.ProjectId}/tasks/{taskId}",
                task.Project.WorkspaceId,
                task.ProjectId,
                taskId,
                ct);
        }

        return dto;
    }

    public async Task<TaskCommentDto> UpdateCommentAsync(Guid userId, Guid commentId, UpdateCommentRequest req, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.Content))
            throw new ValidationAppException("Nội dung bình luận không được để trống.");

        var comment = await _db.TaskComments
            .Include(c => c.Task)
            .Include(c => c.Author)
            .Include(c => c.Mentions).ThenInclude(m => m.MentionedUser)
            .FirstOrDefaultAsync(c => c.Id == commentId, ct)
            ?? throw new NotFoundException("Không tìm thấy bình luận.");

        var access = await _permissions.EnsureProjectRoleAsync(userId, comment.Task.ProjectId, ProjectRole.Viewer, requireWrite: true, ct);

        if (comment.AuthorId != userId && !access.IsPmOrAbove)
            throw new ForbiddenException("Bạn chỉ có thể chỉnh sửa bình luận của chính mình.");

        comment.Content = req.Content.Trim();
        comment.IsEdited = true;
        await _db.SaveChangesAsync(ct);

        await _realtime.SendToTaskAsync(comment.TaskId, "CommentUpdated", new
        {
            commentId = comment.Id,
            content = comment.Content,
            updatedAt = comment.UpdatedAt
        }, ct);

        return MapComment(comment);
    }

    public async Task DeleteCommentAsync(Guid userId, Guid commentId, CancellationToken ct = default)
    {
        var comment = await _db.TaskComments
            .Include(c => c.Task)
            .FirstOrDefaultAsync(c => c.Id == commentId, ct)
            ?? throw new NotFoundException("Không tìm thấy bình luận.");

        var access = await _permissions.EnsureProjectRoleAsync(userId, comment.Task.ProjectId, ProjectRole.Viewer, requireWrite: true, ct);

        if (comment.AuthorId != userId && !access.IsPmOrAbove)
            throw new ForbiddenException("Bạn chỉ có thể xóa bình luận của chính mình hoặc với quyền PM.");

        comment.IsDeleted = true;
        await _db.SaveChangesAsync(ct);

        await _realtime.SendToTaskAsync(comment.TaskId, "CommentDeleted", new { commentId = comment.Id }, ct);
    }

    // --- Attachments (UC-32, BR-11) ---

    public async Task<List<TaskAttachmentDto>> GetAttachmentsAsync(Guid userId, Guid taskId, CancellationToken ct = default)
    {
        var task = await _db.Tasks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == taskId, ct)
                   ?? throw new NotFoundException("Không tìm thấy công việc.");

        await _permissions.EnsureProjectRoleAsync(userId, task.ProjectId, ProjectRole.Viewer, requireWrite: false, ct);

        return await _db.TaskAttachments.AsNoTracking()
            .Where(a => a.TaskId == taskId)
            .Include(a => a.UploadedBy)
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new TaskAttachmentDto(
                a.Id, a.TaskId,
                new UserChipDto(a.UploadedBy.Id, a.UploadedBy.FullName, a.UploadedBy.Email, a.UploadedBy.AvatarUrl),
                a.FileName, a.ContentType, a.FileSizeBytes,
                $"/api/v1/attachments/{a.Id}/download",
                a.CreatedAt))
            .ToListAsync(ct);
    }

    public async Task<TaskAttachmentDto> UploadAttachmentAsync(Guid userId, Guid taskId, IFormFile file, CancellationToken ct = default)
    {
        var task = await _db.Tasks.AsNoTracking()
            .Include(t => t.Project)
            .FirstOrDefaultAsync(t => t.Id == taskId, ct)
            ?? throw new NotFoundException("Không tìm thấy công việc.");

        await _permissions.EnsureProjectRoleAsync(userId, task.ProjectId, ProjectRole.TeamMember, requireWrite: true, ct);

        if (task.IsLocked)
            throw new ForbiddenException("Công việc đã bị khóa, không thể tải lên tệp đính kèm (BR-06).", ErrorCodes.TaskLocked);

        var stored = await _storage.SaveTaskAttachmentAsync(task.ProjectId, taskId, file, ct);
        var attachment = new TaskAttachment
        {
            TaskId = taskId,
            UploadedById = userId,
            FileName = Path.GetFileName(file.FileName),
            StoredPath = stored.StoredPath,
            ContentType = stored.ContentType,
            FileSizeBytes = stored.FileSizeBytes,
            CreatedAt = DateTime.UtcNow
        };
        _db.TaskAttachments.Add(attachment);

        _db.ActivityLogs.Add(new ActivityLog
        {
            WorkspaceId = task.Project.WorkspaceId,
            ProjectId = task.ProjectId,
            TaskId = taskId,
            ActorId = userId,
            ActionType = "ATTACHMENT_UPLOADED",
            NewValueJson = JsonSerializer.Serialize(new { attachment.FileName, attachment.FileSizeBytes })
        });

        await _db.SaveChangesAsync(ct);

        var uploader = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == userId, ct);
        var dto = new TaskAttachmentDto(
            attachment.Id, attachment.TaskId,
            new UserChipDto(uploader.Id, uploader.FullName, uploader.Email, uploader.AvatarUrl),
            attachment.FileName, attachment.ContentType, attachment.FileSizeBytes,
            $"/api/v1/attachments/{attachment.Id}/download",
            attachment.CreatedAt);

        await _realtime.SendToTaskAsync(taskId, "AttachmentAdded", new { attachment = dto }, ct);
        return dto;
    }

    public async Task<(Stream Stream, string ContentType, string FileName)> DownloadAttachmentAsync(Guid userId, Guid attachmentId, CancellationToken ct = default)
    {
        var attachment = await _db.TaskAttachments.AsNoTracking()
            .Include(a => a.Task)
            .FirstOrDefaultAsync(a => a.Id == attachmentId, ct)
            ?? throw new NotFoundException("Không tìm thấy tệp đính kèm.");

        await _permissions.EnsureProjectRoleAsync(userId, attachment.Task.ProjectId, ProjectRole.Viewer, requireWrite: false, ct);

        var (stream, contentType) = await _storage.OpenReadAsync(attachment.StoredPath, attachment.ContentType, ct);
        return (stream, contentType, attachment.FileName);
    }

    public async Task DeleteAttachmentAsync(Guid userId, Guid attachmentId, CancellationToken ct = default)
    {
        var attachment = await _db.TaskAttachments
            .Include(a => a.Task)
            .FirstOrDefaultAsync(a => a.Id == attachmentId, ct)
            ?? throw new NotFoundException("Không tìm thấy tệp đính kèm.");

        var access = await _permissions.EnsureProjectRoleAsync(userId, attachment.Task.ProjectId, ProjectRole.TeamMember, requireWrite: true, ct);

        if (attachment.Task.IsLocked)
            throw new ForbiddenException("Công việc đã bị khóa (BR-06).", ErrorCodes.TaskLocked);

        if (attachment.UploadedById != userId && !access.IsPmOrAbove)
            throw new ForbiddenException("Chỉ người tải lên hoặc PM mới được xóa tệp đính kèm.");

        await _storage.DeleteAsync(attachment.StoredPath, ct);
        _db.TaskAttachments.Remove(attachment);
        await _db.SaveChangesAsync(ct);
    }

    // --- Activity Logs (UC-33) ---

    public async Task<PagedResult<ActivityLogDto>> GetTaskActivitiesAsync(Guid userId, Guid taskId, int page = 1, int pageSize = 50, CancellationToken ct = default)
    {
        var task = await _db.Tasks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == taskId, ct)
                   ?? throw new NotFoundException("Không tìm thấy công việc.");

        await _permissions.EnsureProjectRoleAsync(userId, task.ProjectId, ProjectRole.Viewer, requireWrite: false, ct);
        return await QueryActivitiesAsync(_db.ActivityLogs.AsNoTracking().Where(a => a.TaskId == taskId), page, pageSize, ct);
    }

    public async Task<PagedResult<ActivityLogDto>> GetProjectActivitiesAsync(Guid userId, Guid projectId, int page = 1, int pageSize = 50, CancellationToken ct = default)
    {
        await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.Viewer, requireWrite: false, ct);
        return await QueryActivitiesAsync(_db.ActivityLogs.AsNoTracking().Where(a => a.ProjectId == projectId), page, pageSize, ct);
    }

    private static async Task<PagedResult<ActivityLogDto>> QueryActivitiesAsync(IQueryable<ActivityLog> query, int page, int pageSize, CancellationToken ct)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var total = await query.CountAsync(ct);

        var items = await query
            .Include(a => a.Actor)
            .Include(a => a.Task)
            .OrderByDescending(a => a.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new ActivityLogDto(
                a.Id, a.WorkspaceId, a.ProjectId, a.TaskId,
                a.Task != null ? a.Task.TaskCode : null,
                a.Actor != null ? new UserChipDto(a.Actor.Id, a.Actor.FullName, a.Actor.Email, a.Actor.AvatarUrl) : null,
                a.ActionType, a.OldValueJson, a.NewValueJson, a.CreatedAt))
            .ToListAsync(ct);

        return PagedResult<ActivityLogDto>.Create(items, total, page, pageSize);
    }

    private static TaskCommentDto MapComment(TaskComment c) => new(
        c.Id,
        c.TaskId,
        new UserChipDto(c.Author.Id, c.Author.FullName, c.Author.Email, c.Author.AvatarUrl),
        c.ParentCommentId,
        c.Content,
        c.IsSystemComment,
        c.IsEdited,
        c.Mentions.Select(m => new UserChipDto(m.MentionedUser.Id, m.MentionedUser.FullName, m.MentionedUser.Email, m.MentionedUser.AvatarUrl)).ToList(),
        c.CreatedAt,
        c.UpdatedAt,
        c.Replies.Where(r => !r.IsDeleted).OrderBy(r => r.CreatedAt).Select(MapComment).ToList());
}
