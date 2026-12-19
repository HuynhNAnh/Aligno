using Aligno.Application.DTOs.Admin;
using Aligno.Application.DTOs.Auth;
using Aligno.Application.DTOs.Ml;
using Aligno.Application.DTOs.Projects;
using Aligno.Application.DTOs.Sprints;
using Aligno.Application.DTOs.Tasks;
using Aligno.Application.DTOs.Workspaces;
using FluentValidation;

namespace Aligno.Application.Validators;

public class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    public RegisterRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(255);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(6).MaximumLength(128);
    }
}

public class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Password).NotEmpty();
    }
}

public class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(x => x.CurrentPassword).NotEmpty();
        RuleFor(x => x.NewPassword).NotEmpty().MinimumLength(6).MaximumLength(128);
    }
}

public class UpdateProfileRequestValidator : AbstractValidator<UpdateProfileRequest>
{
    public UpdateProfileRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.JobTitle).MaximumLength(100);
        RuleFor(x => x.TimeZone).NotEmpty().MaximumLength(64);
    }
}

public class CreateWorkspaceRequestValidator : AbstractValidator<CreateWorkspaceRequest>
{
    public CreateWorkspaceRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Slug).MaximumLength(100).Matches("^[a-z0-9-]+$").When(x => !string.IsNullOrWhiteSpace(x.Slug));
        RuleFor(x => x.Description).MaximumLength(1000);
    }
}

public class CreateInvitationRequestValidator : AbstractValidator<CreateInvitationRequest>
{
    public CreateInvitationRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(255);
    }
}

public class CreateProjectRequestValidator : AbstractValidator<CreateProjectRequest>
{
    public CreateProjectRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
        RuleFor(x => x.ProjectKey).NotEmpty().Length(2, 10).Matches("^[A-Za-z0-9]+$");
        RuleFor(x => x.DefaultSprintDays).InclusiveBetween(1, 90);
        RuleFor(x => x.EndDate).GreaterThanOrEqualTo(x => x.StartDate!.Value)
            .When(x => x.StartDate.HasValue && x.EndDate.HasValue)
            .WithMessage("Ngày kết thúc dự án phải lớn hơn hoặc bằng ngày bắt đầu.");
    }
}

public class CreateSprintRequestValidator : AbstractValidator<CreateSprintRequest>
{
    public CreateSprintRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Goal).MaximumLength(1000);
        RuleFor(x => x.EndDate).GreaterThan(x => x.StartDate)
            .WithMessage("Ngày kết thúc Sprint phải lớn hơn ngày bắt đầu (BR-03).");
    }
}

public class UpdateSprintRequestValidator : AbstractValidator<UpdateSprintRequest>
{
    public UpdateSprintRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Goal).MaximumLength(1000);
        RuleFor(x => x.EndDate).GreaterThan(x => x.StartDate)
            .WithMessage("Ngày kết thúc Sprint phải lớn hơn ngày bắt đầu (BR-03).");
    }
}

public class CreateTaskRequestValidator : AbstractValidator<CreateTaskRequest>
{
    public CreateTaskRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(255);
        RuleFor(x => x.StoryPoints).GreaterThanOrEqualTo(0).When(x => x.StoryPoints.HasValue);
        RuleFor(x => x.EstimateHours).GreaterThanOrEqualTo(0).When(x => x.EstimateHours.HasValue);
        RuleFor(x => x.DueDate).GreaterThanOrEqualTo(x => x.StartDate!.Value)
            .When(x => x.StartDate.HasValue && x.DueDate.HasValue)
            .WithMessage("Hạn chót công việc phải lớn hơn hoặc bằng ngày bắt đầu (BR-03).");
    }
}

public class UpdateTaskRequestValidator : AbstractValidator<UpdateTaskRequest>
{
    public UpdateTaskRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(255);
        RuleFor(x => x.StoryPoints).GreaterThanOrEqualTo(0).When(x => x.StoryPoints.HasValue);
        RuleFor(x => x.EstimateHours).GreaterThanOrEqualTo(0).When(x => x.EstimateHours.HasValue);
        RuleFor(x => x.DueDate).GreaterThanOrEqualTo(x => x.StartDate!.Value)
            .When(x => x.StartDate.HasValue && x.DueDate.HasValue)
            .WithMessage("Hạn chót công việc phải lớn hơn hoặc bằng ngày bắt đầu (BR-03).");
    }
}

