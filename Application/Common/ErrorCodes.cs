namespace Aligno.Application.Common;

public static class ErrorCodes
{
    // Standard 12 business rule error codes from spec
    public const string ValidationFailed = "ERR_VALIDATION_FAILED";
    public const string RejectReasonRequired = "ERR_REJECT_REASON_REQUIRED";
    public const string CarryOverTargetRequired = "ERR_CARRYOVER_TARGET_REQUIRED";
    public const string EmptySprint = "ERR_EMPTY_SPRINT";
    public const string SystemColumnProtected = "ERR_SYSTEM_COLUMN_PROTECTED";
    public const string ReviewRequired = "ERR_REVIEW_REQUIRED";
    public const string ProjectArchived = "ERR_PROJECT_ARCHIVED";
    public const string TaskLocked = "ERR_TASK_LOCKED";
    public const string ActiveSprintExists = "ERR_ACTIVE_SPRINT_EXISTS";
    public const string TimerAlreadyRunning = "ERR_TIMER_ALREADY_RUNNING";
    public const string ConcurrencyConflict = "ERR_CONCURRENCY_CONFLICT";
    public const string LastWorkspaceOwner = "ERR_LAST_WORKSPACE_OWNER";

    // Additional domain & auth error codes
    public const string Unauthorized = "ERR_UNAUTHORIZED";
    public const string Forbidden = "ERR_FORBIDDEN";
    public const string NotFound = "ERR_NOT_FOUND";
    public const string Conflict = "ERR_CONFLICT";
    public const string InvalidCredentials = "ERR_INVALID_CREDENTIALS";
    public const string EmailNotVerified = "ERR_EMAIL_NOT_VERIFIED";
    public const string AccountSuspended = "ERR_ACCOUNT_SUSPENDED";
    public const string TokenInvalid = "ERR_TOKEN_INVALID";
    public const string InvalidAssignee = "ERR_INVALID_ASSIGNEE";
    public const string FileTooLarge = "ERR_FILE_TOO_LARGE";
    public const string FileTypeNotAllowed = "ERR_FILE_TYPE_NOT_ALLOWED";
    public const string InvalidStatusTransition = "ERR_INVALID_STATUS_TRANSITION";
    public const string TargetColumnRequired = "ERR_TARGET_COLUMN_REQUIRED";
    public const string InternalError = "ERR_INTERNAL_ERROR";
}
