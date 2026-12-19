using System.Diagnostics;
using System.Text.RegularExpressions;
using Aligno.Application.DTOs.Ml;
using Aligno.Application.Interfaces;
using Aligno.Domain.Enums;
using Aligno.Domain.Exceptions;
using Aligno.Infrastructure.Persistence;
using Aligno.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace Aligno.Infrastructure.Ml;

/// <summary>
/// UC-52: 100% In-Process ML.NET AI Assistant (Aligno Copilot).
/// Combines Model #6 (AssistantIntentClassifier) with Models #1-#5 and live Supabase data
/// under strict RBAC and zero-hallucination confidence gating.
/// </summary>
public partial class MlAssistantService
{
    private const float MinConfidenceThreshold = 0.58f;

    private readonly AlignoDbContext _db;
    private readonly IPermissionService _permissions;
    private readonly MlModelRegistry _registry;
    private readonly MlPredictionService _mlService;
    private readonly ReportService _reportService;
    private readonly AdminService _adminService;

    public MlAssistantService(
        AlignoDbContext db,
        IPermissionService permissions,
        MlModelRegistry registry,
        MlPredictionService mlService,
        ReportService reportService,
        AdminService adminService)
    {
        _db = db;
        _permissions = permissions;
        _registry = registry;
        _mlService = mlService;
        _reportService = reportService;
        _adminService = adminService;
    }

