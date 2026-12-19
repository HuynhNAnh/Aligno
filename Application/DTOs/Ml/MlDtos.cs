using Aligno.Domain.Enums;

namespace Aligno.Application.DTOs.Ml;

// ==================== UC-48: Task Delay & PM Rejection Risk Prediction ====================

public record RiskFactorDto(
    string FactorKey,
    string Label,
    string ImpactDirection,
    float ContributionScore);

public record TaskRiskPredictionDto(
    Guid TaskId,
    string TaskCode,
    string Title,
    WorkTaskStatus Status,
    DateTime? DueDate,
    string? AssigneeName,
    decimal DelayProbability,
    string DelayRiskLevel,
    decimal RejectionProbability,
    string RejectionRiskLevel,
    List<RiskFactorDto> TopReasons,
    string DataMode);

public record ProjectRiskSummaryDto(
    Guid ProjectId,
    bool MlEnabled,
    bool ModelsReady,
    int TotalOpenTasks,
    int HighDelayRiskCount,
    int MediumDelayRiskCount,
    int HighRejectionRiskCount,
    decimal AverageDelayProbability,
    string ModelVersion,
    string DataMode,
    List<TaskRiskPredictionDto> Tasks);

// ==================== UC-49: Automated Task Effort, Type & Priority Suggestion ====================

public record TaskSuggestionRequest(
    string Title,
    string? Description = null,
    int SubtaskCount = 0);

public record TaskSuggestionDto(
    TaskType SuggestedTaskType,
    decimal TaskTypeConfidence,
    TaskPriority SuggestedPriority,
    decimal PriorityConfidence,
    decimal PredictedEstimateHours,
    decimal EstimateRangeMinHours,
    decimal EstimateRangeMaxHours,
    decimal SuggestedStoryPoints,
    string ModelVersion,
    string DataMode);

// ==================== UC-50: Hybrid Assignee Recommendation ====================

public record AssigneeRecommendationRequest(
    string Title,
    string? Description = null,
    TaskType? TaskType = null,
    TaskPriority? Priority = null,
    decimal? EstimateHours = null,
    DateTime? DueDate = null,
    int TopN = 5);

public record AssigneeCandidateDto(
    Guid UserId,
    string FullName,
    string Email,
    string? JobTitle,
    ProjectRole ProjectRole,
    decimal MatchScore,
    decimal SkillSimilarityScore,
    decimal PredictedOnTimeRate,
    decimal PredictedApprovalRate,
    int ActiveTaskCount,
    int CompletedTaskCount,
    List<string> MatchReasons);

public record AssigneeRecommendationResponseDto(
    Guid ProjectId,
    string ModelVersion,
    string DataMode,
    List<AssigneeCandidateDto> Candidates);

// ==================== UC-51: System Admin MLOps Lite ====================

public record MlModelMetricsDto(
    string ModelKey,
    string DisplayName,
    string Algorithm,
    string TaskKind,
    bool IsReady,
    string Version,
    string DataMode,
    int RealSampleCount,
    int SyntheticSampleCount,
    int TotalTrainRows,
    Dictionary<string, double> Metrics,
    DateTime? LastTrainedAtUtc,
    long TrainingDurationMs);

public record MlSystemStatusDto(
    bool Enabled,
    bool IsTrainingInProgress,
    int AutoRetrainIntervalHours,
    int MinRealSamplesForHybrid,
    int MinRealSamplesForPureReal,
    string CurrentDataMode,
    int TotalRealCompletedTasks,
    DateTime? LastFullTrainAtUtc,
    List<MlModelMetricsDto> Models);

public record MlConfigUpdateRequest(
    bool Enabled,
    int? AutoRetrainIntervalHours = null);

public record MlTrainingHistoryItemDto(
    long AuditId,
    string? ActorEmail,
    string Trigger,
    string DataMode,
    int RealSamples,
    long TotalDurationMs,
    double DelayAuc,
    double RejectionAuc,
    double EffortMae,
    double TaskTypeAcc,
    double PriorityAcc,
    DateTime TrainedAtUtc);

// ==================== UC-52: In-Process ML.NET AI Assistant Chatbox ====================

public record AssistantChatRequest(
    string Message,
    Guid? WorkspaceId = null,
    Guid? ProjectId = null);

public record AssistantCardDto(
    string Title,
    string Subtitle,
    string? BadgeText = null,
    string? BadgeTone = null,
    string? ActionType = null,
    Dictionary<string, string>? ActionPayload = null);

public record AssistantActionDto(
    string Label,
    string ActionType,
    Dictionary<string, string> Payload);

public record AssistantChatResponseDto(
    string Reply,
    string DetectedIntent,
    decimal Confidence,
    string ModelVersion,
    long LatencyMs,
    List<AssistantCardDto> Cards,
    List<AssistantActionDto> Actions,
    List<string> FollowUpSuggestions,
    bool RefreshData = false);

public record AssistantSuggestionsDto(
    bool MlEnabled,
    bool ModelsReady,
    string RoleMode,
    string WelcomeMessage,
    List<string> QuickPrompts);
