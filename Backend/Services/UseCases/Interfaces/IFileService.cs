using Backend.Models.DTOs.Response;

namespace Backend.Services.UseCases.Interfaces;

public interface IFileService {
    Task<uint> UploadAsync(Stream content, string fileName, string contentType, long sizeBytes, CancellationToken ct);

    Task<FileResponseDto> GetByIdAsync(uint fileId, CancellationToken ct);

    Task<FileDownloadResult> OpenDownloadAsync(uint fileId, CancellationToken ct);

    Task DeleteAsync(uint fileId, CancellationToken ct);
}