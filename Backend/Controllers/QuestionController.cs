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
[Route("api/questions")]
[Tags("Questions")]
public class QuestionController(IQuestionService questionService, ILogger<QuestionController> logger) : ApiControllerBase {
    [HttpGet("{questionId:uint}")]
    [Authorize(Roles = "Admin,Instructor")]
    [EndpointSummary("Get question detail")]
    [ProducesResponseType<Wrapper<QuestionEditorResponseDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<QuestionEditorResponseDto>> GetQuestion(uint questionId, CancellationToken ct) => Ok(await questionService.GetByIdAsync(questionId, ct));

    [HttpGet("{questionId:uint}/options")]
    [Authorize]
    [RequiresPaging]
    [EndpointSummary("Get answer options")]
    [EndpointDescription("Returns question options without correctness information.")]
    [ProducesResponseType<Wrapper<AnswerOptionResponseDto[]>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AnswerOptionResponseDto[]>> GetAnswerOptions(uint questionId, [FromQuery] RequestQuery requestQuery, CancellationToken ct)
    {
        var (options, metadata) = await questionService.GetOptionsAsync(questionId, requestQuery, ct);
        return Ok(options, metadata);
    }

    [HttpGet("{questionId:uint}/options/editor")]
    [Authorize(Roles = "Admin,Instructor")]
    [RequiresPaging]
    [EndpointSummary("Get answer options for editing")]
    [ProducesResponseType<Wrapper<AnswerOptionEditorResponseDto[]>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AnswerOptionEditorResponseDto[]>> GetAnswerOptionsForEditor(uint questionId, [FromQuery] RequestQuery requestQuery, CancellationToken ct)
    {
        var (options, metadata) = await questionService.GetOptionsForEditorAsync(questionId, requestQuery, ct);
        return Ok(options, metadata);
    }

    [HttpPost("{questionId:uint}/options")]
    [Authorize(Roles = "Admin,Instructor")]
    [EndpointSummary("Create an answer option")]
    [ProducesResponseType<Wrapper<uint>>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<uint>> CreateAnswerOption(uint questionId, [FromBody] CreateAnswerOptionRequestDto requestDto, CancellationToken ct)
    {
        logger.EndpointInvoked(nameof(CreateAnswerOption), AuthenticatedUserId, HttpContext.TraceIdentifier);
        uint answerOptionId = await questionService.CreateAnswerOptionAsync(questionId, requestDto, ct);
        return CreatedAtAction(nameof(GetAnswerOptionsForEditor), new { questionId, page = 1, pageSize = 10 }, answerOptionId);
    }

    [HttpPut("{questionId:uint}/options/{optionId:uint}")]
    [Authorize(Roles = "Admin,Instructor")]
    [EndpointSummary("Update an answer option")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateAnswerOption(uint questionId, uint optionId, [FromBody] UpdateAnswerOptionRequestDto requestDto, CancellationToken ct)
    {
        logger.EndpointInvoked(nameof(UpdateAnswerOption), AuthenticatedUserId, HttpContext.TraceIdentifier);
        await questionService.UpdateAnswerOptionAsync(questionId, optionId, requestDto, ct);
        return NoContent();
    }

    [HttpDelete("{questionId:uint}/options/{optionId:uint}")]
    [Authorize(Roles = "Admin,Instructor")]
    [EndpointSummary("Delete an answer option")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteAnswerOption(uint questionId, uint optionId, CancellationToken ct)
    {
        logger.EndpointInvoked(nameof(DeleteAnswerOption), AuthenticatedUserId, HttpContext.TraceIdentifier);
        await questionService.DeleteAnswerOptionAsync(questionId, optionId, ct);
        return NoContent();
    }

    [HttpPost]
    [Authorize(Roles = "Instructor,Admin")]
    [EndpointSummary("Create a question")]
    [ProducesResponseType<Wrapper<uint>>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<uint>> CreateQuestion([FromBody] CreateQuestionRequestDto requestDto, CancellationToken ct)
    {
        logger.EndpointInvoked(nameof(CreateQuestion), AuthenticatedUserId, HttpContext.TraceIdentifier);
        uint newQuestionId = await questionService.CreateAsync(requestDto, ct);
        return CreatedAtAction(nameof(GetQuestion), new { questionId = newQuestionId }, newQuestionId);
    }

    [HttpPut("{questionId:uint}")]
    [Authorize(Roles = "Instructor,Admin")]
    [EndpointSummary("Update a question")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateQuestion(uint questionId, [FromBody] CreateQuestionRequestDto requestDto, CancellationToken ct)
    {
        logger.EndpointInvoked(nameof(UpdateQuestion), AuthenticatedUserId, HttpContext.TraceIdentifier);
        await questionService.UpdateAsync(questionId, requestDto, ct);
        return NoContent();
    }

    [HttpDelete("{questionId:uint}")]
    [Authorize(Roles = "Instructor,Admin")]
    [EndpointSummary("Delete a question")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteQuestion(uint questionId, CancellationToken ct)
    {
        logger.EndpointInvoked(nameof(DeleteQuestion), AuthenticatedUserId, HttpContext.TraceIdentifier);
        await questionService.DeleteAsync(questionId, ct);
        return NoContent();
    }
}