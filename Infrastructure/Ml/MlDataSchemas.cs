using Microsoft.ML.Data;

namespace Aligno.Infrastructure.Ml;

// ==================== Model 1A: Delay Risk (Binary Classification) ====================

public class DelayRiskInput
{
    public float TaskTypeCode { get; set; }
    public float PriorityLevel { get; set; }
    public float EstimateHours { get; set; }
    public float DaysUntilDue { get; set; }
    public float ProgressRatio { get; set; }
    public float LoggedToEstimateRatio { get; set; }
    public float ReopenCount { get; set; }
    public float OpenBlockerCount { get; set; }
    public float AssigneeActiveTaskCount { get; set; }
    public float AssigneeHistoricalOnTimeRate { get; set; }
    public float TaskAgeDays { get; set; }
    public float SampleWeight { get; set; } = 1f;

    [ColumnName("Label")]
    public bool IsDelayed { get; set; }
}

// ==================== Model 1B: PM Rejection Risk (Binary Classification) ====================

public class RejectionRiskInput
{
    public float TaskTypeCode { get; set; }
    public float PriorityLevel { get; set; }
    public float EstimateHours { get; set; }
    public float DescriptionLength { get; set; }
    public float SubtaskCount { get; set; }
    public float SubtaskCompletionRate { get; set; }
    public float HasAttachmentEvidence { get; set; }
    public float AssigneeHistoricalRejectionRate { get; set; }
    public float PriorReopenCount { get; set; }
    public float LoggedHours { get; set; }
    public float SampleWeight { get; set; } = 1f;

    [ColumnName("Label")]
    public bool WasRejected { get; set; }
}

public class BinaryRiskOutput
{
    [ColumnName("PredictedLabel")]
    public bool PredictedLabel { get; set; }

    public float Probability { get; set; }
    public float Score { get; set; }
    public float[]? FeatureContributions { get; set; }
}

// ==================== Models 2A / 2B / 2C: Text & Effort Models ====================

public class TaskTextInput
{
    public string CombinedText { get; set; } = string.Empty;
    public float TaskTypeCode { get; set; }
    public float PriorityLevel { get; set; }
    public float DescriptionWordCount { get; set; }
    public float SubtaskCount { get; set; }
    public float SampleWeight { get; set; } = 1f;

    public string TaskTypeLabel { get; set; } = "Task";
    public string PriorityLabel { get; set; } = "Medium";
    public float ActualHours { get; set; }
}

public class MulticlassPredictionOutput
{
    [ColumnName("PredictedLabel")]
    public string PredictedLabel { get; set; } = string.Empty;

    public float[] Score { get; set; } = [];
}

public class RegressionPredictionOutput
{
    [ColumnName("Score")]
    public float PredictedHours { get; set; }
}

// ==================== Helper for TF-IDF Skill Vectorization ====================

public class TextDocumentInput
{
    public string Text { get; set; } = string.Empty;
}

public class TextVectorOutput
{
    public float[] Features { get; set; } = [];
}

// ==================== Model #6: AI Assistant Intent Classifier ====================

public class AssistantIntentInput
{
    public string QueryText { get; set; } = string.Empty;
    public string IntentLabel { get; set; } = "HelpAndCapabilities";
}