public class UpdateUserRoleRequestValidator : AbstractValidator<UpdateUserRoleRequest>
{
    public UpdateUserRoleRequestValidator()
    {
        RuleFor(x => x.SystemRole).IsInEnum();
        RuleFor(x => x.Reason).MaximumLength(500);
    }
}

public class AdminTransferWorkspaceOwnerRequestValidator : AbstractValidator<AdminTransferWorkspaceOwnerRequest>
{
    public AdminTransferWorkspaceOwnerRequestValidator()
    {
        RuleFor(x => x.NewOwnerUserId).NotEmpty().WithMessage("Vui lòng chọn thành viên nhận quyền Owner.");
        RuleFor(x => x.Reason).MaximumLength(500);
    }
}

public class AdminCreateUserRequestValidator : AbstractValidator<AdminCreateUserRequest>
{
    public AdminCreateUserRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(255);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(6).MaximumLength(128);
        RuleFor(x => x.JobTitle).MaximumLength(100);
        RuleFor(x => x.SystemRole).IsInEnum();
    }
}

public class AdminResetPasswordRequestValidator : AbstractValidator<AdminResetPasswordRequest>
{
    public AdminResetPasswordRequestValidator()
    {
        RuleFor(x => x.NewPassword).NotEmpty().MinimumLength(6).MaximumLength(128);
        RuleFor(x => x.Reason).MaximumLength(500);
    }
}

public class AdminSendAnnouncementRequestValidator : AbstractValidator<AdminSendAnnouncementRequest>
{
    private static readonly string[] AllowedSeverities = ["Info", "Warning", "Maintenance"];
    private static readonly string[] AllowedAudiences = ["AllActiveUsers", "WorkspaceOwnersOnly", "SpecificWorkspace"];

    public AdminSendAnnouncementRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Message).NotEmpty().MaximumLength(2000);
        RuleFor(x => x.Severity).Must(s => AllowedSeverities.Contains(s, StringComparer.OrdinalIgnoreCase))
            .WithMessage("Mức độ thông báo phải là Info, Warning hoặc Maintenance.");
        RuleFor(x => x.Audience).Must(a => AllowedAudiences.Contains(a, StringComparer.OrdinalIgnoreCase))
            .WithMessage("Phạm vi nhận phải là AllActiveUsers, WorkspaceOwnersOnly hoặc SpecificWorkspace.");
        RuleFor(x => x.TargetWorkspaceId).NotNull()
            .When(x => string.Equals(x.Audience, "SpecificWorkspace", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Vui lòng chọn Workspace mục tiêu khi gửi phạm vi SpecificWorkspace.");
    }
}

public class TaskSuggestionRequestValidator : AbstractValidator<TaskSuggestionRequest>
{
    public TaskSuggestionRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MinimumLength(3).MaximumLength(250);
        RuleFor(x => x.Description).MaximumLength(4000);
        RuleFor(x => x.SubtaskCount).InclusiveBetween(0, 50);
    }
}

public class AssigneeRecommendationRequestValidator : AbstractValidator<AssigneeRecommendationRequest>
{
    public AssigneeRecommendationRequestValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MinimumLength(3).MaximumLength(250);
        RuleFor(x => x.Description).MaximumLength(4000);
        RuleFor(x => x.EstimateHours).InclusiveBetween(0.25m, 500m).When(x => x.EstimateHours.HasValue);
        RuleFor(x => x.TopN).InclusiveBetween(1, 20);
    }
}

public class MlConfigUpdateRequestValidator : AbstractValidator<MlConfigUpdateRequest>
{
    public MlConfigUpdateRequestValidator()
    {
        RuleFor(x => x.AutoRetrainIntervalHours)
            .InclusiveBetween(1, 168)
            .When(x => x.AutoRetrainIntervalHours.HasValue)
            .WithMessage("Chu kỳ tự động huấn luyện lại phải từ 1 đến 168 giờ.");
    }
}

public class AssistantChatRequestValidator : AbstractValidator<AssistantChatRequest>
{
    public AssistantChatRequestValidator()
    {
        RuleFor(x => x.Message)
            .NotEmpty().WithMessage("Vui lòng nhập câu hỏi.")
            .MinimumLength(2).WithMessage("Câu hỏi cần tối thiểu 2 ký tự.")
            .MaximumLength(500).WithMessage("Câu hỏi tối đa 500 ký tự.");
    }
}
