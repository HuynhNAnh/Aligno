using Aligno.Domain.Enums;

namespace Aligno.Domain.Entities;

public class Sprint
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Goal { get; set; }
    public SprintStatus Status { get; set; } = SprintStatus.Planned;
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public decimal CommittedPoints { get; set; }
    public decimal CompletedPoints { get; set; }
    public Guid CreatedById { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public Project Project { get; set; } = null!;
    public User CreatedBy { get; set; } = null!;
    public ICollection<WorkTask> Tasks { get; set; } = [];
    public ICollection<SprintDailySnapshot> DailySnapshots { get; set; } = [];
}

public class SprintDailySnapshot
{
    public Guid Id { get; set; }
    public Guid SprintId { get; set; }
    public DateOnly SnapshotDate { get; set; }
    public decimal RemainingPoints { get; set; }
    public decimal CompletedPoints { get; set; }
    public int RemainingTasks { get; set; }
    public int CompletedTasks { get; set; }
    public decimal RemainingEstimateHours { get; set; }

    public Sprint Sprint { get; set; } = null!;
}

public class WorkTask
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid? SprintId { get; set; }
    public Guid? ColumnId { get; set; }
    public string TaskCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public TaskType TaskType { get; set; } = TaskType.Task;
    public TaskPriority Priority { get; set; } = TaskPriority.Medium;
    public WorkTaskStatus Status { get; set; } = WorkTaskStatus.Backlog;
    public decimal? StoryPoints { get; set; }
    public decimal? EstimateHours { get; set; }
    public int TotalLoggedMinutes { get; set; }
    public decimal BacklogRank { get; set; }
    public decimal BoardOrder { get; set; }
    public Guid? AssigneeId { get; set; }
    public Guid ReporterId { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? DueDate { get; set; }
    public DateTime? SubmittedForReviewAt { get; set; }
    public Guid? ReviewedById { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public int ReopenCount { get; set; }
    public bool IsLocked { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public Project Project { get; set; } = null!;
    public Sprint? Sprint { get; set; }
    public BoardColumn? Column { get; set; }
    public User? Assignee { get; set; }
    public User Reporter { get; set; } = null!;
    public User? ReviewedBy { get; set; }

    public ICollection<TaskReview> Reviews { get; set; } = [];
    public ICollection<Subtask> Subtasks { get; set; } = [];
    public ICollection<TaskLabel> TaskLabels { get; set; } = [];
    public ICollection<TaskDependency> Dependencies { get; set; } = [];
    public ICollection<TaskDependency> DependentOnThis { get; set; } = [];
    public ICollection<TimeLog> TimeLogs { get; set; } = [];
    public ICollection<ActiveTimer> ActiveTimers { get; set; } = [];
    public ICollection<TaskComment> Comments { get; set; } = [];
    public ICollection<TaskAttachment> Attachments { get; set; } = [];
}

public class TaskReview
{
    public Guid Id { get; set; }
    public Guid TaskId { get; set; }
    public Guid SubmittedById { get; set; }
    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
    public Guid? ReviewerId { get; set; }
    public ReviewDecision Decision { get; set; } = ReviewDecision.Pending;
    public string? ReviewNote { get; set; }
    public DateTime? ReviewedAt { get; set; }

    public WorkTask Task { get; set; } = null!;
    public User SubmittedBy { get; set; } = null!;
    public User? Reviewer { get; set; }
}

public class Subtask
{
    public Guid Id { get; set; }
    public Guid TaskId { get; set; }
    public string Title { get; set; } = string.Empty;
    public bool IsCompleted { get; set; }
    public Guid? AssigneeId { get; set; }
    public int SortOrder { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public WorkTask Task { get; set; } = null!;
    public User? Assignee { get; set; }
}

public class TaskLabel
{
    public Guid TaskId { get; set; }
    public Guid LabelId { get; set; }

    public WorkTask Task { get; set; } = null!;
    public Label Label { get; set; } = null!;
}

public class TaskDependency
{
    public Guid Id { get; set; }
    public Guid TaskId { get; set; }
    public Guid DependsOnTaskId { get; set; }
    public DependencyType DependencyType { get; set; } = DependencyType.BlockedBy;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public WorkTask Task { get; set; } = null!;
    public WorkTask DependsOnTask { get; set; } = null!;
}
