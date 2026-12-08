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
[Route("api/lessons")]
[Tags("Lessons")]
public class LessonController(ILessonService lessonService, ILogger<LessonController> logger) : ApiControllerBase {
    [HttpGet("{id:uint}")]
    [Authorize]
    [EndpointSummary("Get lesson detail")]
    [EndpointDescription("Returns complete information about a specific lesson, including text content, video URLs, and attachments.")]
    [ProducesResponseType<Wrapper<LessonResponseDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<LessonResponseDto>> GetLessonById(uint id, CancellationToken ct) => Ok(await lessonService.GetByIdAsync(id, ct));

    [HttpGet("{lessonId:uint}/attachments")]
    [Authorize]
    [RequiresPaging]
    [EndpointSummary("Get lesson attachments")]
    [ProducesResponseType<Wrapper<AttachmentResponseDto[]>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AttachmentResponseDto[]>> GetAttachments([FromRoute] uint lessonId, [FromQuery] RequestQuery requestQuery, CancellationToken ct)
    {
        var (attachments, metadata) = await lessonService.GetAttachmentsAsync(lessonId, requestQuery, ct);
        return Ok(attachments, metadata);
    }

    [HttpPost]
    [Authorize(Roles = "Instructor,Admin")]
    [EndpointSummary("Create a lesson")]
    [ProducesResponseType<Wrapper<uint>>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<uint>> CreateLesson([FromBody] CreateLessonRequestDto requestDto, CancellationToken ct)
    {
        logger.EndpointInvoked(nameof(CreateLesson), AuthenticatedUserId, HttpContext.TraceIdentifier);
        uint newLessonId = await lessonService.CreateAsync(requestDto, ct);
        return CreatedAtAction(nameof(GetLessonById), new { id = newLessonId }, newLessonId);
    }

    [HttpPut("{lessonId:uint}")]
    [Authorize(Roles = "Instructor,Admin")]
    [EndpointSummary("Update a lesson")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateLesson(uint lessonId, [FromBody] CreateLessonRequestDto requestDto, CancellationToken ct)
    {
        logger.EndpointInvoked(nameof(UpdateLesson), AuthenticatedUserId, HttpContext.TraceIdentifier);
        await lessonService.UpdateAsync(lessonId, requestDto, ct);
        return NoContent();
    }

    [HttpDelete("{lessonId:uint}")]
    [Authorize(Roles = "Instructor,Admin")]
    [EndpointSummary("Delete a lesson")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteLesson(uint lessonId, CancellationToken ct)
    {
        logger.EndpointInvoked(nameof(DeleteLesson), AuthenticatedUserId, HttpContext.TraceIdentifier);
        await lessonService.DeleteAsync(lessonId, ct);
        return NoContent();
    }

    [HttpPut("{lessonId:uint}/progress")]
    [Authorize(Roles = "Student")]
    [EndpointSummary("Update lesson progress")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateProgress(uint lessonId, [FromBody] UpdateProgressDto dto, CancellationToken ct)
    {
        logger.EndpointInvoked(nameof(UpdateProgress), AuthenticatedUserId, HttpContext.TraceIdentifier);
        await lessonService.UpdateProgressAsync(lessonId, dto, ct);
        return NoContent();
    }

    [HttpPost("attachments")]
    [Authorize(Roles = "Instructor,Admin")]
    [EndpointSummary("Add attachment to a lesson")]
    [ProducesResponseType<Wrapper<uint>>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<uint>> AddAttachment([FromBody] AttachmentRequestDto dto, CancellationToken ct)
    {
        logger.EndpointInvoked(nameof(AddAttachment), AuthenticatedUserId, HttpContext.TraceIdentifier);
        uint attachmentId = await lessonService.AddAttachmentAsync(dto, ct);
        return CreatedAtAction(nameof(GetLessonById), new { id = dto.LessonId }, attachmentId);
    }

    [HttpDelete("{lessonId:uint}/attachments/{attachmentId:uint}")]
    [Authorize(Roles = "Instructor,Admin")]
    [EndpointSummary("Delete lesson attachment")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteAttachment(uint lessonId, uint attachmentId, CancellationToken ct)
    {
        logger.EndpointInvoked(nameof(DeleteAttachment), AuthenticatedUserId, HttpContext.TraceIdentifier);
        await lessonService.DeleteAttachmentAsync(lessonId, attachmentId, ct);
        return NoContent();
    }
}