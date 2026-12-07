using Backend.Logging;
using Backend.Models.DTOs.Response;
using Backend.Services.UseCases.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Backend.Controllers;

[Route("api/files")]
[Tags("Files")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public class FileController(IFileService fileService, ILogger<FileController> logger) : ApiControllerBase {
    [HttpPost]
    [Authorize(Roles = "Admin, Instructor")]
    [Consumes("multipart/form-data")]
    [EndpointSummary("Upload a file")]
    [EndpointDescription("Uploads a file and returns the created file id.")]
    [ProducesResponseType<Wrapper<uint>>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<uint>> Upload(IFormFile file, CancellationToken cancellationToken)
    {
        logger.EndpointInvoked(nameof(Upload), AuthenticatedUserId, HttpContext.TraceIdentifier);
        await using var stream = file.OpenReadStream();
        uint newFileId = await fileService.UploadAsync(stream, file.FileName, file.ContentType, file.Length, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { fileId = newFileId }, newFileId);
    }

    [HttpGet("{fileId:uint}")]
    [Authorize]
    [EndpointSummary("Get file metadata")]
    [EndpointDescription("Returns metadata of a stored file.")]
    [ProducesResponseType<Wrapper<FileResponseDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FileResponseDto>> GetById(uint fileId, CancellationToken cancellationToken) => Ok(await fileService.GetByIdAsync(fileId, cancellationToken));

    [HttpGet("{fileId:uint}/download")]
    [Authorize]
    [EndpointSummary("Download or stream a file")]
    [EndpointDescription("Streams the binary content of a stored file with HTTP Range support.")]
    [ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status206PartialContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Download(uint fileId, CancellationToken cancellationToken)
    {
        var download = await fileService.OpenDownloadAsync(fileId, cancellationToken);
        return File(download.Stream, download.ContentType, download.FileName, enableRangeProcessing: true);
    }

    [HttpDelete("{fileId:uint}")]
    [Authorize(Roles = "Admin, Instructor")]
    [EndpointSummary("Delete a file")]
    [EndpointDescription("Deletes a stored file if it is not attached to any lesson, question, or answer option.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(uint fileId, CancellationToken cancellationToken)
    {
        logger.EndpointInvoked(nameof(Delete), AuthenticatedUserId, HttpContext.TraceIdentifier);
        await fileService.DeleteAsync(fileId, cancellationToken);
        return NoContent();
    }
}