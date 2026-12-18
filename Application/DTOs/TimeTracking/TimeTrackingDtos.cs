using Aligno.Application.DTOs.Tasks;
using Aligno.Domain.Enums;

namespace Aligno.Application.DTOs.TimeTracking;

public record StartTimerRequest(Guid TaskId, string? Note = null, bool ForceSwitch = false);
public record StopTimerRequest(string? Description = null);
public record CreateManualTimeLogRequest(DateOnly WorkDate, int DurationMinutes, string? Description = null);
public record UpdateTimeLogRequest(DateOnly WorkDate, int DurationMinutes, string? Description = null);

public record ActiveTimerDto(
    Guid Id,
    Guid UserId,
    Guid TaskId,
    Guid ProjectId,
    string TaskCode,
    string TaskTitle,
    DateTime StartedAt,
    int AccumulatedSeconds,
    int CurrentTotalSeconds,
    bool IsPaused,
    DateTime? PausedAt,
    string? Note,
    bool AutoPausedBySystem);

public record TimeLogDto(
    Guid Id,
    Guid TaskId,
    string TaskCode,
    string TaskTitle,
    Guid? SprintId,
    string? SprintName,
    UserChipDto User,
    DateOnly WorkDate,
    int DurationMinutes,
    string? Description,
    TimeLogSource Source,
    bool IsLocked,
    DateTime CreatedAt);

public record MemberTimesheetSummaryDto(
    UserChipDto User,
    int TotalMinutes,
    decimal TotalHours,
    int LogCount);

public record TaskEstimateVsActualDto(
    Guid TaskId,
    string TaskCode,
    string Title,
    WorkTaskStatus Status,
    decimal EstimateHours,
    decimal LoggedHours,
    decimal VarianceHours,
    bool IsOverEstimate);

public record ProjectTimesheetDto(
    Guid ProjectId,
    int TotalLoggedMinutes,
    decimal TotalLoggedHours,
    decimal TotalEstimateHours,
    List<MemberTimesheetSummaryDto> ByMember,
    List<TaskEstimateVsActualDto> EstimateVsActual,
    List<TimeLogDto> Logs);
