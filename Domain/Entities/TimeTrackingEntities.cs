using Aligno.Domain.Enums;

namespace Aligno.Domain.Entities;

public class ActiveTimer
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid TaskId { get; set; }
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public int AccumulatedSeconds { get; set; }
    public bool IsPaused { get; set; }
    public DateTime? PausedAt { get; set; }
    public string? Note { get; set; }
    public bool AutoPausedBySystem { get; set; }

    public User User { get; set; } = null!;
    public WorkTask Task { get; set; } = null!;
}

public class TimeLog
{
    public Guid Id { get; set; }
    public Guid TaskId { get; set; }
    public Guid? SprintId { get; set; }
    public Guid UserId { get; set; }
    public DateOnly WorkDate { get; set; }
    public int DurationMinutes { get; set; }
    public string? Description { get; set; }
    public TimeLogSource Source { get; set; } = TimeLogSource.Manual;
    public bool IsLocked { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public WorkTask Task { get; set; } = null!;
    public Sprint? Sprint { get; set; }
    public User User { get; set; } = null!;
}
