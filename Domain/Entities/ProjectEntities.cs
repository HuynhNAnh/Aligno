using Aligno.Domain.Enums;

namespace Aligno.Domain.Entities;

public class Project
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string ProjectKey { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? BoardBackgroundImageUrl { get; set; }
    public ProjectVisibility Visibility { get; set; } = ProjectVisibility.Private;
    public ProjectStatus Status { get; set; } = ProjectStatus.Active;
    public int DefaultSprintDays { get; set; } = 14;
    public int TaskSequence { get; set; }
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public Guid CreatedById { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public Workspace Workspace { get; set; } = null!;
    public User CreatedBy { get; set; } = null!;
    public ICollection<ProjectMember> Members { get; set; } = [];
    public ICollection<BoardColumn> Columns { get; set; } = [];
    public ICollection<Label> Labels { get; set; } = [];
    public ICollection<Sprint> Sprints { get; set; } = [];
    public ICollection<WorkTask> Tasks { get; set; } = [];
}

public class ProjectMember
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid UserId { get; set; }
    public ProjectRole Role { get; set; } = ProjectRole.TeamMember;
    public DateTime JoinedAt { get; set; } = DateTime.UtcNow;

    public Project Project { get; set; } = null!;
    public User User { get; set; } = null!;
}

public class BoardColumn
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public string Name { get; set; } = string.Empty;
    public ColumnCategory ColumnCategory { get; set; }
    public bool IsSystemColumn { get; set; }
    public int? WipLimit { get; set; }
    public string? ColorHex { get; set; }
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public Project Project { get; set; } = null!;
    public ICollection<WorkTask> Tasks { get; set; } = [];
}

public class Label
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string ColorHex { get; set; } = "#3B82F6";

    public Project Project { get; set; } = null!;
    public ICollection<TaskLabel> TaskLabels { get; set; } = [];
}
