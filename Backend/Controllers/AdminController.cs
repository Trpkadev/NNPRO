using Backend.Extensions;
using Backend.Logging;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Services.UseCases.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Backend.Controllers;

[Authorize(Roles = "Admin")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
[Route("api/admin")]
[Tags("Administration")]
public class AdminController(IAdminService adminService, ILogger<AdminController> logger) : ApiControllerBase {
    [HttpGet("users/{userId:uint}")]
    [EndpointSummary("Get user details")]
    [ProducesResponseType<Wrapper<AdminUserDetailsDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetUser(uint userId, CancellationToken cancellationToken)
    {
        var user = await adminService.GetUserAsync(userId, cancellationToken);
        return Ok(user);
    }

    [HttpPut("users/{userId:uint}")]
    [EndpointSummary("Update a user")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateUser(uint userId, [FromBody] UpdateUserRequestDto requestDto, CancellationToken cancellationToken)
    {
        logger.EndpointInvoked(nameof(UpdateUser), AuthenticatedUserId, HttpContext.TraceIdentifier);
        await adminService.UpdateAsync(userId, requestDto, cancellationToken);
        return NoContent();
    }

    [HttpDelete("users/{userId:uint}")]
    [EndpointSummary("Delete a user")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteUser(uint userId, CancellationToken cancellationToken)
    {
        logger.EndpointInvoked(nameof(DeleteUser), AuthenticatedUserId, HttpContext.TraceIdentifier);
        await adminService.DeleteAsync(userId, cancellationToken);
        return NoContent();
    }

    [HttpPut("users/{userId:uint}/role")]
    [EndpointSummary("Update a user's role")]
    [EndpointDescription("Changing a user's role revokes their active refresh tokens and invalidates their outstanding access tokens.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateUserRole(uint userId, [FromBody] UpdateUserRoleRequestDto request, CancellationToken cancellationToken)
    {
        logger.EndpointInvoked(nameof(UpdateUserRole), AuthenticatedUserId, HttpContext.TraceIdentifier);
        await adminService.UpdateUserRoleAsync(userId, request.Role, GetClientIp(), cancellationToken);
        return NoContent();
    }

    [HttpGet("users/{userId:uint}/sessions")]
    [RequiresPaging]
    [EndpointSummary("List a user's active sessions")]
    [ProducesResponseType<Wrapper<AdminSessionResponseDto[]>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetSessions(uint userId, [FromQuery] RequestQuery query, CancellationToken cancellationToken)
    {
        var (sessions, metadata) = await adminService.GetSessionsAsync(userId, query, cancellationToken);
        return Ok(sessions, metadata);
    }

    [HttpDelete("users/{userId:uint}/sessions/{sessionId:guid}")]
    [EndpointSummary("Revoke one user session")]
    [EndpointDescription("Revokes the refresh-token family and invalidates all unexpired access tokens associated with the session.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RevokeSession(uint userId, Guid sessionId, CancellationToken cancellationToken)
    {
        logger.EndpointInvoked(nameof(RevokeSession), AuthenticatedUserId, HttpContext.TraceIdentifier);
        await adminService.RevokeSessionAsync(userId, sessionId, GetClientIp(), cancellationToken);
        return NoContent();
    }

    [HttpDelete("users/{userId:uint}/sessions")]
    [EndpointSummary("Revoke all sessions for a user")]
    [EndpointDescription("Revokes all refresh tokens and invalidates outstanding access tokens for the specified user.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RevokeAllSessions(uint userId, CancellationToken cancellationToken)
    {
        logger.EndpointInvoked(nameof(RevokeAllSessions), AuthenticatedUserId, HttpContext.TraceIdentifier);
        await adminService.RevokeAllSessionsAsync(userId, GetClientIp(), cancellationToken);
        return NoContent();
    }

    private string? GetClientIp() => HttpContext.Connection.RemoteIpAddress?.ToString();
}