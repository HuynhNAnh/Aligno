using Aligno.Application.DTOs.Tasks;

namespace Aligno.Application.DTOs.Collaboration;

public record CreateCommentRequest(string Content, Guid? ParentCommentId = null);
public record UpdateCommentRequest(string Content);

public record TaskCommentDto(
    Guid Id,
    Guid TaskId,
    UserChipDto Author,
    Guid? ParentCommentId,
    string Content,
    bool IsSystemComment,
    bool IsEdited,
    List<UserChipDto> Mentions,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    List<TaskCommentDto> Replies);

public record TaskAttachmentDto(
    Guid Id,
    Guid TaskId,
    UserChipDto UploadedBy,
    string FileName,
    string ContentType,
    long FileSizeBytes,
    string DownloadUrl,
    DateTime CreatedAt);

public record ActivityLogDto(
    long Id,
    Guid WorkspaceId,
    Guid? ProjectId,
    Guid? TaskId,
    string? TaskCode,
    UserChipDto? Actor,
    string ActionType,
    string? OldValueJson,
    string? NewValueJson,
    DateTime CreatedAt);
