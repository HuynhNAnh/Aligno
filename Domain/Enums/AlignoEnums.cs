namespace Aligno.Domain.Enums;

public enum SystemRole : byte
{
    User = 0,
    SystemAdmin = 1
}

public enum UserStatus : byte
{
    PendingVerification = 0,
    Active = 1,
    Suspended = 2
}

public enum VerificationTokenType : byte
{
    EmailVerification = 1,
    PasswordReset = 2
}

public enum NotificationEventType : byte
{
    TaskAssigned = 1,
    SubmittedReview = 2,
    Approved = 3,
    Rejected = 4,
    Mentioned = 5,
    Deadline = 6,
    Sprint = 7,
    Invitation = 8,
    SystemAnnouncement = 9
}

public enum WorkspaceRole : byte
{
    Owner = 1,
    Admin = 2,
    Member = 3
}

public enum InvitationStatus : byte
{
    Pending = 0,
    Accepted = 1,
    Declined = 2,
    Revoked = 3,
    Expired = 4
}

public enum ProjectVisibility : byte
{
    Private = 0,
    Workspace = 1
}

public enum ProjectStatus : byte
{
    Active = 0,
    OnHold = 1,
    Archived = 2
}

public enum ProjectRole : byte
{
    ProjectManager = 1,
    TeamMember = 2,
    Viewer = 3
}

public enum ColumnCategory : byte
{
    ToDo = 1,
    InProgress = 2,
    Blocked = 3,
    InReview = 4,
    Done = 5,
    Cancelled = 6
}

public enum SprintStatus : byte
{
    Planned = 0,
    Active = 1,
    Completed = 2
}

public enum TaskType : byte
{
    Story = 1,
    Task = 2,
    Bug = 3
}

public enum TaskPriority : byte
{
    Low = 1,
    Medium = 2,
    High = 3,
    Urgent = 4
}

public enum WorkTaskStatus : byte
{
    Backlog = 0,
    ToDo = 1,
    InProgress = 2,
    Blocked = 3,
    InReview = 4,
    Done = 5,
    Cancelled = 6
}

public enum ReviewDecision : byte
{
    Pending = 0,
    Approved = 1,
    Rejected = 2
}

public enum DependencyType : byte
{
    BlockedBy = 1,
    RelatesTo = 2
}

public enum TimeLogSource : byte
{
    WorkTimer = 1,
    Manual = 2
}