    public async Task<AssistantSuggestionsDto> GetSuggestionsAsync(
        Guid userId,
        Guid? projectId = null,
        CancellationToken ct = default)
    {
        var user = await _db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.FullName, u.SystemRole })
            .FirstOrDefaultAsync(ct)
            ?? throw new UnauthorizedAppException("Phiên đăng nhập không hợp lệ.");

        var isSysAdmin = user.SystemRole == SystemRole.SystemAdmin;
        if (isSysAdmin)
        {
            return new AssistantSuggestionsDto(
                _registry.IsEnabled,
                _registry.IsReady,
                "SystemAdmin",
                $"Xin chào {user.FullName}! Tôi là Trợ lý Quản trị ML.NET nội bộ. Bạn có thể hỏi nhanh tình trạng hệ thống, độ chính xác 6 mô hình ML hoặc thử phân loại công việc.",
                [
                    "Thống kê toàn hệ thống & trạng thái 6 mô hình ML?",
                    "Có tài khoản người dùng nào đang bị khóa không?",
                    "Ước lượng task: Khẩn cấp sửa lỗi bảo mật JWT production",
                    "Bạn hỗ trợ những chức năng nào?"
                ]);
        }

        var hasProject = projectId.HasValue;
        var prompts = hasProject
            ? new List<string>
            {
                "Công việc nào đang có nguy cơ trễ hạn cao nhất?",
                "Có công việc nào đang chờ PM duyệt không?",
                "Hôm nay tôi còn mấy việc chưa xong?",
                "Ai phù hợp nhất để làm API thanh toán PostgreSQL?",
                "Ước lượng task: Khẩn cấp sửa lỗi crash 500 đăng nhập"
            }
            : new List<string>
            {
                "Hôm nay tôi còn mấy việc chưa xong?",
                "Bạn có thể làm được những gì?"
            };

        return new AssistantSuggestionsDto(
            _registry.IsEnabled,
            _registry.IsReady,
            "User",
            $"Xin chào {user.FullName}! Tôi là Trợ lý Dự án Aligno chạy bằng ML.NET nội bộ. Hỏi tôi về rủi ro trễ hạn, gợi ý người làm, ước lượng giờ hoặc tiến độ công việc nhé.",
            prompts);
    }

    public async Task<AssistantChatResponseDto> ChatAsync(
        Guid userId,
        AssistantChatRequest req,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();

        if (!_registry.IsEnabled)
        {
            throw new ValidationAppException("Tính năng Machine Learning & Trợ lý AI hiện đang được Quản trị viên tạm tắt.");
        }
        if (!_registry.IsReady)
        {
            throw new ValidationAppException("Các mô hình ML.NET đang khởi tạo lần đầu, vui lòng thử lại sau vài giây.");
        }

        var user = await _db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.Id, u.FullName, u.SystemRole })
            .FirstOrDefaultAsync(ct)
            ?? throw new UnauthorizedAppException("Phiên đăng nhập không hợp lệ.");

        var isSysAdmin = user.SystemRole == SystemRole.SystemAdmin;
        var message = req.Message.Trim();

        // 1. Predict intent with Model #6 (AssistantIntentClassifier)
        var (predictedIntent, confidence) = _registry.PredictAssistantIntent(message);

        // 2. Entity extraction: detect explicit TaskCode like TKGD-2 or ALG-12
        var taskCodeMatch = TaskCodeRegex().Match(message);
        var detectedTaskCode = taskCodeMatch.Success ? taskCodeMatch.Groups[1].Value.ToUpperInvariant() : null;

        var effectiveIntent = predictedIntent;
        var effectiveConf = confidence;

        if (!string.IsNullOrEmpty(detectedTaskCode) && !isSysAdmin)
        {
            effectiveIntent = "TaskLookup";
            effectiveConf = Math.Max(confidence, 0.92f);
        }
        else if (confidence < MinConfidenceThreshold)
        {
            effectiveIntent = "OutOfScope";
        }

        // 3. Route strictly by Role & Intent
        AssistantChatResponseDto response;
        if (isSysAdmin)
        {
            response = effectiveIntent switch
            {
                "AdminSystemSummary" => await HandleAdminSummaryAsync(userId, effectiveIntent, effectiveConf, sw, ct),
                "EstimateAndClassifyTask" => await HandleAdminPlaygroundEstimateAsync(userId, message, effectiveIntent, effectiveConf, sw, ct),
                "HelpAndCapabilities" => BuildHelpResponse(isSysAdmin: true, effectiveIntent, effectiveConf, sw),
                _ => BuildOutOfScopeResponse(isSysAdmin: true, effectiveIntent, effectiveConf, sw)
            };
        }
        else
        {
            response = effectiveIntent switch
            {
                "AdminSystemSummary" => BuildAdminForbiddenResponse(effectiveConf, sw),
                "HelpAndCapabilities" => BuildHelpResponse(isSysAdmin: false, effectiveIntent, effectiveConf, sw),
                "OutOfScope" => BuildOutOfScopeResponse(isSysAdmin: false, effectiveIntent, effectiveConf, sw),
                "MyTasksStatus" => await HandleMyTasksAsync(userId, req.WorkspaceId, effectiveIntent, effectiveConf, sw, ct),
                "TaskLookup" => await HandleTaskLookupAsync(userId, req.WorkspaceId, req.ProjectId, detectedTaskCode, effectiveIntent, effectiveConf, sw, ct),
                "ProjectRisks" => await HandleProjectRisksAsync(userId, req.ProjectId, effectiveIntent, effectiveConf, sw, ct),
                "PendingReviews" => await HandlePendingReviewsAsync(userId, req.ProjectId, effectiveIntent, effectiveConf, sw, ct),
                "ProjectOverview" => await HandleProjectOverviewAsync(userId, req.ProjectId, effectiveIntent, effectiveConf, sw, ct),
                "TeamWorkload" => await HandleTeamWorkloadAsync(userId, req.ProjectId, effectiveIntent, effectiveConf, sw, ct),
                "RecommendAssignee" => await HandleRecommendAssigneeAsync(userId, req.ProjectId, message, effectiveIntent, effectiveConf, sw, ct),
                "EstimateAndClassifyTask" => await HandleEstimateAndClassifyAsync(userId, req.ProjectId, message, effectiveIntent, effectiveConf, sw, ct),
                _ => BuildOutOfScopeResponse(isSysAdmin: false, effectiveIntent, effectiveConf, sw)
            };
        }

        return response;
    }

    // ==================== User & PM Intent Handlers ====================

    private async Task<AssistantChatResponseDto> HandleMyTasksAsync(
        Guid userId,
        Guid? workspaceId,
        string intent,
        float conf,
        Stopwatch sw,
        CancellationToken ct)
    {
        var paged = await _reportService.GetMyTasksAsync(userId, workspaceId, null, null, null, null, 1, 50, ct);
        var items = paged.Items;
        var open = items.Where(t => t.Status != WorkTaskStatus.Done && t.Status != WorkTaskStatus.Cancelled).ToList();
        var overdue = open.Where(t => t.IsOverdue).ToList();
        var inReview = open.Where(t => t.Status == WorkTaskStatus.InReview).ToList();
        var doneCount = items.Count(t => t.Status == WorkTaskStatus.Done);

        var reply = open.Count == 0
            ? $"Tuyệt vời! Bạn hiện không còn công việc đang mở nào trong không gian làm việc này ({doneCount} việc đã hoàn tất)."
            : $"Bạn hiện có {open.Count} công việc đang mở ({overdue.Count} quá hạn, {inReview.Count} đang chờ PM duyệt) và {doneCount} công việc đã hoàn tất.";

        var cards = open.Take(4).Select(t => new AssistantCardDto(
            $"{t.TaskCode} · {t.Title}",
            $"{t.ProjectName} · Trạng thái: {FormatStatusVi(t.Status)} · Hạn: {(t.DueDate.HasValue ? t.DueDate.Value.ToString("dd/MM") : "Chưa đặt")}",
            t.IsOverdue ? "Quá hạn" : FormatPriorityVi(t.Priority),
            t.IsOverdue ? "danger" : (t.Priority >= TaskPriority.High ? "warning" : "info"),
            "open-task",
            new Dictionary<string, string> { ["taskId"] = t.TaskId.ToString() }
        )).ToList();

        var actions = new List<AssistantActionDto>
        {
            new("Mở mục Việc của tôi", "navigate", new Dictionary<string, string> { ["view"] = "my-tasks" })
        };

        return BuildResponse(reply, intent, conf, sw, cards, actions, [
            "Công việc nào đang có nguy cơ trễ hạn cao nhất?",
            "Tóm tắt tiến độ dự án hiện tại"
        ]);
    }

    private async Task<AssistantChatResponseDto> HandleProjectRisksAsync(
        Guid userId,
        Guid? projectId,
        string intent,
        float conf,
        Stopwatch sw,
        CancellationToken ct)
    {
        if (!projectId.HasValue)
            return BuildNeedProjectResponse(intent, conf, sw);

        var summary = await _mlService.GetProjectRiskAnalysisAsync(userId, projectId.Value, ct);
        if (summary.TotalOpenTasks == 0)
        {
            return BuildResponse(
                "Dự án hiện chưa có công việc đang mở nào để đánh giá rủi ro.",
                intent, conf, sw, [],
                [new("Mở Bảng công việc", "navigate", new Dictionary<string, string> { ["view"] = "board" })],
                ["Tóm tắt tiến độ dự án hiện tại"]);
        }

        var topTasks = summary.Tasks.Take(4).ToList();
        var reply = $"ML.NET đã phân tích {summary.TotalOpenTasks} công việc đang mở: có {summary.HighDelayRiskCount} việc rủi ro trễ CAO, {summary.MediumDelayRiskCount} việc trung bình và {summary.HighRejectionRiskCount} việc có nguy cơ cao bị PM từ chối duyệt.";

        var cards = topTasks.Select(t =>
        {
            var delayPct = Math.Round(t.DelayProbability * 100m, 0);
            var rejPct = Math.Round(t.RejectionProbability * 100m, 0);
            var reason = t.TopReasons.FirstOrDefault()?.Label ?? "Đang theo dõi tiến độ";
            return new AssistantCardDto(
                $"{t.TaskCode} · {t.Title}",
                $"Lý do chính: {reason} · Rủi ro bị từ chối: {rejPct}%",
                $"Trễ {delayPct}%",
                t.DelayRiskLevel == "High" ? "danger" : (t.DelayRiskLevel == "Medium" ? "warning" : "success"),
                "open-task",
                new Dictionary<string, string> { ["taskId"] = t.TaskId.ToString() });
        }).ToList();

        var actions = new List<AssistantActionDto>
        {
            new("Xem trên Bảng công việc", "navigate", new Dictionary<string, string> { ["view"] = "board" }),
            new("Xem Báo cáo dự án", "navigate", new Dictionary<string, string> { ["view"] = "reports" })
        };

        return BuildResponse(reply, intent, conf, sw, cards, actions, [
            "Ai đang bị quá tải công việc?",
            "Có công việc nào đang chờ PM duyệt không?"
        ]);
    }

    private async Task<AssistantChatResponseDto> HandlePendingReviewsAsync(
        Guid userId,
        Guid? projectId,
        string intent,
        float conf,
        Stopwatch sw,
        CancellationToken ct)
    {
        if (!projectId.HasValue)
            return BuildNeedProjectResponse(intent, conf, sw);

        await _permissions.EnsureProjectRoleAsync(userId, projectId.Value, ProjectRole.Viewer, requireWrite: false, ct);

        var pending = await _db.Tasks.AsNoTracking()
            .Where(t => t.ProjectId == projectId.Value && t.Status == WorkTaskStatus.InReview)
            .OrderBy(t => t.SubmittedForReviewAt ?? t.UpdatedAt)
            .Select(t => new
            {
                t.Id,
                t.TaskCode,
                t.Title,
                AssigneeName = t.Assignee != null ? t.Assignee.FullName : "Chưa gán",
                t.SubmittedForReviewAt,
                t.ReopenCount
            })
            .Take(8)
            .ToListAsync(ct);

        var reply = pending.Count == 0
            ? "Hiện không có công việc nào đang nằm ở cột Chờ PM duyệt (In Review)."
            : $"Hiện có {pending.Count} công việc đang chờ Project Manager kiểm duyệt để chuyển sang Done (BR-04). Bấm trực tiếp từng thẻ bên dưới để xem minh chứng và duyệt:";

        var cards = pending.Take(5).Select(t => new AssistantCardDto(
            $"{t.TaskCode} · {t.Title}",
            $"Người làm: {t.AssigneeName}" + (t.ReopenCount > 0 ? $" · Đã sửa lại {t.ReopenCount}x" : ""),
            "Chờ duyệt",
            "warning",
            "open-task",
            new Dictionary<string, string> { ["taskId"] = t.Id.ToString() }
        )).ToList();

        var actions = new List<AssistantActionDto>
        {
            new("Mở Bảng công việc", "navigate", new Dictionary<string, string> { ["view"] = "board" })
        };

        return BuildResponse(reply, intent, conf, sw, cards, actions, [
            "Công việc nào đang có nguy cơ trễ hạn cao nhất?",
            "Tóm tắt tiến độ dự án hiện tại"
        ]);
    }

    private async Task<AssistantChatResponseDto> HandleProjectOverviewAsync(
        Guid userId,
        Guid? projectId,
        string intent,
        float conf,
        Stopwatch sw,
        CancellationToken ct)
    {
        if (!projectId.HasValue)
            return BuildNeedProjectResponse(intent, conf, sw);

        var ov = await _reportService.GetProjectOverviewAsync(userId, projectId.Value, ct);
        var pct = ov.TotalTasks > 0 ? Math.Round(ov.DoneTasks * 100m / ov.TotalTasks, 1) : 0m;
        var openCount = ov.TotalTasks - ov.DoneTasks;

        var reply = $"Tiến độ dự án đạt {pct}% ({ov.DoneTasks}/{ov.TotalTasks} việc hoàn tất). Còn {openCount} việc đang mở, {ov.InReviewTasks} việc chờ PM duyệt, {ov.OverdueTasks} việc quá hạn. Tỷ lệ từ chối duyệt hiện tại là {ov.RejectionRatePercent}% ({ov.RejectedReviews}/{ov.TotalReviews} lượt).";

        var cards = new List<AssistantCardDto>
        {
            new("Tỷ lệ hoàn tất", $"{ov.DoneTasks} hoàn tất / {ov.TotalTasks} tổng công việc", $"{pct}%", pct >= 70 ? "success" : "info"),
            new("Tồn đọng & Quá hạn", $"{openCount} đang mở · {ov.InReviewTasks} chờ duyệt", $"{ov.OverdueTasks} quá hạn", ov.OverdueTasks > 0 ? "danger" : "success"),
            new("Giờ ước lượng / Thực tế", $"Đã ghi nhận {ov.TotalLoggedHours}g so với {ov.TotalEstimateHours}g ước lượng", $"Từ chối {ov.RejectionRatePercent}%", ov.RejectionRatePercent > 25 ? "warning" : "info")
        };

        var actions = new List<AssistantActionDto>
        {
            new("Mở trang Báo cáo chi tiết", "navigate", new Dictionary<string, string> { ["view"] = "reports" }),
            new("Mở Bảng công việc", "navigate", new Dictionary<string, string> { ["view"] = "board" })
        };

        return BuildResponse(reply, intent, conf, sw, cards, actions, [
            "Công việc nào đang có nguy cơ trễ hạn cao nhất?",
            "Phân bổ công việc theo thành viên thế nào?"
        ]);
    }

    private async Task<AssistantChatResponseDto> HandleTeamWorkloadAsync(
        Guid userId,
        Guid? projectId,
        string intent,
        float conf,
        Stopwatch sw,
        CancellationToken ct)
    {
        if (!projectId.HasValue)
            return BuildNeedProjectResponse(intent, conf, sw);

        var wl = await _reportService.GetWorkloadAsync(userId, projectId.Value, ct);
        var ordered = wl.Members
            .Select(m => new { Member = m, OpenTasks = Math.Max(0, m.AssignedTasks - m.DoneTasks) })
            .OrderByDescending(x => x.OpenTasks)
            .ThenByDescending(x => x.Member.OverdueTasks)
            .ToList();

        var topLoaded = ordered.FirstOrDefault();
        var reply = topLoaded is null
            ? "Dự án hiện chưa có thành viên nào."
            : $"Dự án có {wl.Members.Count} thành viên và {wl.UnassignedTasks} công việc chưa phân công. Người đang gánh nhiều việc mở nhất là {topLoaded.Member.User.FullName} ({topLoaded.OpenTasks} việc mở, {topLoaded.Member.OverdueTasks} quá hạn).";

        var cards = ordered.Take(5).Select(x => new AssistantCardDto(
            x.Member.User.FullName,
            $"Đang mở: {x.OpenTasks} · Chờ duyệt: {x.Member.InReviewTasks} · Hoàn tất: {x.Member.DoneTasks} · Quá hạn: {x.Member.OverdueTasks}",
            x.OpenTasks >= 5 || x.Member.OverdueTasks > 0 ? "Tải cao" : (x.OpenTasks <= 1 ? "Rảnh" : "Ổn định"),
            x.OpenTasks >= 5 || x.Member.OverdueTasks > 0 ? "danger" : (x.OpenTasks <= 1 ? "success" : "info")
        )).ToList();

        var actions = new List<AssistantActionDto>
        {
            new("Xem Báo cáo nhân sự", "navigate", new Dictionary<string, string> { ["view"] = "reports" })
        };

        return BuildResponse(reply, intent, conf, sw, cards, actions, [
            "Ai phù hợp nhất để làm API thanh toán PostgreSQL?",
            "Công việc nào đang có nguy cơ trễ hạn cao nhất?"
        ]);
    }

    private async Task<AssistantChatResponseDto> HandleRecommendAssigneeAsync(
        Guid userId,
        Guid? projectId,
        string rawMessage,
        string intent,
        float conf,
        Stopwatch sw,
        CancellationToken ct)
    {
        if (!projectId.HasValue)
            return BuildNeedProjectResponse(intent, conf, sw);

        var cleanTaskDesc = ExtractCleanTaskPhrase(rawMessage);
        if (cleanTaskDesc.Length < 3) cleanTaskDesc = rawMessage;

        var rec = await _mlService.RecommendAssigneesAsync(
            userId, projectId.Value,
            new AssigneeRecommendationRequest(cleanTaskDesc, null, null, null, null, null, 3),
            ct);

        var sug = await _mlService.SuggestTaskAttributesAsync(
            userId, projectId.Value,
            new TaskSuggestionRequest(cleanTaskDesc, null, 0),
            ct);

        if (rec.Candidates.Count == 0)
        {
            return BuildResponse(
                "Dự án hiện chưa có thành viên hợp lệ (PM/TeamMember) để đề xuất phân công.",
                intent, conf, sw, [], [], ["Tóm tắt tiến độ dự án hiện tại"]);
        }

        var best = rec.Candidates[0];
        var reply = $"Dựa trên phân tích TF-IDF kỹ năng, tỷ lệ đúng hạn dự kiến và tải WIP hiện tại cho \"{cleanTaskDesc}\", ứng viên tối ưu nhất là {best.FullName} ({best.MatchScore}% phù hợp · đang mở {best.ActiveTaskCount} việc).";

        var cards = rec.Candidates.Select(c => new AssistantCardDto(
            c.FullName + (string.IsNullOrWhiteSpace(c.JobTitle) ? "" : $" ({c.JobTitle})"),
            $"Kỹ năng: {c.SkillSimilarityScore}% · Đúng hạn: {c.PredictedOnTimeRate}% · WIP: {c.ActiveTaskCount} việc · {c.MatchReasons.FirstOrDefault() ?? ""}",
            $"{c.MatchScore}% phù hợp",
            c.MatchScore >= 70m ? "success" : "info",
            "create-task",
            new Dictionary<string, string>
            {
                ["title"] = CapitalizeFirst(cleanTaskDesc),
                ["taskType"] = sug.SuggestedTaskType.ToString(),
                ["priority"] = sug.SuggestedPriority.ToString(),
                ["estimateHours"] = sug.PredictedEstimateHours.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["storyPoints"] = sug.SuggestedStoryPoints.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["assigneeId"] = c.UserId.ToString()
            }
        )).ToList();

        var actions = new List<AssistantActionDto>
        {
            new($"Tạo việc & giao cho {best.FullName}", "create-task", new Dictionary<string, string>
            {
                ["title"] = CapitalizeFirst(cleanTaskDesc),
                ["taskType"] = sug.SuggestedTaskType.ToString(),
                ["priority"] = sug.SuggestedPriority.ToString(),
                ["estimateHours"] = sug.PredictedEstimateHours.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["storyPoints"] = sug.SuggestedStoryPoints.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["assigneeId"] = best.UserId.ToString()
            })
        };

        return BuildResponse(reply, intent, conf, sw, cards, actions, [
            "Ai đang bị quá tải công việc?",
            "Công việc nào đang có nguy cơ trễ hạn cao nhất?"
        ]);
    }

    private async Task<AssistantChatResponseDto> HandleEstimateAndClassifyAsync(
        Guid userId,
        Guid? projectId,
        string rawMessage,
        string intent,
        float conf,
        Stopwatch sw,
        CancellationToken ct)
    {
        if (!projectId.HasValue)
            return BuildNeedProjectResponse(intent, conf, sw);

        var cleanTitle = ExtractCleanTaskPhrase(rawMessage);
        if (cleanTitle.Length < 3) cleanTitle = rawMessage;

        var sug = await _mlService.SuggestTaskAttributesAsync(
            userId, projectId.Value,
            new TaskSuggestionRequest(cleanTitle, null, 0),
            ct);

        var rec = await _mlService.RecommendAssigneesAsync(
            userId, projectId.Value,
            new AssigneeRecommendationRequest(cleanTitle, null, sug.SuggestedTaskType, sug.SuggestedPriority, sug.PredictedEstimateHours, null, 1),
            ct);
        var topAssignee = rec.Candidates.FirstOrDefault();

        var reply = $"Kết quả phân tích ML.NET cho \"{cleanTitle}\": Loại {sug.SuggestedTaskType} ({sug.TaskTypeConfidence}%), Mức ưu tiên {FormatPriorityVi(sug.SuggestedPriority)} ({sug.PriorityConfidence}%), Thời gian ước lượng khoảng {sug.PredictedEstimateHours} giờ (khoảng {sug.EstimateRangeMinHours}–{sug.EstimateRangeMaxHours}g · ~{sug.SuggestedStoryPoints} Story Points)."
            + (topAssignee is not null ? $" Gợi ý phụ trách: {topAssignee.FullName} ({topAssignee.MatchScore}% phù hợp)." : "");

        var payload = new Dictionary<string, string>
        {
            ["title"] = CapitalizeFirst(cleanTitle),
            ["taskType"] = sug.SuggestedTaskType.ToString(),
            ["priority"] = sug.SuggestedPriority.ToString(),
            ["estimateHours"] = sug.PredictedEstimateHours.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["storyPoints"] = sug.SuggestedStoryPoints.ToString(System.Globalization.CultureInfo.InvariantCulture)
        };
        if (topAssignee is not null) payload["assigneeId"] = topAssignee.UserId.ToString();

        var cards = new List<AssistantCardDto>
        {
            new($"Phân loại: {sug.SuggestedTaskType} · Ưu tiên: {FormatPriorityVi(sug.SuggestedPriority)}",
                $"Độ tin cậy loại: {sug.TaskTypeConfidence}% · Độ tin cậy ưu tiên: {sug.PriorityConfidence}%",
                $"{sug.PredictedEstimateHours} giờ",
                sug.SuggestedPriority >= TaskPriority.High ? "danger" : "info")
        };

        var actions = new List<AssistantActionDto>
        {
            new("Mở form Tạo việc đã điền sẵn", "create-task", payload)
        };

        return BuildResponse(reply, intent, conf, sw, cards, actions, [
            $"Ai phù hợp nhất để làm {cleanTitle}?",
            "Công việc nào đang có nguy cơ trễ hạn cao nhất?"
        ]);
    }

    private async Task<AssistantChatResponseDto> HandleTaskLookupAsync(
        Guid userId,
        Guid? workspaceId,
        Guid? projectId,
        string? taskCode,
        string intent,
        float conf,
        Stopwatch sw,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(taskCode))
        {
            return BuildResponse(
                "Hãy nhập kèm mã công việc cụ thể (ví dụ: \"Kiểm tra chi tiết TKGD-2\") để tôi tra cứu trạng thái và điểm rủi ro ML cho bạn nhé.",
                intent, conf, sw, [], [],
                ["Hôm nay tôi còn mấy việc chưa xong?", "Công việc nào đang có nguy cơ trễ hạn cao nhất?"]);
        }

        var query = _db.Tasks.AsNoTracking()
            .Where(t => EF.Functions.ILike(t.TaskCode, taskCode) && !t.Project.IsDeleted && !t.Project.Workspace.IsDeleted);

        if (projectId.HasValue) query = query.Where(t => t.ProjectId == projectId.Value);
        else if (workspaceId.HasValue) query = query.Where(t => t.Project.WorkspaceId == workspaceId.Value);

        var task = await query
            .Select(t => new
            {
                t.Id,
                t.ProjectId,
                ProjectName = t.Project.Name,
                t.TaskCode,
                t.Title,
                t.Status,
                t.Priority,
                t.DueDate,
                AssigneeName = t.Assignee != null ? t.Assignee.FullName : "Chưa gán",
                t.ReopenCount
            })
            .FirstOrDefaultAsync(ct);

        if (task is null)
        {
            return BuildResponse(
                $"Không tìm thấy công việc có mã {taskCode} trong dự án / không gian làm việc hiện tại.",
                intent, conf, sw, [], [],
                ["Hôm nay tôi còn mấy việc chưa xong?", "Tóm tắt tiến độ dự án hiện tại"]);
        }

        await _permissions.EnsureProjectRoleAsync(userId, task.ProjectId, ProjectRole.Viewer, requireWrite: false, ct);

        TaskRiskPredictionDto? risk = null;
        if (task.Status != WorkTaskStatus.Done && task.Status != WorkTaskStatus.Cancelled)
        {
            risk = await _mlService.GetTaskRiskAsync(userId, task.Id, ct);
        }

        var dueStr = task.DueDate.HasValue ? task.DueDate.Value.ToString("dd/MM/yyyy") : "Chưa đặt";
        var riskSuffix = risk is not null
            ? $" Dự báo ML: nguy cơ trễ {Math.Round(risk.DelayProbability * 100m)}% ({risk.DelayRiskLevel}), nguy cơ bị từ chối {Math.Round(risk.RejectionProbability * 100m)}%."
            : " Công việc đã kết thúc.";

        var reply = $"{task.TaskCode} — {task.Title} ({task.ProjectName}): Trạng thái {FormatStatusVi(task.Status)}, Phụ trách: {task.AssigneeName}, Hạn chót: {dueStr}.{riskSuffix}";

        var cards = new List<AssistantCardDto>
        {
            new($"{task.TaskCode} · {task.Title}",
                risk?.TopReasons.FirstOrDefault()?.Label ?? $"Phụ trách: {task.AssigneeName} · Hạn: {dueStr}",
                risk is not null ? $"Trễ {Math.Round(risk.DelayProbability * 100m)}%" : FormatStatusVi(task.Status),
                risk is null ? "success" : (risk.DelayRiskLevel == "High" ? "danger" : (risk.DelayRiskLevel == "Medium" ? "warning" : "success")),
                "open-task",
                new Dictionary<string, string> { ["taskId"] = task.Id.ToString() })
        };

        var actions = new List<AssistantActionDto>
        {
            new($"Mở chi tiết {task.TaskCode}", "open-task", new Dictionary<string, string> { ["taskId"] = task.Id.ToString() })
        };

        return BuildResponse(reply, intent, conf, sw, cards, actions, [
            "Công việc nào đang có nguy cơ trễ hạn cao nhất?",
            "Có công việc nào đang chờ PM duyệt không?"
        ]);
    }

    // ==================== System Admin Intent Handlers ====================

    private async Task<AssistantChatResponseDto> HandleAdminSummaryAsync(
        Guid adminId,
        string intent,
        float conf,
        Stopwatch sw,
        CancellationToken ct)
    {
        var dash = await _adminService.GetDashboardAsync(adminId, ct);
        var mlStatus = _registry.GetSystemStatus();
        var readyCount = mlStatus.Models.Count(m => m.IsReady);

        var reply = $"Toàn hệ thống Aligno hiện có {dash.TotalUsers} tài khoản ({dash.ActiveUsers} Active, {dash.SuspendedUsers} bị khóa, {dash.TotalSystemAdmins} Admin), {dash.TotalWorkspaces} Workspaces, {dash.TotalProjects} Dự án và {dash.TotalTasks} công việc. Hệ thống ML.NET có {readyCount}/{mlStatus.Models.Count} mô hình sẵn sàng (chế độ {mlStatus.CurrentDataMode}).";

        var cards = new List<AssistantCardDto>
        {
            new("Tài khoản & Bảo mật", $"{dash.ActiveUsers} Active · {dash.SuspendedUsers} bị khóa · +{dash.NewUsersLast7Days} mới (7 ngày)", $"{dash.TotalUsers} Users", dash.SuspendedUsers > 0 ? "warning" : "success", "admin-tab", new Dictionary<string, string> { ["tab"] = "users" }),
            new("Workspaces & Dự án", $"{dash.TotalWorkspaces} Teams ({dash.DeletedWorkspaces} xóa mềm) · {dash.TotalProjects} Dự án ({dash.ArchivedProjects} Archived)", $"{dash.TotalTasks} Tasks", "info", "admin-tab", new Dictionary<string, string> { ["tab"] = "projects" }),
            new("Hệ thống 6 mô hình ML.NET", $"Chế độ: {mlStatus.CurrentDataMode} · Task thật: {mlStatus.TotalRealCompletedTasks}", $"{readyCount}/{mlStatus.Models.Count} Sẵn sàng", readyCount == mlStatus.Models.Count ? "success" : "warning", "admin-tab", new Dictionary<string, string> { ["tab"] = "ml" })
        };

        var actions = new List<AssistantActionDto>
        {
            new("Mở Quản trị Mô hình ML", "admin-tab", new Dictionary<string, string> { ["tab"] = "ml" }),
            new("Mở Quản lý Tài khoản", "admin-tab", new Dictionary<string, string> { ["tab"] = "users" })
        };

        return BuildResponse(reply, intent, conf, sw, cards, actions, [
            "Ước lượng task: Khẩn cấp sửa lỗi bảo mật JWT production",
            "Bạn hỗ trợ những chức năng nào?"
        ]);
    }

    private async Task<AssistantChatResponseDto> HandleAdminPlaygroundEstimateAsync(
        Guid adminId,
        string rawMessage,
        string intent,
        float conf,
        Stopwatch sw,
        CancellationToken ct)
    {
        var cleanTitle = ExtractCleanTaskPhrase(rawMessage);
        if (cleanTitle.Length < 3) cleanTitle = rawMessage;

        var sug = await _mlService.RunAdminPlaygroundAsync(adminId, new TaskSuggestionRequest(cleanTitle, null, 0), ct);

        var reply = $"[ML Playground Admin] Phân tích \"{cleanTitle}\": Loại {sug.SuggestedTaskType} ({sug.TaskTypeConfidence}%), Mức ưu tiên {FormatPriorityVi(sug.SuggestedPriority)} ({sug.PriorityConfidence}%), Ước lượng {sug.PredictedEstimateHours} giờ (khoảng {sug.EstimateRangeMinHours}–{sug.EstimateRangeMaxHours}g · ~{sug.SuggestedStoryPoints} pts).";

        var cards = new List<AssistantCardDto>
        {
            new($"{sug.SuggestedTaskType} · {FormatPriorityVi(sug.SuggestedPriority)}",
                $"Độ tin cậy: Loại {sug.TaskTypeConfidence}% · Ưu tiên {sug.PriorityConfidence}% · {sug.DataMode}",
                $"{sug.PredictedEstimateHours} giờ",
                "info")
        };

        var actions = new List<AssistantActionDto>
        {
            new("Mở tab Mô hình ML", "admin-tab", new Dictionary<string, string> { ["tab"] = "ml" })
        };

        return BuildResponse(reply, intent, conf, sw, cards, actions, [
            "Thống kê toàn hệ thống & trạng thái 6 mô hình ML?"
        ]);
    }

    // ==================== Fallback, Help & Helpers ====================

    private AssistantChatResponseDto BuildHelpResponse(bool isSysAdmin, string intent, float conf, Stopwatch sw)
    {
        if (isSysAdmin)
        {
            return BuildResponse(
                "Tôi là Trợ lý Quản trị AI nội bộ (ML.NET) dành riêng cho System Admin. Tôi có thể tóm tắt thống kê toàn nền tảng, báo cáo độ chính xác 6 mô hình ML.NET và kiểm thử nhanh suy luận phân loại công việc.",
                intent, conf, sw, [],
                [new("Mở tab Mô hình ML", "admin-tab", new Dictionary<string, string> { ["tab"] = "ml" })],
                [
                    "Thống kê toàn hệ thống & trạng thái 6 mô hình ML?",
                    "Ước lượng task: Khẩn cấp sửa lỗi bảo mật JWT production"
                ]);
        }

        return BuildResponse(
            "Tôi là Trợ lý Dự án Aligno chạy 100% bằng 6 mô hình ML.NET nội bộ (không cần API ngoài, 100% số liệu thật). Bạn có thể hỏi tôi về: rủi ro trễ hạn/bị từ chối, gợi ý người phụ trách, ước lượng giờ & phân loại task, việc cá nhân, hàng chờ PM duyệt, tải thành viên hoặc tra cứu theo mã công việc (VD: TKGD-2).",
            intent, conf, sw, [], [],
            [
                "Công việc nào đang có nguy cơ trễ hạn cao nhất?",
                "Hôm nay tôi còn mấy việc chưa xong?",
                "Ước lượng task: Khẩn cấp sửa lỗi crash 500 đăng nhập"
            ]);
    }

    private AssistantChatResponseDto BuildOutOfScopeResponse(bool isSysAdmin, string intent, float conf, Stopwatch sw)
    {
        var prompts = isSysAdmin
            ? new List<string>
            {
                "Thống kê toàn hệ thống & trạng thái 6 mô hình ML?",
                "Ước lượng task: Khẩn cấp sửa lỗi bảo mật JWT production"
            }
            : new List<string>
            {
                "Công việc nào đang có nguy cơ trễ hạn cao nhất?",
                "Có công việc nào đang chờ PM duyệt không?",
                "Hôm nay tôi còn mấy việc chưa xong?",
                "Ước lượng task: Xây dựng tính năng báo cáo xuất Excel"
            };

        return BuildResponse(
            "Câu hỏi này hiện nằm ngoài phạm vi nghiệp vụ Aligno hoặc độ tin cậy phân loại chưa đủ cao (nguyên tắc 0% bịa số liệu). Bạn thử chọn nhanh một câu hỏi gợi ý bên dưới nhé:",
            intent, conf, sw, [], [], prompts);
    }

    private AssistantChatResponseDto BuildAdminForbiddenResponse(float conf, Stopwatch sw) =>
        BuildResponse(
            "Thống kê toàn hệ thống và thông số MLOps cấp nền tảng chỉ dành cho tài khoản Quản trị viên Hệ thống (System Admin). Tôi vẫn sẵn sàng hỗ trợ mọi số liệu trong dự án của bạn!",
            "AdminSystemSummary", conf, sw, [], [],
            [
                "Tóm tắt tiến độ dự án hiện tại",
                "Công việc nào đang có nguy cơ trễ hạn cao nhất?"
            ]);

    private AssistantChatResponseDto BuildNeedProjectResponse(string intent, float conf, Stopwatch sw) =>
        BuildResponse(
            "Bạn chưa chọn dự án nào. Hãy tạo hoặc chọn một dự án ở thanh bên trái để tôi phân tích dữ liệu dự án giúp bạn nhé.",
            intent, conf, sw, [], [],
            ["Hôm nay tôi còn mấy việc chưa xong?", "Bạn hỗ trợ những chức năng nào?"]);

    private AssistantChatResponseDto BuildResponse(
        string reply,
        string intent,
        float confidence,
        Stopwatch sw,
        List<AssistantCardDto> cards,
        List<AssistantActionDto> actions,
        List<string> followUps)
    {
        sw.Stop();
        return new AssistantChatResponseDto(
            reply,
            intent,
            Math.Round((decimal)Math.Clamp(confidence, 0f, 1f) * 100m, 1),
            _registry.CurrentVersion,
            sw.ElapsedMilliseconds,
            cards,
            actions,
            followUps);
    }

    private static string ExtractCleanTaskPhrase(string message)
    {
        var text = message.Trim();
        // If user wrote "Ước lượng task: <content>" take the part after ':'
        var colonIdx = text.IndexOf(':');
        if (colonIdx >= 0 && colonIdx < text.Length - 3)
        {
            text = text[(colonIdx + 1)..].Trim();
        }
        else
        {
            // Strip common conversational prefixes & suffixes
            text = ConversationalPrefixRegex().Replace(text, "").Trim();
            text = ConversationalSuffixRegex().Replace(text, "").Trim();
        }

        text = text.Trim('"', '\'', '?', '.', '!', ' ');
        return text.Length > 200 ? text[..200].Trim() : text;
    }

    private static string CapitalizeFirst(string s) =>
        string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s[1..];

    private static string FormatStatusVi(WorkTaskStatus s) => s switch
    {
        WorkTaskStatus.Backlog => "Tồn đọng",
        WorkTaskStatus.ToDo => "Cần làm",
        WorkTaskStatus.InProgress => "Đang thực hiện",
        WorkTaskStatus.Blocked => "Bị chặn",
        WorkTaskStatus.InReview => "Chờ PM duyệt",
        WorkTaskStatus.Done => "Hoàn tất",
        WorkTaskStatus.Cancelled => "Đã hủy",
        _ => s.ToString()
    };

    private static string FormatPriorityVi(TaskPriority p) => p switch
    {
        TaskPriority.Low => "Thấp",
        TaskPriority.Medium => "Trung bình",
        TaskPriority.High => "Cao",
        TaskPriority.Urgent => "Khẩn cấp",
        _ => p.ToString()
    };

    [GeneratedRegex(@"\b([A-Za-z]{2,10}-\d{1,6})\b", RegexOptions.Compiled)]
    private static partial Regex TaskCodeRegex();

    [GeneratedRegex(@"^(?:hãy\s+|nhờ\s+ml\s+|nhờ\s+|giúp\s+tôi\s+|cho\s+tôi\s+hỏi\s+)?(?:ước\s+lượng|ước\s+tính|phân\s+loại|dự\s+đoán|đánh\s+giá|gợi\s+ý|đề\s+xuất|tư\s+vấn|chọn|ai\s+phù\s+hợp\s+nhất\s+(?:để\s+làm|cho)|nên\s+giao|giao|estimate|classify|recommend\s+(?:best\s+)?assignee\s+for|who\s+should\s+i\s+assign)\s+(?:giúp\s+tôi\s+|người\s+phụ\s+trách\s+|thành\s+viên\s+|giờ\s+làm\s+|độ\s+ưu\s+tiên\s+|loại\s+|cho\s+|việc\s+|công\s+việc\s+|task\s+)*", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex ConversationalPrefixRegex();

    [GeneratedRegex(@"\s*(?:cho\s+ai(?:\s+hợp\s+nhất|\s+phù\s+hợp|\s+là\s+hợp\s+lý\s+nhất)?|mất\s+(?:khoảng\s+)?(?:mấy|bao\s+nhiêu)\s+(?:giờ|tiếng)|mất\s+bao\s+lâu|nên\s+để\s+ưu\s+tiên\s+nào|thuộc\s+loại\s+gì)\s*\??$", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex ConversationalSuffixRegex();
}
