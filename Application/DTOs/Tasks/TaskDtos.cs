using Aligno.Application.DTOs.Projects;
using Aligno.Application.DTOs.Sprints;
using Aligno.Domain.Enums;

namespace Aligno.Application.DTOs.Tasks;

public record CreateTaskRequest(
    string Title,
    string? Description = null,
    TaskType TaskType = TaskType.Task,
    TaskPriority Priority = TaskPriority.Medium,
    decimal? StoryPoints = null,
    decimal? EstimateHours = null,
    Guid? SprintId = null,
    Guid? ColumnId = null,
    Guid? AssigneeId = null,
    DateTime? StartDate = null,
    DateTime? DueDate = null,
    List<Guid>? LabelIds = null);

public record UpdateTaskRequest(
    string Title,
    string? Description,
    TaskType TaskType,
    TaskPriority Priority,
    decimal? StoryPoints,
    decimal? EstimateHours,
    Guid? AssigneeId,
    DateTime? StartDate,
    DateTime? DueDate,
    List<Guid>? LabelIds,
    string? RowVersion = null);

public record UpdateAssigneeRequest(Guid? AssigneeId, string? RowVersion = null);

public record MoveTaskRequest(
    Guid TargetColumnId,
    decimal? NewBoardOrder = null,
    Guid? PrevTaskId = null,
    Guid? NextTaskId = null,
    string? RowVersion = null);

public record SubmitReviewRequest(string? Note = null, string? RowVersion = null);
public record ApproveReviewRequest(string? ReviewNote = null, string? RowVersion = null);
public record RejectReviewRequest(string ReviewNote, string? RowVersion = null);
public record ReopenTaskRequest(string? Reason = null, string? RowVersion = null);

public record CreateSubtaskRequest(string Title, Guid? AssigneeId = null);
public record UpdateSubtaskRequest(string? Title = null, bool? IsCompleted = null, Guid? AssigneeId = null, int? SortOrder = null);
public record CreateDependencyRequest(Guid DependsOnTaskId, DependencyType DependencyType = DependencyType.BlockedBy);

public record UserChipDto(Guid Id, string FullName, string Email, string? AvatarUrl);

public record TaskSummaryDto(
    Guid Id,
    Guid ProjectId,
    string ProjectKey,
    Guid? SprintId,
    string? SprintName,
    Guid? ColumnId,
    string TaskCode,
    string Title,
    TaskType TaskType,
    TaskPriority Priority,
    WorkTaskStatus Status,
    decimal? StoryPoints,
    decimal? EstimateHours,
    int TotalLoggedMinutes,
    decimal BacklogRank,
    decimal BoardOrder,
    UserChipDto? Assignee,
    DateTime? StartDate,
    DateTime? DueDate,
    int ReopenCount,
    bool IsLocked,
    int SubtaskCount,
    int CompletedSubtaskCount,
    int CommentCount,
    int AttachmentCount,
    List<LabelDto> Labels,
    string RowVersion,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public record SubtaskDto(
    Guid Id,
    Guid TaskId,
    string Title,
    bool IsCompleted,
    UserChipDto? Assignee,
    int SortOrder,
    DateTime? CompletedAt,
    DateTime CreatedAt);

public record TaskReviewDto(
    Guid Id,
    Guid TaskId,
    UserChipDto SubmittedBy,
    DateTime SubmittedAt,
    UserChipDto? Reviewer,
    ReviewDecision Decision,
    string? ReviewNote,
    DateTime? ReviewedAt);

public record TaskDependencyDto(
    Guid Id,
    Guid TaskId,
    Guid DependsOnTaskId,
    string DependsOnTaskCode,
    string DependsOnTaskTitle,
    WorkTaskStatus DependsOnTaskStatus,
    DependencyType DependencyType);

public record TaskDetailDto(
    Guid Id,
    Guid ProjectId,
    string ProjectKey,
    Guid? SprintId,
    string? SprintName,
    Guid? ColumnId,
    string? ColumnName,
    string TaskCode,
    string Title,
    string? Description,
    TaskType TaskType,
    TaskPriority Priority,
    WorkTaskStatus Status,
    decimal? StoryPoints,
    decimal? EstimateHours,
    int TotalLoggedMinutes,
    decimal BacklogRank,
    decimal BoardOrder,
    UserChipDto? Assignee,
    UserChipDto Reporter,
    UserChipDto? ReviewedBy,
    DateTime? StartDate,
    DateTime? DueDate,
    DateTime? SubmittedForReviewAt,
    DateTime? ReviewedAt,
    DateTime? CompletedAt,
    int ReopenCount,
    bool IsLocked,
    string RowVersion,
    List<LabelDto> Labels,
    List<SubtaskDto> Subtasks,
    List<TaskReviewDto> Reviews,
    List<TaskDependencyDto> Dependencies,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    ProjectRole CurrentUserRole = ProjectRole.Viewer);

public record BoardColumnWithTasksDto(
    BoardColumnDto Column,
    List<TaskSummaryDto> Tasks);

public record KanbanBoardDto(
    Guid ProjectId,
    string ProjectName,
    string ProjectKey,
    ProjectRole CurrentUserRole,
    bool IsArchived,
    SprintDto? ActiveSprint,
    List<BoardColumnWithTasksDto> Columns,
    string? BackgroundImageUrl);

public record MoveTaskResultDto(
    Guid TaskId,
    Guid? ColumnId,
    WorkTaskStatus Status,
    decimal BoardOrder,
    string RowVersion);
