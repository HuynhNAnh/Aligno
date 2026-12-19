using System.Text.Json;
using Aligno.Application.Common;
using Aligno.Application.DTOs.Ml;
using Aligno.Application.Interfaces;
using Aligno.Domain.Entities;
using Aligno.Domain.Enums;
using Aligno.Domain.Exceptions;
using Aligno.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Aligno.Infrastructure.Ml;

public class MlPredictionService
{
    private static readonly decimal[] FibonacciPoints = [1m, 2m, 3m, 5m, 8m, 13m];

    private readonly AlignoDbContext _db;
    private readonly IPermissionService _permissions;
    private readonly ICurrentUserService _currentUser;
    private readonly MlFeatureExtractor _extractor;
    private readonly MlModelRegistry _registry;

    public MlPredictionService(
        AlignoDbContext db,
        IPermissionService permissions,
        ICurrentUserService currentUser,
        MlFeatureExtractor extractor,
        MlModelRegistry registry)
    {
        _db = db;
        _permissions = permissions;
        _currentUser = currentUser;
        _extractor = extractor;
        _registry = registry;
    }

    // ==================== UC-48: Delay & PM Rejection Risk Prediction ====================

    public async Task<ProjectRiskSummaryDto> GetProjectRiskAnalysisAsync(Guid userId, Guid projectId, CancellationToken ct = default)
    {
        await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.Viewer, requireWrite: false, ct);

        if (!_registry.IsEnabled || !_registry.IsReady)
        {
            return new ProjectRiskSummaryDto(
                projectId, _registry.IsEnabled, _registry.IsReady,
                0, 0, 0, 0, 0m, _registry.CurrentVersion, _registry.CurrentDataMode, []);
        }

        var bundles = await _extractor.ExtractProjectOpenTaskFeaturesAsync(projectId, ct);
        var predictions = bundles
            .Select(EvaluateTaskRisk)
            .OrderByDescending(x => x.DelayProbability)
            .ThenByDescending(x => x.RejectionProbability)
            .ToList();

        var highDelay = predictions.Count(x => x.DelayRiskLevel == "High");
        var medDelay = predictions.Count(x => x.DelayRiskLevel == "Medium");
        var highReject = predictions.Count(x => x.RejectionRiskLevel == "High");
        var avgDelay = predictions.Count > 0
            ? Math.Round(predictions.Average(x => x.DelayProbability), 4)
            : 0m;

