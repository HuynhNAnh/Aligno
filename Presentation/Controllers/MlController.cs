using Aligno.Application.Common;
using Aligno.Application.DTOs.Ml;
using Aligno.Application.Interfaces;
using Aligno.Infrastructure.Ml;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aligno.Presentation.Controllers;

/// <summary>Nhóm 11: Machine Learning, Phân tích Dự báo &amp; Trợ lý AI Nội bộ (UC-48..UC-50, UC-52)</summary>
[ApiController]
[Authorize]
[Route("api/v1")]
public class MlController : ControllerBase
{
    private readonly MlPredictionService _mlService;
    private readonly MlAssistantService _assistantService;
    private readonly ICurrentUserService _currentUser;

    public MlController(
        MlPredictionService mlService,
        MlAssistantService assistantService,
        ICurrentUserService currentUser)
    {
        _mlService = mlService;
        _assistantService = assistantService;
        _currentUser = currentUser;
    }

    /// <summary>[UC-48] Dự báo rủi ro trễ hạn &amp; khả năng bị PM từ chối cho toàn bộ công việc đang mở của dự án</summary>
    [HttpGet("projects/{projectId:guid}/ml/risks")]
    public async Task<ActionResult<ApiResponse<ProjectRiskSummaryDto>>> GetProjectRisks(
        Guid projectId,
        CancellationToken ct = default)
    {
        var result = await _mlService.GetProjectRiskAnalysisAsync(_currentUser.RequiredUserId, projectId, ct);
        return Ok(ApiResponse<ProjectRiskSummaryDto>.Ok(result));
    }

    /// <summary>[UC-48] Dự báo rủi ro trễ hạn, khả năng bị PM từ chối và giải thích nguyên nhân cho 1 công việc</summary>
    [HttpGet("tasks/{taskId:guid}/ml/risk")]
    public async Task<ActionResult<ApiResponse<TaskRiskPredictionDto>>> GetTaskRisk(
        Guid taskId,
        CancellationToken ct = default)
    {
        var result = await _mlService.GetTaskRiskAsync(_currentUser.RequiredUserId, taskId, ct);
        return Ok(ApiResponse<TaskRiskPredictionDto>.Ok(result));
    }

    /// <summary>[UC-49] Gợi ý Loại công việc, Độ ưu tiên, Giờ ước lượng &amp; Story Points từ tiêu đề/mô tả bằng ML.NET</summary>
    [HttpPost("projects/{projectId:guid}/ml/suggest-task")]
    public async Task<ActionResult<ApiResponse<TaskSuggestionDto>>> SuggestTask(
        Guid projectId,
        [FromBody] TaskSuggestionRequest req,
        CancellationToken ct = default)
    {
        var result = await _mlService.SuggestTaskAttributesAsync(_currentUser.RequiredUserId, projectId, req, ct);
        return Ok(ApiResponse<TaskSuggestionDto>.Ok(result));
    }

    /// <summary>[UC-50] Gợi ý danh sách Người phụ trách tối ưu theo kỹ năng TF-IDF, dự báo đúng hạn &amp; tải hiện tại</summary>
    [HttpPost("projects/{projectId:guid}/ml/recommend-assignees")]
    public async Task<ActionResult<ApiResponse<AssigneeRecommendationResponseDto>>> RecommendAssignees(
        Guid projectId,
        [FromBody] AssigneeRecommendationRequest req,
        CancellationToken ct = default)
    {
        var result = await _mlService.RecommendAssigneesAsync(_currentUser.RequiredUserId, projectId, req, ct);
        return Ok(ApiResponse<AssigneeRecommendationResponseDto>.Ok(result));
    }

    /// <summary>[UC-52] Lấy lời chào và danh sách câu hỏi gợi ý nhanh cho Chatbox Trợ lý AI nội bộ (theo vai trò User / Admin)</summary>
    [HttpGet("ml/assistant/suggestions")]
    public async Task<ActionResult<ApiResponse<AssistantSuggestionsDto>>> GetAssistantSuggestions(
        [FromQuery] Guid? projectId = null,
        CancellationToken ct = default)
    {
        var result = await _assistantService.GetSuggestionsAsync(_currentUser.RequiredUserId, projectId, ct);
        return Ok(ApiResponse<AssistantSuggestionsDto>.Ok(result));
    }

    /// <summary>[UC-52] Trò chuyện với Trợ lý AI nội bộ ML.NET (phân loại ý định, truy vấn dữ liệu thật &amp; trả kèm nút hành động 1 chạm)</summary>
    [HttpPost("ml/assistant/chat")]
    public async Task<ActionResult<ApiResponse<AssistantChatResponseDto>>> ChatWithAssistant(
        [FromBody] AssistantChatRequest req,
        CancellationToken ct = default)
    {
        var result = await _assistantService.ChatAsync(_currentUser.RequiredUserId, req, ct);
        return Ok(ApiResponse<AssistantChatResponseDto>.Ok(result));
    }
}
