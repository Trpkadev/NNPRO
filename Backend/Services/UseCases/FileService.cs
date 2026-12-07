using Backend.Configuration;
using Backend.Data;
using Backend.Exceptions;
using Backend.Extensions;
using Backend.Logging;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;
using Backend.Services.UseCases.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Backend.Services.UseCases;

public class FileService(AppDbContext db, ICurrentUser currentUser, IOptions<FileStorageOptions> storageOptions, TimeProvider timeProvider, ILogger<FileService> logger) : IFileService {

    private static readonly Dictionary<string, SupportedFileFormat> SupportedFormats = new(StringComparer.OrdinalIgnoreCase) {
        ["image/jpeg"] = new SupportedFileFormat(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg" }, h => h.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF])),
        ["image/png"] = new SupportedFileFormat(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".png" }, h => h.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])),
        ["image/gif"] = new SupportedFileFormat(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".gif" }, h => h.StartsWith("GIF87a"u8) || h.StartsWith("GIF89a"u8)),
        ["image/webp"] = new SupportedFileFormat(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".webp" }, h => h.Length >= 12 && h.StartsWith("RIFF"u8) && h[8..12].SequenceEqual("WEBP"u8)),
        ["application/pdf"] = new SupportedFileFormat(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".pdf" }, h => h.StartsWith("%PDF-"u8)),
        ["video/mp4"] = new SupportedFileFormat(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".mp4" }, h => h.Length >= 8 && h[4..8].SequenceEqual("ftyp"u8)),
        ["video/webm"] = new SupportedFileFormat(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".webm" }, h => h.StartsWith((ReadOnlySpan<byte>)[0x1A, 0x45, 0xDF, 0xA3])),
        ["application/zip"] = new SupportedFileFormat(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".zip" }, h => h.StartsWith((ReadOnlySpan<byte>)[0x50, 0x4B, 0x03, 0x04]) || h.StartsWith((ReadOnlySpan<byte>)[0x50, 0x4B, 0x05, 0x06])),
        ["text/plain"] = new SupportedFileFormat(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".txt" }, h => !h.IsEmpty && !h.Contains((byte)0))
    };

    public async Task<uint> UploadAsync(Stream content, string fileName, string contentType, long sizeBytes, CancellationToken ct)
    {
        if (sizeBytes <= 0)
            throw ServiceException.BadRequest(Resources.ErrorStoredFileEmpty);

        var options = storageOptions.Value;
        if (sizeBytes > options.MaxFileSizeBytes)
            throw ServiceException.BadRequest(Resources.ErrorStoredFileTooLarge);

        string safeOriginalName = Path.GetFileName(fileName);
        string extension = Path.GetExtension(safeOriginalName);
        string normalizedContentType = contentType.Trim();

        if (!IsSupportedFile(content, normalizedContentType, extension))
            throw ServiceException.BadRequest(Resources.ErrorStoredFileInvalidType);

        string rootPath = Path.GetFullPath(options.RootPath);
        Directory.CreateDirectory(rootPath);

        string storageFileName = $"{Guid.NewGuid():N}{extension.ToLowerInvariant()}";
        string fullPath = Path.Combine(rootPath, storageFileName);

        await using (FileStream targetStream = new(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
        {
            await content.CopyToAsync(targetStream, ct);
        }

        StoredFile storedFile = new() {
            FileName = safeOriginalName,
            StoragePath = storageFileName,
            ContentType = normalizedContentType,
            SizeBytes = sizeBytes,
            OwnerId = currentUser.Id
        };

        try
        {
            db.StoredFiles.Add(storedFile);
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            TryDeletePhysicalFile(fullPath, 0);
            throw;
        }

        logger.StoredFileUploaded(currentUser.Id, storedFile.Id, storedFile.SizeBytes);
        return storedFile.Id;
    }

    public async Task<FileResponseDto> GetByIdAsync(uint fileId, CancellationToken ct)
    {
        return await db.StoredFiles.AsNoTracking()
                   .Where(candidate => candidate.Id == fileId)
                   .Select(candidate => new FileResponseDto(
                       candidate.Id,
                       candidate.FileName,
                       candidate.ContentType,
                       candidate.SizeBytes,
                       candidate.CreatedAtUtc,
                       candidate.OwnerId))
                   .FirstOrDefaultAsync(ct)
               ?? throw ServiceException.NotFound(Resources.ErrorStoredFileNotFound);
    }

    public async Task<FileDownloadResult> OpenDownloadAsync(uint fileId, CancellationToken ct)
    {
        var file = await db.StoredFiles.AsNoTracking()
                       .Where(candidate => candidate.Id == fileId)
                       .Select(candidate => new {
                           candidate.StoragePath,
                           candidate.ContentType,
                           candidate.FileName
                       })
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorStoredFileNotFound);

        string fullPath = ResolveSafePath(storageOptions.Value.RootPath, file.StoragePath);
        if (!File.Exists(fullPath))
            throw ServiceException.NotFound(Resources.ErrorStoredFileNotFound);

        FileStream stream = new(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
        return new FileDownloadResult(stream, file.ContentType, file.FileName);
    }

    public async Task DeleteAsync(uint fileId, CancellationToken ct)
    {
        var file = await db.StoredFiles.AsNoTracking()
                       .Where(candidate => candidate.Id == fileId)
                       .Select(candidate => new {
                           candidate.Id,
                           candidate.OwnerId,
                           candidate.StoragePath
                       })
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorStoredFileNotFound);

        if (file.OwnerId != currentUser.Id)
            throw ServiceException.Forbidden(Resources.ErrorStoredFileForbidden);

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        int updated = await db.StoredFiles.Where(candidate => candidate.Id == fileId
                                                              && !db.Lessons.Any(lesson => lesson.VideoId == fileId || lesson.Attachments.Any(attachment => attachment.Id == fileId))
                                                              && !db.Questions.Any(question => question.ImageId == fileId)
                                                              && !db.AnswerOptions.Any(option => option.ImageId == fileId))
            .ExecuteUpdateAsync(setters => setters.SetProperty(candidate => candidate.DeletedAtUtc, nowUtc), ct);

        if (updated == 0)
        {
            bool stillExists = await db.StoredFiles.AsNoTracking().AnyAsync(candidate => candidate.Id == fileId, ct);
            if (!stillExists)
                throw ServiceException.NotFound(Resources.ErrorStoredFileNotFound);

            throw ServiceException.Conflict(Resources.ErrorStoredFileInUse);
        }

        string fullPath = ResolveSafePath(storageOptions.Value.RootPath, file.StoragePath);
        TryDeletePhysicalFile(fullPath, fileId);

        logger.StoredFileDeleted(currentUser.Id, fileId);
    }

    private static bool IsSupportedFile(Stream stream, string contentType, string extension)
    {
        if (string.IsNullOrWhiteSpace(extension))
            return false;

        if (!SupportedFormats.TryGetValue(contentType, out var format) || !format.Extensions.Contains(extension))
            return false;

        if (!stream.CanSeek)
            return true;

        Span<byte> buffer = stackalloc byte[12];
        int bytesRead = stream.ReadAtLeast(buffer, buffer.Length, false);
        stream.Position = 0;

        return format.IsValidHeader(buffer[..bytesRead]);
    }

    private static string ResolveSafePath(string rootPath, string storagePath)
    {
        string normalizedRoot = Path.GetFullPath(rootPath);
        string combinedPath = Path.GetFullPath(Path.Combine(normalizedRoot, storagePath));

        return !combinedPath.StartsWith(normalizedRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            ? throw ServiceException.BadRequest(Resources.ErrorStoredFileInvalidType)
            : combinedPath;
    }

    private void TryDeletePhysicalFile(string fullPath, uint fileId)
    {
        try
        {
            if (File.Exists(fullPath))
                File.Delete(fullPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.StoredFilePhysicalDeleteFailed(ex, fileId, fullPath);
        }
    }

    private sealed record SupportedFileFormat(HashSet<string> Extensions, HeaderValidator IsValidHeader);

    private delegate bool HeaderValidator(ReadOnlySpan<byte> header);
}