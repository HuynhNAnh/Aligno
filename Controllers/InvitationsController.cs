using Aligno.Application.Common;
using Aligno.Application.DTOs.Workspaces;
using Aligno.Application.Interfaces;
using Aligno.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aligno.Controllers;

[ApiController]
[Route("api/v1/invitations")]
public class InvitationsController : ControllerBase
{
    private readonly InvitationService _invitationService;
    private readonly ICurrentUserService _currentUser;

    public InvitationsController(InvitationService invitationService, ICurrentUserService currentUser)
    {
        _invitationService = invitationService;
        _currentUser = currentUser;
    }

    [HttpGet("{token}")]
    [AllowAnonymous]
    public async Task<ActionResult<ApiResponse<InvitationDto>>> Preview(string token, CancellationToken ct)
    {
        var result = await _invitationService.PreviewInvitationAsync(token, ct);
        return Ok(ApiResponse<InvitationDto>.Ok(result));
    }

    [HttpPost("{token}/accept")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<InvitationDto>>> Accept(string token, CancellationToken ct)
    {
        var result = await _invitationService.AcceptInvitationAsync(_currentUser.RequiredUserId, token, ct);
        return Ok(ApiResponse<InvitationDto>.Ok(result));
    }

    [HttpPost("{token}/decline")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<object>>> Decline(string token, CancellationToken ct)
    {
        await _invitationService.DeclineInvitationAsync(_currentUser.RequiredUserId, token, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Đã từ chối lời mời." }));
    }
}