        return new ProjectRiskSummaryDto(
            projectId,
            true,
            true,
            predictions.Count,
            highDelay,
            medDelay,
            highReject,
            avgDelay,
            _registry.CurrentVersion,
            _registry.CurrentDataMode,
            predictions);
    }

    public async Task<TaskRiskPredictionDto> GetTaskRiskAsync(Guid userId, Guid taskId, CancellationToken ct = default)
    {
        var taskInfo = await _db.Tasks.AsNoTracking()
            .Where(t => t.Id == taskId)
            .Select(t => new { t.Id, t.ProjectId })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Không tìm thấy công việc.");

        await _permissions.EnsureProjectRoleAsync(userId, taskInfo.ProjectId, ProjectRole.Viewer, requireWrite: false, ct);
        EnsureMlReadyForInference();

        var bundle = await _extractor.ExtractSingleTaskFeatureAsync(taskInfo.ProjectId, taskId, ct)
            ?? throw new NotFoundException("Không tìm thấy công việc.");

        return EvaluateTaskRisk(bundle);
    }

    // ==================== UC-49: Automated Effort, Type & Priority Suggestion ====================

    public async Task<TaskSuggestionDto> SuggestTaskAttributesAsync(
        Guid userId,
        Guid projectId,
        TaskSuggestionRequest req,
        CancellationToken ct = default)
    {
        await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.TeamMember, requireWrite: false, ct);
        EnsureMlReadyForInference();

        return PredictTaskSuggestionCore(req);
    }

    // ==================== UC-50: Hybrid Assignee Recommendation ====================

    public async Task<AssigneeRecommendationResponseDto> RecommendAssigneesAsync(
        Guid userId,
        Guid projectId,
        AssigneeRecommendationRequest req,
        CancellationToken ct = default)
    {
        await _permissions.EnsureProjectRoleAsync(userId, projectId, ProjectRole.TeamMember, requireWrite: false, ct);
        EnsureMlReadyForInference();

        var profiles = await _extractor.ExtractProjectMemberProfilesAsync(projectId, ct);
        if (profiles.Count == 0)
        {
            return new AssigneeRecommendationResponseDto(projectId, _registry.CurrentVersion, _registry.CurrentDataMode, []);
        }

        // Fill missing attributes using UC-49 models when user hasn't picked Type/Priority/Estimate yet
        var suggested = PredictTaskSuggestionCore(new TaskSuggestionRequest(req.Title, req.Description, 0));
        var taskType = req.TaskType ?? suggested.SuggestedTaskType;
        var priority = req.Priority ?? suggested.SuggestedPriority;
        var estimateHours = (float)(req.EstimateHours ?? suggested.PredictedEstimateHours);
        var daysUntilDue = req.DueDate.HasValue
            ? Math.Clamp((float)(req.DueDate.Value - DateTime.UtcNow).TotalDays, 0.5f, 60f)
            : Math.Clamp(estimateHours / 3f + 2f, 2f, 21f);

        var queryText = MlFeatureExtractor.BuildCombinedText(req.Title, req.Description) + " " + taskType.ToString().ToLowerInvariant();
        var corpora = profiles.Select(p => p.SkillCorpusText).ToList();
        var skillSimilarities = _registry.ComputeSkillSimilarities(queryText, corpora);

        var candidates = new List<AssigneeCandidateDto>(profiles.Count);
        for (var i = 0; i < profiles.Count; i++)
        {
            var p = profiles[i];
            var skillSim = skillSimilarities[i];

            // Hypothetical Delay Risk inference for candidate p
            var delayOut = _registry.PredictDelayRisk(new DelayRiskInput
            {
                TaskTypeCode = (float)taskType,
                PriorityLevel = (float)priority,
                EstimateHours = estimateHours,
                DaysUntilDue = daysUntilDue,
                ProgressRatio = 0.1f,
                LoggedToEstimateRatio = 0f,
                ReopenCount = 0f,
                OpenBlockerCount = 0f,
                AssigneeActiveTaskCount = p.ActiveTaskCount + 1,
                AssigneeHistoricalOnTimeRate = p.HistoricalOnTimeRate,
                TaskAgeDays = 0.2f
            });

            // Hypothetical Rejection Risk inference for candidate p
            var rejectOut = _registry.PredictRejectionRisk(new RejectionRiskInput
            {
                TaskTypeCode = (float)taskType,
                PriorityLevel = (float)priority,
                EstimateHours = estimateHours,
                DescriptionLength = req.Description?.Length ?? 0,
                SubtaskCount = 0,
                SubtaskCompletionRate = 1f,
                HasAttachmentEvidence = 1f,
                AssigneeHistoricalRejectionRate = p.HistoricalRejectionRate,
                PriorReopenCount = 0f,
                LoggedHours = estimateHours
            });

            var predictedOnTime = Math.Clamp(1f - delayOut.Probability, 0.05f, 0.99f);
            var predictedApproval = Math.Clamp(1f - rejectOut.Probability, 0.05f, 0.99f);
            var loadBalance = 1f / (1f + p.ActiveTaskCount / 4.0f);

            var rawScore = 0.35f * skillSim + 0.30f * predictedOnTime + 0.20f * predictedApproval + 0.15f * loadBalance;
            var matchScore = Math.Round((decimal)Math.Clamp(rawScore, 0f, 1f) * 100m, 1);

            var reasons = new List<string>(3);
            if (skillSim >= 0.45f) reasons.Add("Hồ sơ kỹ năng & lịch sử khớp tốt với nội dung việc");
            if (p.ActiveTaskCount <= 2) reasons.Add($"Tải hiện tại nhẹ ({p.ActiveTaskCount} việc đang mở)");
            else if (p.ActiveTaskCount >= 5) reasons.Add($"Đang gánh tải cao ({p.ActiveTaskCount} việc mở)");
            if (predictedOnTime >= 0.72f) reasons.Add($"Dự báo đúng hạn {Math.Round(predictedOnTime * 100)}%");
            if (predictedApproval >= 0.80f && reasons.Count < 3) reasons.Add($"Tỷ lệ đạt duyệt lần 1 cao ({Math.Round(predictedApproval * 100)}%)");
            if (reasons.Count == 0) reasons.Add("Ứng viên khả dụng trong dự án");

            candidates.Add(new AssigneeCandidateDto(
                p.UserId,
                p.FullName,
                p.Email,
                p.JobTitle,
                p.ProjectRole,
                matchScore,
                Math.Round((decimal)skillSim * 100m, 1),
                Math.Round((decimal)predictedOnTime * 100m, 1),
                Math.Round((decimal)predictedApproval * 100m, 1),
                p.ActiveTaskCount,
                p.CompletedTaskCount,
                reasons.Take(3).ToList()));
        }

        var ranked = candidates
            .OrderByDescending(c => c.MatchScore)
            .ThenBy(c => c.ActiveTaskCount)
            .Take(Math.Clamp(req.TopN, 1, 20))
            .ToList();

        return new AssigneeRecommendationResponseDto(projectId, _registry.CurrentVersion, _registry.CurrentDataMode, ranked);
    }

    // ==================== UC-51: System Admin MLOps Lite ====================

    public async Task<MlSystemStatusDto> GetAdminMlStatusAsync(Guid actorId, CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);
        return _registry.GetSystemStatus();
    }

    public async Task<MlSystemStatusDto> TriggerRetrainAsync(Guid? actorId, string triggerSource, CancellationToken ct = default)
    {
        if (actorId.HasValue)
        {
            await _permissions.EnsureSystemAdminAsync(actorId.Value, ct);
        }

        var extracted = await _extractor.ExtractRealTrainingDataAsync(ct);
        var summary = await _registry.TrainAllModelsAsync(extracted, ct);

        double GetMetric(string modelKey, string metricKey) =>
            summary.Models.FirstOrDefault(m => m.ModelKey == modelKey)?.Metrics.GetValueOrDefault(metricKey, 0.0) ?? 0.0;

        _db.SystemAuditLogs.Add(new SystemAuditLog
        {
            ActorId = actorId,
            Action = actorId.HasValue ? "ADMIN_ML_RETRAINED" : "ML_MODEL_TRAINED",
            TargetEntity = "MlModelRegistry",
            TargetEntityId = summary.Version,
            IpAddress = actorId.HasValue ? _currentUser.IpAddress : null,
            UserAgent = actorId.HasValue ? _currentUser.UserAgent : "BackgroundWorker",
            MetadataJson = JsonSerializer.Serialize(new
            {
                trigger = triggerSource,
                version = summary.Version,
                dataMode = summary.DataMode,
                realSamples = summary.RealCompletedTasks,
                totalDurationMs = summary.TotalDurationMs,
                delayAuc = GetMetric("delay_risk", "auc"),
                rejectionAuc = GetMetric("rejection_risk", "auc"),
                effortMae = GetMetric("effort_hours", "maeHours"),
                taskTypeAcc = GetMetric("task_type", "macroAccuracy"),
                priorityAcc = GetMetric("priority", "macroAccuracy")
            })
        });

        await _db.SaveChangesAsync(ct);
        return _registry.GetSystemStatus();
    }

    public async Task<MlSystemStatusDto> UpdateMlConfigAsync(Guid actorId, MlConfigUpdateRequest req, CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        _registry.UpdateConfig(req.Enabled, req.AutoRetrainIntervalHours);

        _db.SystemAuditLogs.Add(new SystemAuditLog
        {
            ActorId = actorId,
            Action = "ADMIN_ML_CONFIG_UPDATED",
            TargetEntity = "MlModelRegistry",
            TargetEntityId = "config",
            IpAddress = _currentUser.IpAddress,
            UserAgent = _currentUser.UserAgent,
            MetadataJson = JsonSerializer.Serialize(new
            {
                enabled = _registry.IsEnabled,
                autoRetrainIntervalHours = _registry.AutoRetrainIntervalHours
            })
        });

        await _db.SaveChangesAsync(ct);
        return _registry.GetSystemStatus();
    }

    public async Task<PagedResult<MlTrainingHistoryItemDto>> GetTrainingHistoryAsync(
        Guid actorId,
        int page = 1,
        int pageSize = 15,
        CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);

        var query = _db.SystemAuditLogs.AsNoTracking()
            .Where(a => a.Action == "ML_MODEL_TRAINED" || a.Action == "ADMIN_ML_RETRAINED");

        var total = await query.CountAsync(ct);
        var raw = await query
            .OrderByDescending(a => a.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new
            {
                a.Id,
                ActorEmail = a.Actor != null ? a.Actor.Email : null,
                a.Action,
                a.MetadataJson,
                a.CreatedAt
            })
            .ToListAsync(ct);

        var items = raw.Select(r =>
        {
            string trigger = r.Action == "ADMIN_ML_RETRAINED" ? "ManualAdmin" : "AutoBackground";
            string dataMode = "ColdStartSynthetic";
            int realSamples = 0;
            long durationMs = 0;
            double delayAuc = 0, rejectionAuc = 0, effortMae = 0, taskTypeAcc = 0, priorityAcc = 0;

            if (!string.IsNullOrWhiteSpace(r.MetadataJson))
            {
                try
                {
                    using var doc = JsonDocument.Parse(r.MetadataJson);
                    var root = doc.RootElement;
                    if (root.TryGetProperty("trigger", out var el)) trigger = el.GetString() ?? trigger;
                    if (root.TryGetProperty("dataMode", out el)) dataMode = el.GetString() ?? dataMode;
                    if (root.TryGetProperty("realSamples", out el) && el.TryGetInt32(out var iv)) realSamples = iv;
                    if (root.TryGetProperty("totalDurationMs", out el) && el.TryGetInt64(out var lv)) durationMs = lv;
                    if (root.TryGetProperty("delayAuc", out el) && el.TryGetDouble(out var d1)) delayAuc = d1;
                    if (root.TryGetProperty("rejectionAuc", out el) && el.TryGetDouble(out var d2)) rejectionAuc = d2;
                    if (root.TryGetProperty("effortMae", out el) && el.TryGetDouble(out var d3)) effortMae = d3;
                    if (root.TryGetProperty("taskTypeAcc", out el) && el.TryGetDouble(out var d4)) taskTypeAcc = d4;
                    if (root.TryGetProperty("priorityAcc", out el) && el.TryGetDouble(out var d5)) priorityAcc = d5;
                }
                catch { }
            }

            return new MlTrainingHistoryItemDto(
                r.Id, r.ActorEmail, trigger, dataMode, realSamples, durationMs,
                delayAuc, rejectionAuc, effortMae, taskTypeAcc, priorityAcc, r.CreatedAt);
        }).ToList();

        return PagedResult<MlTrainingHistoryItemDto>.Create(items, total, page, pageSize);
    }

    public async Task<TaskSuggestionDto> RunAdminPlaygroundAsync(Guid actorId, TaskSuggestionRequest req, CancellationToken ct = default)
    {
        await _permissions.EnsureSystemAdminAsync(actorId, ct);
        if (!_registry.IsReady)
            throw new ValidationAppException("Mô hình ML.NET chưa sẵn sàng. Hãy bấm 'Huấn luyện lại ngay'.");

        return PredictTaskSuggestionCore(req);
    }

    // ==================== Core Inference & Explainability Helpers ====================

    private void EnsureMlReadyForInference()
    {
        if (!_registry.IsEnabled)
            throw new ValidationAppException("Tính năng Machine Learning hiện đang được Quản trị viên tạm tắt.");
        if (!_registry.IsReady)
            throw new ValidationAppException("Mô hình Machine Learning đang khởi tạo lần đầu, vui lòng thử lại sau vài giây.");
    }

    private TaskSuggestionDto PredictTaskSuggestionCore(TaskSuggestionRequest req)
    {
        var combinedText = MlFeatureExtractor.BuildCombinedText(req.Title, req.Description);
        var wordCount = MlFeatureExtractor.CountWords(req.Description);

        var typeInput = new TaskTextInput
        {
            CombinedText = combinedText,
            DescriptionWordCount = wordCount,
            SubtaskCount = req.SubtaskCount
        };
        var typePred = _registry.PredictTaskType(typeInput);
        var parsedType = Enum.TryParse<TaskType>(typePred.PredictedLabel, true, out var tt) ? tt : TaskType.Task;
        var typeConf = typePred.Score.Length > 0 ? Math.Clamp(typePred.Score.Max(), 0f, 1f) : 0.5f;

        var prioInput = new TaskTextInput
        {
            CombinedText = combinedText,
            TaskTypeCode = (float)parsedType,
            DescriptionWordCount = wordCount,
            SubtaskCount = req.SubtaskCount
        };
        var prioPred = _registry.PredictPriority(prioInput);
        var parsedPrio = Enum.TryParse<TaskPriority>(prioPred.PredictedLabel, true, out var pr) ? pr : TaskPriority.Medium;
        var prioConf = prioPred.Score.Length > 0 ? Math.Clamp(prioPred.Score.Max(), 0f, 1f) : 0.5f;

        var effortInput = new TaskTextInput
        {
            CombinedText = combinedText,
            TaskTypeCode = (float)parsedType,
            PriorityLevel = (float)parsedPrio,
            DescriptionWordCount = wordCount,
            SubtaskCount = req.SubtaskCount
        };
        var effortPred = _registry.PredictEffortHours(effortInput);
        var rawHours = float.IsNaN(effortPred.PredictedHours) || float.IsInfinity(effortPred.PredictedHours)
            ? (float)MlFeatureExtractor.InferDefaultHours(parsedType)
            : effortPred.PredictedHours;

        var clampedHours = Math.Clamp(rawHours, 0.5f, 80f);
        var roundedHours = Math.Round((decimal)clampedHours * 2m, MidpointRounding.AwayFromZero) / 2m;
        var mae = Math.Clamp((decimal)_registry.EffortMaeHours, 0.5m, 8m);
        var minH = Math.Max(0.5m, Math.Round((roundedHours - mae) * 2m) / 2m);
        var maxH = Math.Min(80m, Math.Round((roundedHours + mae) * 2m) / 2m);
        var storyPoints = MapHoursToFibonacciPoints(roundedHours);

        return new TaskSuggestionDto(
            parsedType,
            Math.Round((decimal)typeConf * 100m, 1),
            parsedPrio,
            Math.Round((decimal)prioConf * 100m, 1),
            roundedHours,
            minH,
            maxH,
            storyPoints,
            _registry.CurrentVersion,
            _registry.CurrentDataMode);
    }

    private TaskRiskPredictionDto EvaluateTaskRisk(LiveTaskFeatureBundle bundle)
    {
        var delayOut = _registry.PredictDelayRisk(bundle.DelayInput);
        var rejectOut = _registry.PredictRejectionRisk(bundle.RejectionInput);

        // If task is already strictly overdue (DaysUntilDue < 0) and not Done, floor delay probability at 0.90
        var delayProb = bundle.DelayInput.DaysUntilDue < 0f && bundle.DueDate.HasValue
            ? Math.Max(delayOut.Probability, 0.90f)
            : Math.Clamp(delayOut.Probability, 0.01f, 0.99f);

        var rejectProb = Math.Clamp(rejectOut.Probability, 0.01f, 0.99f);
        var reasons = BuildExplainabilityReasons(bundle, delayOut.FeatureContributions, rejectOut.FeatureContributions);

        return new TaskRiskPredictionDto(
            bundle.TaskId,
            bundle.TaskCode,
            bundle.Title,
            bundle.Status,
            bundle.DueDate,
            bundle.AssigneeName,
            Math.Round((decimal)delayProb, 4),
            ClassifyRiskLevel(delayProb),
            Math.Round((decimal)rejectProb, 4),
            ClassifyRiskLevel(rejectProb),
            reasons,
            _registry.CurrentDataMode);
    }

    private static List<RiskFactorDto> BuildExplainabilityReasons(
        LiveTaskFeatureBundle bundle,
        float[]? delayContribs,
        float[]? rejectContribs)
    {
        var factors = new List<RiskFactorDto>();
        var d = bundle.DelayInput;
        var r = bundle.RejectionInput;

        if (delayContribs is { Length: >= 11 })
        {
            for (var i = 0; i < MlModelRegistry.DelayFeatureNames.Length; i++)
            {
                var c = delayContribs[i];
                if (c <= 0.05f) continue;

                var key = MlModelRegistry.DelayFeatureNames[i];
                var label = key switch
                {
                    nameof(DelayRiskInput.DaysUntilDue) when d.DaysUntilDue < 0f => "Công việc đã quá hạn chót cần xử lý ngay",
                    nameof(DelayRiskInput.DaysUntilDue) when d.DaysUntilDue <= 3f => $"Hạn chót cận kề (còn {MathF.Max(0.1f, d.DaysUntilDue):0.0} ngày)",
                    nameof(DelayRiskInput.OpenBlockerCount) when d.OpenBlockerCount > 0f => $"Đang bị chặn bởi {(int)d.OpenBlockerCount} công việc phụ thuộc (BlockedBy)",
                    nameof(DelayRiskInput.ReopenCount) when d.ReopenCount > 0f => $"Đã từng bị PM từ chối/mở lại {(int)d.ReopenCount} lần",
                    nameof(DelayRiskInput.AssigneeActiveTaskCount) when d.AssigneeActiveTaskCount >= 4f => $"Người phụ trách đang gánh {(int)d.AssigneeActiveTaskCount} việc song song",
                    nameof(DelayRiskInput.ProgressRatio) when d.ProgressRatio < 0.45f => $"Tiến độ hoàn thiện hiện tại còn thấp ({MathF.Round(d.ProgressRatio * 100)}%)",
                    nameof(DelayRiskInput.LoggedToEstimateRatio) when d.LoggedToEstimateRatio >= 0.85f => $"Giờ đã làm đạt {MathF.Round(d.LoggedToEstimateRatio * 100)}% ước lượng ban đầu",
                    nameof(DelayRiskInput.AssigneeHistoricalOnTimeRate) when d.AssigneeHistoricalOnTimeRate < 0.72f => $"Tỷ lệ đúng hạn lịch sử của người phụ trách ở mức {MathF.Round(d.AssigneeHistoricalOnTimeRate * 100)}%",
                    nameof(DelayRiskInput.TaskAgeDays) when d.TaskAgeDays >= 7f => $"Công việc đã mở {MathF.Round(d.TaskAgeDays)} ngày chưa hoàn tất",
                    _ => null
                };

                if (label is not null)
                {
                    factors.Add(new RiskFactorDto(key, label, "IncreasesDelayRisk", MathF.Round(c, 3)));
                }
            }
        }

        if (rejectContribs is { Length: >= 10 })
        {
            for (var i = 0; i < MlModelRegistry.RejectionFeatureNames.Length; i++)
            {
                var c = rejectContribs[i];
                if (c <= 0.06f) continue;

                var key = MlModelRegistry.RejectionFeatureNames[i];
                var label = key switch
                {
                    nameof(RejectionRiskInput.HasAttachmentEvidence) when r.HasAttachmentEvidence < 0.5f => "Chưa đính kèm tệp minh chứng kết quả trước khi nộp PM duyệt",
                    nameof(RejectionRiskInput.DescriptionLength) when r.DescriptionLength < 50f => "Mô tả yêu cầu khá ngắn, dễ sai lệch tiêu chí nghiệm thu",
                    nameof(RejectionRiskInput.SubtaskCompletionRate) when r.SubtaskCount > 0 && r.SubtaskCompletionRate < 0.9f => $"Mới hoàn thành {MathF.Round(r.SubtaskCompletionRate * 100)}% đầu việc con",
                    nameof(RejectionRiskInput.AssigneeHistoricalRejectionRate) when r.AssigneeHistoricalRejectionRate > 0.25f => "Tỷ lệ phải chỉnh sửa khi duyệt gần đây cao",
                    _ => null
                };

                if (label is not null && factors.All(f => f.Label != label))
                {
                    factors.Add(new RiskFactorDto(key, label, "IncreasesRejectionRisk", MathF.Round(c, 3)));
                }
            }
        }

        if (factors.Count == 0)
        {
            factors.Add(new RiskFactorDto("HealthyProgress", "Tiến độ, hạn chót và tải công việc đang ở mức an toàn", "Protective", 0f));
        }

        return factors
            .OrderByDescending(f => f.ContributionScore)
            .Take(3)
            .ToList();
    }

    private static string ClassifyRiskLevel(float prob) => prob switch
    {
        >= 0.65f => "High",
        >= 0.35f => "Medium",
        _ => "Low"
    };

    private static decimal MapHoursToFibonacciPoints(decimal hours)
    {
        var raw = hours / 2.5m;
        return FibonacciPoints.OrderBy(p => Math.Abs(p - raw)).First();
    }
}
