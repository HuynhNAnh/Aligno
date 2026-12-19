using Aligno.Domain.Enums;
using Aligno.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aligno.Infrastructure.Ml;

public record ExtractedTrainingData(
    int RealCompletedTasksCount,
    List<DelayRiskInput> RealDelaySamples,
    List<RejectionRiskInput> RealRejectionSamples,
    List<TaskTextInput> RealTextEffortSamples);

public record LiveTaskFeatureBundle(
    Guid TaskId,
    string TaskCode,
    string Title,
    WorkTaskStatus Status,
    DateTime? DueDate,
    string? AssigneeName,
    DelayRiskInput DelayInput,
    RejectionRiskInput RejectionInput);

public record CandidateMemberProfile(
    Guid UserId,
    string FullName,
    string Email,
    string? JobTitle,
    ProjectRole ProjectRole,
    int ActiveTaskCount,
    int CompletedTaskCount,
    float HistoricalOnTimeRate,
    float HistoricalRejectionRate,
    string SkillCorpusText);

public class MlFeatureExtractor
{
    private const float PriorOnTimeRate = 0.78f;
    private const float PriorRejectionRate = 0.15f;
    private const float PriorStrength = 4f;

    private readonly AlignoDbContext _db;

    public MlFeatureExtractor(AlignoDbContext db)
    {
        _db = db;
    }

    public async Task<ExtractedTrainingData> ExtractRealTrainingDataAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;

        var tasks = await _db.Tasks.AsNoTracking()
            .Where(t => !t.Project.IsDeleted && !t.Project.Workspace.IsDeleted && t.Status != WorkTaskStatus.Cancelled)
            .Select(t => new
            {
                t.Id,
                t.Title,
                t.Description,
                t.TaskType,
                t.Priority,
                t.Status,
                t.EstimateHours,
                t.TotalLoggedMinutes,
                t.AssigneeId,
                t.DueDate,
                t.CreatedAt,
                t.CompletedAt,
                t.ReopenCount,
                SubtaskTotal = t.Subtasks.Count,
                SubtaskDone = t.Subtasks.Count(s => s.IsCompleted),
                AttachmentCount = t.Attachments.Count,
                OpenBlockerCount = t.Dependencies.Count(d =>
                    d.DependencyType == DependencyType.BlockedBy &&
                    d.DependsOnTask.Status != WorkTaskStatus.Done &&
                    d.DependsOnTask.Status != WorkTaskStatus.Cancelled),
                RejectedReviewCount = t.Reviews.Count(r => r.Decision == ReviewDecision.Rejected),
                DecidedReviewCount = t.Reviews.Count(r => r.Decision != ReviewDecision.Pending)
            })
            .ToListAsync(ct);

        // Compute per-assignee Bayesian-smoothed statistics
        var activeWipByUser = tasks
            .Where(t => t.AssigneeId.HasValue && t.Status != WorkTaskStatus.Done)
            .GroupBy(t => t.AssigneeId!.Value)
            .ToDictionary(g => g.Key, g => g.Count());

