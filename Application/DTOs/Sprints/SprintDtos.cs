using Aligno.Application.DTOs.Tasks;
using Aligno.Domain.Enums;

namespace Aligno.Application.DTOs.Sprints;

public record CreateSprintRequest(string Name, string? Goal, DateOnly StartDate, DateOnly EndDate);
public record UpdateSprintRequest(string Name, string? Goal, DateOnly StartDate, DateOnly EndDate);
public record AddTasksToSprintRequest(List<Guid> TaskIds);
public record ReorderBacklogRequest(Guid TaskId, decimal? NewBacklogRank = null, Guid? PrevTaskId = null, Guid? NextTaskId = null);

public record CompleteSprintRequest(
    string? CarryOverAction = null, // "MoveToBacklog" | "MoveToSprint" | "CreateNewSprint"
    Guid? TargetSprintId = null,
    CreateSprintRequest? NewSprint = null);

public record SprintDto(
    Guid Id,
    Guid ProjectId,
    string Name,
    string? Goal,
    SprintStatus Status,
    DateOnly StartDate,
    DateOnly EndDate,
    DateTime? StartedAt,
    DateTime? CompletedAt,
    decimal CommittedPoints,
    decimal CompletedPoints,
    int TotalTasks,
    int DoneTasks,
    DateTime CreatedAt);

public record BacklogResponseDto(
    Guid ProjectId,
    List<SprintWithTasksDto> Sprints,
    List<TaskSummaryDto> BacklogTasks);

public record SprintWithTasksDto(
    SprintDto Sprint,
    List<TaskSummaryDto> Tasks);

public record SprintCompletionPreviewDto(
    Guid SprintId,
    string SprintName,
    int DoneTaskCount,
    decimal DoneStoryPoints,
    int IncompleteTaskCount,
    decimal IncompleteStoryPoints,
    List<TaskSummaryDto> IncompleteTasks,
    List<SprintDto> AvailablePlannedSprints);

public record CompleteSprintResultDto(
    SprintDto CompletedSprint,
    int LockedDoneTaskCount,
    int CarriedOverTaskCount,
    string? CarryOverAction,
    Guid? TargetSprintId,
    string? TargetSprintName);
