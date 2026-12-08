using Backend.Extensions;
using Backend.Logging;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Services.UseCases.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Backend.Controllers;

[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
[Route("api/users")]
[Tags("Users")]
public class UserController(IUserService userService, ILogger<UserController> logger) : ApiControllerBase {
    [HttpGet("me/courses")]
    [Authorize]
    [RequiresPaging]
    [EndpointSummary("Get my courses")]
    [ProducesResponseType<Wrapper<UserCourseResponseDto[]>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<UserCourseResponseDto[]>> GetMyCourses([FromQuery] RequestQuery requestQuery, CancellationToken ct)
    {
        var (courses, metadata) = await userService.GetMyCoursesAsync(requestQuery, ct);
        return Ok(courses, metadata);
    }

    [HttpGet("me/files")]
    [Authorize]
    [RequiresPaging]
    [EndpointSummary("Get my uploaded files")]
    [ProducesResponseType<Wrapper<FileResponseDto[]>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<FileResponseDto[]>> GetMyFiles([FromQuery] RequestQuery requestQuery, CancellationToken ct)
    {
        var (files, metadata) = await userService.GetMyFilesAsync(requestQuery, ct);
        return Ok(files, metadata);
    }

    [HttpGet("me/progress/{courseId:uint}")]
    [Authorize]
    [RequiresPaging]
    [EndpointSummary("Get my learning progress")]
    [ProducesResponseType<Wrapper<UserLessonProgressResponseDto[]>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<UserLessonProgressResponseDto[]>> GetMyProgress(uint courseId, [FromQuery] RequestQuery requestQuery, CancellationToken ct)
    {
        var (progress, metadata) = await userService.GetMyProgressAsync(courseId, requestQuery, ct);
        return Ok(progress, metadata);
    }

    [HttpGet]
    [Authorize(Roles = "Admin, Instructor")]
    [RequiresPaging]
    [EndpointSummary("List users")]
    [EndpointDescription("Returns a paginated, filterable list of users without sensitive account data.")]
    [ProducesResponseType<Wrapper<UserResponseDto[]>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetUsers([FromQuery] RequestQuery query, CancellationToken ct)
    {
        var (users, metadata) = await userService.GetUsersAsync(query, ct);
        return Ok(users, metadata);
    }

    [HttpPut]
    [Authorize]
    [EndpointSummary("Update a currently logged in user")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateUser([FromBody] UpdateUserRequestDto requestDto, CancellationToken ct)
    {
        logger.EndpointInvoked(nameof(UpdateUser), AuthenticatedUserId, HttpContext.TraceIdentifier);
        await userService.UpdateAsync(requestDto, ct);
        return NoContent();
    }

    [HttpDelete]
    [Authorize]
    [EndpointSummary("Delete a currently logged in user")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteUser(CancellationToken ct)
    {
        logger.EndpointInvoked(nameof(DeleteUser), AuthenticatedUserId, HttpContext.TraceIdentifier);
        await userService.DeleteAsync(ct);
        return NoContent();
    }
}