        var onTimeRateByUser = tasks
            .Where(t => t.AssigneeId.HasValue && t.Status == WorkTaskStatus.Done && t.DueDate.HasValue && t.CompletedAt.HasValue)
            .GroupBy(t => t.AssigneeId!.Value)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var total = g.Count();
                    var onTime = g.Count(x => x.CompletedAt!.Value <= x.DueDate!.Value);
                    return (onTime + PriorStrength * PriorOnTimeRate) / (total + PriorStrength);
                });

        var rejectRateByUser = tasks
            .Where(t => t.AssigneeId.HasValue && t.DecidedReviewCount > 0)
            .GroupBy(t => t.AssigneeId!.Value)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var totalReviews = g.Sum(x => x.DecidedReviewCount);
                    var rejectedReviews = g.Sum(x => x.RejectedReviewCount);
                    return (rejectedReviews + PriorStrength * PriorRejectionRate) / (totalReviews + PriorStrength);
                });

        var realDelaySamples = new List<DelayRiskInput>();
        var realRejectionSamples = new List<RejectionRiskInput>();
        var realTextEffortSamples = new List<TaskTextInput>();

        var completedCount = 0;

        foreach (var t in tasks)
        {
            var estHours = (float)(t.EstimateHours ?? InferDefaultHours(t.TaskType));
            var loggedHours = t.TotalLoggedMinutes / 60f;
            var progress = ComputeProgressRatio(t.Status, t.SubtaskTotal, t.SubtaskDone);
            var wip = t.AssigneeId.HasValue && activeWipByUser.TryGetValue(t.AssigneeId.Value, out var w) ? w : 1;
            var onTimeRate = t.AssigneeId.HasValue && onTimeRateByUser.TryGetValue(t.AssigneeId.Value, out var ot) ? ot : PriorOnTimeRate;
            var rejectRate = t.AssigneeId.HasValue && rejectRateByUser.TryGetValue(t.AssigneeId.Value, out var rr) ? rr : PriorRejectionRate;

            // 1. Delay training rows: completed tasks with DueDate OR already overdue open tasks
            if (t.Status == WorkTaskStatus.Done)
            {
                completedCount++;
                if (t.DueDate.HasValue && t.CompletedAt.HasValue)
                {
                    var refTime = t.CreatedAt.AddTicks((t.CompletedAt.Value - t.CreatedAt).Ticks / 2);
                    var daysUntilDue = Math.Clamp((float)(t.DueDate.Value - refTime).TotalDays, -14f, 60f);
                    realDelaySamples.Add(new DelayRiskInput
                    {
                        TaskTypeCode = (float)t.TaskType,
                        PriorityLevel = (float)t.Priority,
                        EstimateHours = estHours,
                        DaysUntilDue = daysUntilDue,
                        ProgressRatio = 0.5f,
                        LoggedToEstimateRatio = Math.Clamp(loggedHours / Math.Max(1f, estHours), 0f, 3f),
                        ReopenCount = t.ReopenCount,
                        OpenBlockerCount = t.OpenBlockerCount,
                        AssigneeActiveTaskCount = wip,
                        AssigneeHistoricalOnTimeRate = onTimeRate,
                        TaskAgeDays = Math.Clamp((float)(t.CompletedAt.Value - t.CreatedAt).TotalDays, 0.2f, 90f),
                        IsDelayed = t.CompletedAt.Value > t.DueDate.Value
                    });
                }
            }
            else if (t.DueDate.HasValue && t.DueDate.Value < now)
            {
                realDelaySamples.Add(new DelayRiskInput
                {
                    TaskTypeCode = (float)t.TaskType,
                    PriorityLevel = (float)t.Priority,
                    EstimateHours = estHours,
                    DaysUntilDue = Math.Clamp((float)(t.DueDate.Value - now).TotalDays, -14f, 0f),
                    ProgressRatio = progress,
                    LoggedToEstimateRatio = Math.Clamp(loggedHours / Math.Max(1f, estHours), 0f, 3f),
                    ReopenCount = t.ReopenCount,
                    OpenBlockerCount = t.OpenBlockerCount,
                    AssigneeActiveTaskCount = wip,
                    AssigneeHistoricalOnTimeRate = onTimeRate,
                    TaskAgeDays = Math.Clamp((float)(now - t.CreatedAt).TotalDays, 0.2f, 90f),
                    IsDelayed = true
                });
            }

            // 2. Rejection training rows: tasks that went through PM review or were completed
            if (t.DecidedReviewCount > 0 || t.Status == WorkTaskStatus.Done)
            {
                realRejectionSamples.Add(new RejectionRiskInput
                {
                    TaskTypeCode = (float)t.TaskType,
                    PriorityLevel = (float)t.Priority,
                    EstimateHours = estHours,
                    DescriptionLength = t.Description?.Length ?? 0,
                    SubtaskCount = t.SubtaskTotal,
                    SubtaskCompletionRate = t.SubtaskTotal > 0 ? (float)t.SubtaskDone / t.SubtaskTotal : 1f,
                    HasAttachmentEvidence = t.AttachmentCount > 0 ? 1f : 0f,
                    AssigneeHistoricalRejectionRate = rejectRate,
                    PriorReopenCount = Math.Max(0, t.ReopenCount - (t.RejectedReviewCount > 0 ? 1 : 0)),
                    LoggedHours = loggedHours,
                    WasRejected = t.RejectedReviewCount > 0 || t.ReopenCount > 0
                });
            }

            // 3. Text classification & effort regression rows
            var combinedText = BuildCombinedText(t.Title, t.Description);
            var actualHours = loggedHours >= 0.5f
                ? loggedHours
                : (t.EstimateHours.HasValue && t.EstimateHours.Value >= 0.5m ? (float)t.EstimateHours.Value : 0f);

            if (t.Status == WorkTaskStatus.Done && actualHours >= 0.5f && combinedText.Length >= 4)
            {
                realTextEffortSamples.Add(new TaskTextInput
                {
                    CombinedText = combinedText,
                    TaskTypeCode = (float)t.TaskType,
                    PriorityLevel = (float)t.Priority,
                    DescriptionWordCount = CountWords(t.Description),
                    SubtaskCount = t.SubtaskTotal,
                    TaskTypeLabel = t.TaskType.ToString(),
                    PriorityLabel = t.Priority.ToString(),
                    ActualHours = Math.Clamp(actualHours, 0.5f, 80f)
                });
            }
        }

        return new ExtractedTrainingData(completedCount, realDelaySamples, realRejectionSamples, realTextEffortSamples);
    }

    public async Task<List<LiveTaskFeatureBundle>> ExtractProjectOpenTaskFeaturesAsync(Guid projectId, CancellationToken ct = default)
    {
        var openTaskIds = await _db.Tasks.AsNoTracking()
            .Where(t => t.ProjectId == projectId && t.Status != WorkTaskStatus.Done && t.Status != WorkTaskStatus.Cancelled)
            .Select(t => t.Id)
            .ToListAsync(ct);

        if (openTaskIds.Count == 0) return [];
        return await ExtractTaskFeaturesByIdsAsync(projectId, openTaskIds, ct);
    }

    public async Task<LiveTaskFeatureBundle?> ExtractSingleTaskFeatureAsync(Guid projectId, Guid taskId, CancellationToken ct = default)
    {
        var bundles = await ExtractTaskFeaturesByIdsAsync(projectId, [taskId], ct);
        return bundles.FirstOrDefault();
    }

    private async Task<List<LiveTaskFeatureBundle>> ExtractTaskFeaturesByIdsAsync(
        Guid projectId,
        List<Guid> taskIds,
        CancellationToken ct)
    {
        var now = DateTime.UtcNow;

        var tasks = await _db.Tasks.AsNoTracking()
            .Where(t => t.ProjectId == projectId && taskIds.Contains(t.Id))
            .Select(t => new
            {
                t.Id,
                t.TaskCode,
                t.Title,
                t.Description,
                t.TaskType,
                t.Priority,
                t.Status,
                t.EstimateHours,
                t.TotalLoggedMinutes,
                t.AssigneeId,
                AssigneeName = t.Assignee != null ? t.Assignee.FullName : null,
                t.DueDate,
                t.CreatedAt,
                t.ReopenCount,
                SubtaskTotal = t.Subtasks.Count,
                SubtaskDone = t.Subtasks.Count(s => s.IsCompleted),
                AttachmentCount = t.Attachments.Count,
                OpenBlockerCount = t.Dependencies.Count(d =>
                    d.DependencyType == DependencyType.BlockedBy &&
                    d.DependsOnTask.Status != WorkTaskStatus.Done &&
                    d.DependsOnTask.Status != WorkTaskStatus.Cancelled)
            })
            .ToListAsync(ct);

        var assigneeIds = tasks.Where(t => t.AssigneeId.HasValue).Select(t => t.AssigneeId!.Value).Distinct().ToList();
        var memberStats = await GetMemberStatisticsAsync(assigneeIds, ct);

        var result = new List<LiveTaskFeatureBundle>(tasks.Count);
        foreach (var t in tasks)
        {
            var estHours = (float)(t.EstimateHours ?? InferDefaultHours(t.TaskType));
            var loggedHours = t.TotalLoggedMinutes / 60f;
            var progress = ComputeProgressRatio(t.Status, t.SubtaskTotal, t.SubtaskDone);
            var daysUntilDue = t.DueDate.HasValue
                ? Math.Clamp((float)(t.DueDate.Value - now).TotalDays, -14f, 60f)
                : 10f; // neutral horizon if no DueDate set

            var stats = t.AssigneeId.HasValue && memberStats.TryGetValue(t.AssigneeId.Value, out var st)
                ? st
                : new MemberStats(1, 0, PriorOnTimeRate, PriorRejectionRate);

            var delayInput = new DelayRiskInput
            {
                TaskTypeCode = (float)t.TaskType,
                PriorityLevel = (float)t.Priority,
                EstimateHours = estHours,
                DaysUntilDue = daysUntilDue,
                ProgressRatio = progress,
                LoggedToEstimateRatio = Math.Clamp(loggedHours / Math.Max(1f, estHours), 0f, 3f),
                ReopenCount = t.ReopenCount,
                OpenBlockerCount = t.OpenBlockerCount,
                AssigneeActiveTaskCount = Math.Max(1, stats.ActiveWip),
                AssigneeHistoricalOnTimeRate = stats.OnTimeRate,
                TaskAgeDays = Math.Clamp((float)(now - t.CreatedAt).TotalDays, 0.1f, 90f)
            };

            var rejectionInput = new RejectionRiskInput
            {
                TaskTypeCode = (float)t.TaskType,
                PriorityLevel = (float)t.Priority,
                EstimateHours = estHours,
                DescriptionLength = t.Description?.Length ?? 0,
                SubtaskCount = t.SubtaskTotal,
                SubtaskCompletionRate = t.SubtaskTotal > 0 ? (float)t.SubtaskDone / t.SubtaskTotal : 1f,
                HasAttachmentEvidence = t.AttachmentCount > 0 ? 1f : 0f,
                AssigneeHistoricalRejectionRate = stats.RejectionRate,
                PriorReopenCount = t.ReopenCount,
                LoggedHours = loggedHours
            };

            result.Add(new LiveTaskFeatureBundle(
                t.Id, t.TaskCode, t.Title, t.Status, t.DueDate, t.AssigneeName, delayInput, rejectionInput));
        }

        return result;
    }

    public async Task<List<CandidateMemberProfile>> ExtractProjectMemberProfilesAsync(Guid projectId, CancellationToken ct = default)
    {
        var members = await _db.ProjectMembers.AsNoTracking()
            .Where(pm => pm.ProjectId == projectId && pm.Role != ProjectRole.Viewer && pm.User.Status == UserStatus.Active)
            .Select(pm => new
            {
                pm.UserId,
                pm.User.FullName,
                pm.User.Email,
                pm.User.JobTitle,
                pm.Role
            })
            .ToListAsync(ct);

        if (members.Count == 0) return [];

        var userIds = members.Select(m => m.UserId).ToList();
        var memberStats = await GetMemberStatisticsAsync(userIds, ct);

        // Fetch recent completed tasks (across workspaces the user worked in) to build skill corpus
        var completedHistory = await _db.Tasks.AsNoTracking()
            .Where(t => t.AssigneeId.HasValue && userIds.Contains(t.AssigneeId.Value) && t.Status == WorkTaskStatus.Done)
            .OrderByDescending(t => t.CompletedAt)
            .Select(t => new
            {
                UserId = t.AssigneeId!.Value,
                t.Title,
                t.Description,
                t.TaskType
            })
            .Take(400)
            .ToListAsync(ct);

        var historyByUser = completedHistory
            .GroupBy(x => x.UserId)
            .ToDictionary(g => g.Key, g => g.Take(25).ToList());

        var profiles = new List<CandidateMemberProfile>(members.Count);
        foreach (var m in members)
        {
            var stats = memberStats.TryGetValue(m.UserId, out var st)
                ? st
                : new MemberStats(0, 0, PriorOnTimeRate, PriorRejectionRate);

            var corpusParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(m.JobTitle))
            {
                // Weight job title keywords twice for cold-start skill matching
                corpusParts.Add(m.JobTitle);
                corpusParts.Add(m.JobTitle);
            }

            if (historyByUser.TryGetValue(m.UserId, out var doneList))
            {
                foreach (var h in doneList)
                {
                    corpusParts.Add(h.Title);
                    if (!string.IsNullOrWhiteSpace(h.Description))
                    {
                        corpusParts.Add(h.Description.Length > 180 ? h.Description[..180] : h.Description);
                    }
                    corpusParts.Add(h.TaskType.ToString());
                }
            }

            profiles.Add(new CandidateMemberProfile(
                m.UserId,
                m.FullName,
                m.Email,
                m.JobTitle,
                m.Role,
                stats.ActiveWip,
                stats.CompletedCount,
                stats.OnTimeRate,
                stats.RejectionRate,
                string.Join(" ", corpusParts).ToLowerInvariant()));
        }

        return profiles;
    }

    private sealed record MemberStats(int ActiveWip, int CompletedCount, float OnTimeRate, float RejectionRate);

    private async Task<Dictionary<Guid, MemberStats>> GetMemberStatisticsAsync(List<Guid> userIds, CancellationToken ct)
    {
        if (userIds.Count == 0) return [];

        var userTasks = await _db.Tasks.AsNoTracking()
            .Where(t => t.AssigneeId.HasValue && userIds.Contains(t.AssigneeId.Value) && t.Status != WorkTaskStatus.Cancelled && !t.Project.IsDeleted)
            .Select(t => new
            {
                UserId = t.AssigneeId!.Value,
                t.Status,
                t.DueDate,
                t.CompletedAt,
                RejectedCount = t.Reviews.Count(r => r.Decision == ReviewDecision.Rejected),
                DecidedCount = t.Reviews.Count(r => r.Decision != ReviewDecision.Pending)
            })
            .ToListAsync(ct);

        return userTasks
            .GroupBy(x => x.UserId)
            .ToDictionary(g => g.Key, g =>
            {
                var wip = g.Count(x => x.Status != WorkTaskStatus.Done);
                var done = g.Count(x => x.Status == WorkTaskStatus.Done);
                var withDue = g.Where(x => x.Status == WorkTaskStatus.Done && x.DueDate.HasValue && x.CompletedAt.HasValue).ToList();
                var onTimeCount = withDue.Count(x => x.CompletedAt!.Value <= x.DueDate!.Value);
                var onTimeRate = (onTimeCount + PriorStrength * PriorOnTimeRate) / (withDue.Count + PriorStrength);

                var decidedReviews = g.Sum(x => x.DecidedCount);
                var rejectedReviews = g.Sum(x => x.RejectedCount);
                var rejectRate = (rejectedReviews + PriorStrength * PriorRejectionRate) / (decidedReviews + PriorStrength);

                return new MemberStats(wip, done, onTimeRate, rejectRate);
            });
    }

    public static string BuildCombinedText(string title, string? description)
    {
        var text = string.IsNullOrWhiteSpace(description) ? title : $"{title} {description}";
        return text.Trim().ToLowerInvariant();
    }

    public static int CountWords(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? 0
            : text.Split([' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries).Length;

    public static decimal InferDefaultHours(TaskType type) => type switch
    {
        TaskType.Story => 12m,
        TaskType.Task => 5m,
        TaskType.Bug => 4m,
        _ => 4m
    };

    private static float ComputeProgressRatio(WorkTaskStatus status, int subtaskTotal, int subtaskDone)
    {
        if (subtaskTotal > 0)
        {
            var subRatio = (float)subtaskDone / subtaskTotal;
            return status switch
            {
                WorkTaskStatus.Done => 1f,
                WorkTaskStatus.InReview => Math.Max(0.85f, subRatio),
                WorkTaskStatus.InProgress => Math.Clamp(0.20f + 0.65f * subRatio, 0.2f, 0.85f),
                _ => Math.Min(0.5f, subRatio)
            };
        }

        return status switch
        {
            WorkTaskStatus.Done => 1f,
            WorkTaskStatus.InReview => 0.85f,
            WorkTaskStatus.InProgress => 0.45f,
            WorkTaskStatus.Blocked => 0.25f,
            WorkTaskStatus.ToDo => 0.10f,
            _ => 0.05f
        };
    }
}
