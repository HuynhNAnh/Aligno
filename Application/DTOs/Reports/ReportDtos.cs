using Aligno.Application.DTOs.Tasks;
using Aligno.Domain.Enums;

namespace Aligno.Application.DTOs.Reports;

public record MyTaskItemDto(
    Guid TaskId,
    Guid WorkspaceId,
    string WorkspaceName,
    Guid ProjectId,
    string ProjectName,
    string ProjectKey,
    string TaskCode,
    string Title,
    TaskType TaskType,
    TaskPriority Priority,
    WorkTaskStatus Status,
    DateTime? DueDate,
    bool IsOverdue,
    int TotalLoggedMinutes,
    decimal? EstimateHours,
    Guid? ColumnId = null,
    Guid? InProgressColumnId = null,
    string RowVersion = "");

public record SearchProjectHitDto(Guid Id, string Name, string ProjectKey, ProjectStatus Status);
public record SearchTaskHitDto(Guid Id, Guid ProjectId, string ProjectKey, string TaskCode, string Title, WorkTaskStatus Status, TaskPriority Priority);
public record SearchCommentHitDto(Guid CommentId, Guid TaskId, Guid ProjectId, string TaskCode, string Snippet, string AuthorName, DateTime CreatedAt);

public record WorkspaceSearchResultDto(
    string Query,
    List<SearchProjectHitDto> Projects,
    List<SearchTaskHitDto> Tasks,
    List<SearchCommentHitDto> Comments);

public record StatusCountDto(WorkTaskStatus Status, int Count);

public record ProjectOverviewReportDto(
    Guid ProjectId,
    int TotalTasks,
    int DoneTasks,
    int InReviewTasks,
    int OverdueTasks,
    int TotalReviews,
    int ApprovedReviews,
    int RejectedReviews,
    decimal RejectionRatePercent,
    decimal TotalEstimateHours,
    decimal TotalLoggedHours,
    List<StatusCountDto> ByStatus);

public record BurndownPointDto(
    DateOnly Date,
    decimal IdealRemainingPoints,
    decimal? ActualRemainingPoints,
    decimal? CompletedPoints,
    int? RemainingTasks,
    decimal? RemainingEstimateHours);

public record BurndownReportDto(
    Guid SprintId,
    string SprintName,
    SprintStatus Status,
    DateOnly StartDate,
    DateOnly EndDate,
    decimal CommittedPoints,
    List<BurndownPointDto> Points);

public record VelocitySprintItemDto(
    Guid SprintId,
    string SprintName,
    SprintStatus Status,
    DateOnly StartDate,
    DateOnly EndDate,
    decimal CommittedPoints,
    decimal CompletedPoints);

public record VelocityReportDto(
    Guid ProjectId,
    decimal AverageCompletedPoints,
    List<VelocitySprintItemDto> Sprints);

public record MemberWorkloadDto(
    UserChipDto User,
    ProjectRole Role,
    int AssignedTasks,
    int DoneTasks,
    int InReviewTasks,
    int OverdueTasks,
    decimal AssignedStoryPoints,
    decimal EstimateHours,
    decimal LoggedHours);

public record WorkloadReportDto(
    Guid ProjectId,
    int UnassignedTasks,
    List<MemberWorkloadDto> Members);
