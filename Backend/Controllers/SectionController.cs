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
[Route("api/sections")]
[Tags("Sections")]
public class SectionController(ISectionService sectionService, ILogger<SectionController> logger) : ApiControllerBase {
    [HttpGet("{sectionId:uint}")]
    [Authorize(Roles = "Instructor,Admin")]
    [EndpointSummary("Get section detail")]
    [EndpointDescription("Returns the details of a section.")]
    [ProducesResponseType<Wrapper<SectionResponseDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SectionResponseDto>> GetSectionById([FromRoute] uint sectionId, CancellationToken ct) => Ok(await sectionService.GetByIdAsync(sectionId, ct));

    [HttpGet("{sectionId:uint}/lessons")]
    [Authorize]
    [RequiresPaging]
    [EndpointSummary("Get section lessons")]
    [ProducesResponseType<Wrapper<LessonResponseWrapperDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<LessonResponseWrapperDto>> GetSectionLessons([FromRoute] uint sectionId, [FromQuery] RequestQuery requestQuery, CancellationToken ct)
    {
        var (lessons, metadata) = await sectionService.GetLessonsAsync(sectionId, requestQuery, ct);
        return Ok(lessons, metadata);
    }

    [HttpGet("{sectionId:uint}/quizzes")]
    [Authorize]
    [RequiresPaging]
    [EndpointSummary("Get section quizzes")]
    [ProducesResponseType<Wrapper<QuizSummaryResponseDto[]>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<QuizSummaryResponseDto[]>> GetSectionQuizzes([FromRoute] uint sectionId, [FromQuery] RequestQuery requestQuery, CancellationToken ct)
    {
        var (quizzes, metadata) = await sectionService.GetQuizzesAsync(sectionId, requestQuery, ct);
        return Ok(quizzes, metadata);
    }

    [HttpPost]
    [Authorize(Roles = "Instructor,Admin")]
    [EndpointSummary("Create a section")]
    [EndpointDescription("Creates a new section for a specific course.")]
    [ProducesResponseType<Wrapper<uint>>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<uint>> CreateSection([FromBody] CreateSectionRequestDto requestDto, CancellationToken ct)
    {
        logger.EndpointInvoked(nameof(CreateSection), AuthenticatedUserId, HttpContext.TraceIdentifier);
        uint newSectionId = await sectionService.CreateAsync(requestDto, ct);
        return CreatedAtAction(nameof(GetSectionById), new { sectionId = newSectionId }, newSectionId);
    }

    [HttpPut("{sectionId:uint}")]
    [Authorize(Roles = "Instructor,Admin")]
    [EndpointSummary("Update a section")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateSection(uint sectionId, [FromBody] UpdateSectionRequestDto requestDto, CancellationToken ct)
    {
        logger.EndpointInvoked(nameof(UpdateSection), AuthenticatedUserId, HttpContext.TraceIdentifier);
        await sectionService.UpdateAsync(sectionId, requestDto, ct);
        return NoContent();
    }

    [HttpDelete("{sectionId:uint}")]
    [Authorize(Roles = "Instructor,Admin")]
    [EndpointSummary("Delete a section")]
    [EndpointDescription("Removes a section and cascades deletion to its lessons and quizzes.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteSection(uint sectionId, CancellationToken ct)
    {
        logger.EndpointInvoked(nameof(DeleteSection), AuthenticatedUserId, HttpContext.TraceIdentifier);
        await sectionService.DeleteAsync(sectionId, ct);
        return NoContent();
    }
}