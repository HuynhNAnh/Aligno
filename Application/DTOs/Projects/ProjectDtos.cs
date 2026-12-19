using Aligno.Domain.Enums;
using System.Text.Json.Serialization;

namespace Aligno.Application.DTOs.Projects;

public record CreateProjectRequest(
    string Name,
    string ProjectKey,
    string? Description = null,
    ProjectVisibility Visibility = ProjectVisibility.Private,
    int DefaultSprintDays = 14,
    DateOnly? StartDate = null,
    DateOnly? EndDate = null);

public record UpdateProjectRequest(
    string Name,
    string? Description = null,
    ProjectVisibility Visibility = ProjectVisibility.Private,
    ProjectStatus Status = ProjectStatus.Active,
    int DefaultSprintDays = 14,
    DateOnly? StartDate = null,
    DateOnly? EndDate = null);

public record UpdateBoardBackgroundRequest([property: JsonRequired] string? BackgroundImageUrl);

public record AddProjectMemberRequest(Guid UserId, ProjectRole Role = ProjectRole.TeamMember);
public record UpdateProjectMemberRoleRequest(ProjectRole Role);

public record CreateBoardColumnRequest(string Name, ColumnCategory ColumnCategory, int? WipLimit = null, string? ColorHex = null, int? SortOrder = null);
public record UpdateBoardColumnRequest(string Name, int? WipLimit = null, string? ColorHex = null);
public record ReorderColumnsRequest(List<Guid> OrderedColumnIds);

public record CreateLabelRequest(string Name, string ColorHex);
public record UpdateLabelRequest(string Name, string ColorHex);

public record ActiveSprintSummaryDto(
    Guid Id,
    string Name,
    DateOnly StartDate,
    DateOnly EndDate,
    decimal CommittedPoints,
    decimal CompletedPoints,
    int TotalTasks,
    int DoneTasks);

public record ProjectDto(
    Guid Id,
    Guid WorkspaceId,
    string Name,
    string ProjectKey,
    string? Description,
    ProjectVisibility Visibility,
    ProjectStatus Status,
    int DefaultSprintDays,
    DateOnly? StartDate,
    DateOnly? EndDate,
    ProjectRole CurrentUserRole,
    int MemberCount,
    int TaskCount,
    ActiveSprintSummaryDto? ActiveSprint,
    DateTime CreatedAt);

public record ProjectMemberDto(
    Guid UserId,
    string Email,
    string FullName,
    string? AvatarUrl,
    string? JobTitle,
    ProjectRole Role,
    DateTime JoinedAt);

public record BoardColumnDto(
    Guid Id,
    Guid ProjectId,
    string Name,
    ColumnCategory ColumnCategory,
    bool IsSystemColumn,
    int? WipLimit,
    string? ColorHex,
    int SortOrder);

public record LabelDto(
    Guid Id,
    Guid ProjectId,
    string Name,
    string ColorHex);
