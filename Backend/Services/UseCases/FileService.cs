using Backend.Configuration;
using Backend.Data;
using Backend.Exceptions;
using Backend.Extensions;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;
using Backend.Services.UseCases.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Backend.Services.UseCases;

public sealed class FileService(AppDbContext db, ICurrentUser currentUser, IOptions<FileStorageOptions> storageOptions, TimeProvider timeProvider, ILogger<FileService> logger) : IFileService {
    private const int MaxFileNameLength = 255;
    private const int MaxContentTypeLength = 128;
    private const int StreamBufferSize = 65536;

    public async Task<uint> UploadAsync(Stream content, string fileName, string contentType, long sizeBytes, CancellationToken ct)
    {
        var options = storageOptions.Value;

        if (sizeBytes <= 0)
            throw ServiceException.BadRequest("Uploaded file cannot be empty.");

        if (sizeBytes > options.MaxFileSizeBytes)
            throw ServiceException.BadRequest($"File exceeds maximum allowed size of {options.MaxFileSizeBytes} bytes.");

        string normalizedContentType = NormalizeContentType(contentType);
        if (options.AllowedContentTypes.Length > 0 && !options.AllowedContentTypes.Contains(normalizedContentType, StringComparer.OrdinalIgnoreCase))
            throw ServiceException.BadRequest($"Content type '{normalizedContentType}' is not allowed.");

        string safeFileName = SanitizeFileName(fileName);
        string extension = Path.GetExtension(safeFileName);
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        string relativePath = $"{nowUtc:yyyy}/{nowUtc:MM}/{Guid.NewGuid():N}{extension}";
        string fullPath = ResolveSafePath(relativePath);

        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        try
        {
            await using (FileStream destination = new(
                             fullPath,
                             FileMode.CreateNew,
                             FileAccess.Write,
                             FileShare.None,
                             StreamBufferSize,
                             FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                await content.CopyToAsync(destination, StreamBufferSize, ct);
            }

            long actualSize = new FileInfo(fullPath).Length;
            if (actualSize <= 0 || actualSize > options.MaxFileSizeBytes)
                throw ServiceException.BadRequest("Invalid uploaded file size.");

            StoredFile entity = new() {
                StoragePath = relativePath,
                FileName = safeFileName,
                ContentType = normalizedContentType,
                SizeBytes = actualSize,
                CreatedAtUtc = nowUtc,
                OwnerId = currentUser.Id
            };

            db.StoredFiles.Add(entity);
            await db.SaveChangesAsync(ct);

            logger.LogInformation("User {UserId} uploaded file {FileId} ({FileName}, {SizeBytes} B)", currentUser.Id, entity.Id, entity.FileName, entity.SizeBytes);
            return entity.Id;
        }
        catch
        {
            TryDeletePhysicalFile(fullPath);
            throw;
        }
    }

    public async Task<FileResponseDto> GetByIdAsync(uint fileId, CancellationToken ct)
    {
        var file = await GetAuthorizedFileAsync(fileId, ct);
        return new FileResponseDto(file.Id, file.FileName, file.ContentType, file.SizeBytes, file.CreatedAtUtc, file.OwnerId);
    }

    public async Task<FileDownloadResult> OpenDownloadAsync(uint fileId, CancellationToken ct)
    {
        var file = await GetAuthorizedFileAsync(fileId, ct);
        string fullPath = ResolveSafePath(file.StoragePath);

        if (!File.Exists(fullPath))
        {
            logger.LogWarning("Physical file missing on disk for StoredFile {FileId} at {StoragePath}", file.Id, file.StoragePath);
            throw ServiceException.NotFound(Resources.ErrorStoredFileNotFound);
        }

        FileStream stream = new(
            fullPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            StreamBufferSize,
            FileOptions.Asynchronous | FileOptions.SequentialScan);

        return new FileDownloadResult(stream, file.ContentType, file.FileName);
    }

    public async Task DeleteAsync(uint fileId, CancellationToken ct)
    {
        var file = await db.StoredFiles.AsNoTracking()
                       .Where(candidate => candidate.Id == fileId && candidate.DeletedAtUtc == null)
                       .Select(candidate => new {
                           candidate.Id,
                           candidate.OwnerId,
                           candidate.StoragePath,
                           IsAdmin = db.Users.Any(user => user.Id == currentUser.Id && user.Role == UserRole.Admin),
                           IsInUse = db.Lessons.Any(lesson => lesson.VideoId == fileId || lesson.Attachments.Select(attachment => attachment.Id).Contains(fileId))
                                     || db.Questions.Any(question => question.ImageId == fileId)
                                     || db.AnswerOptions.Any(option => option.ImageId == fileId)
                       })
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorStoredFileNotFound);

        if (file.OwnerId != currentUser.Id && !file.IsAdmin)
            throw ServiceException.Forbidden("You do not have permission to delete this file.");

        if (file.IsInUse)
            throw ServiceException.Conflict("Cannot delete a file that is currently attached to a lesson, question, or answer option.");

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        int updated = await db.StoredFiles
            .Where(candidate => candidate.Id == fileId && candidate.DeletedAtUtc == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(candidate => candidate.DeletedAtUtc, nowUtc), ct);

        if (updated == 0)
            throw ServiceException.NotFound(Resources.ErrorStoredFileNotFound);

        TryDeletePhysicalFile(ResolveSafePath(file.StoragePath));
        logger.LogInformation("User {UserId} deleted file {FileId}", currentUser.Id, fileId);
    }

    private async Task<AuthorizedFileProjection> GetAuthorizedFileAsync(uint fileId, CancellationToken ct)
    {
        var file = await db.StoredFiles.AsNoTracking()
                       .Where(candidate => candidate.Id == fileId && candidate.DeletedAtUtc == null)
                       .Select(candidate => new AuthorizedFileProjection(
                           candidate.Id,
                           candidate.StoragePath,
                           candidate.FileName,
                           candidate.ContentType,
                           candidate.SizeBytes,
                           candidate.CreatedAtUtc,
                           candidate.OwnerId,
                           candidate.OwnerId == currentUser.Id
                           || db.Users.Any(user => user.Id == currentUser.Id && user.Role == UserRole.Admin)
                           || db.Lessons.Any(lesson =>
                               (lesson.VideoId == fileId || lesson.Attachments.Select(attachment => attachment.Id).Contains(fileId))
                               && (lesson.Section.Course.Instructors.Select(instructor => instructor.Id).Contains(currentUser.Id)
                                   || db.Enrollments.Any(enrollment => enrollment.StudentId == currentUser.Id && enrollment.CourseId == lesson.Section.CourseId)))
                           || db.Questions.Any(question =>
                               question.ImageId == fileId
                               && (question.Quiz.Section.Course.Instructors.Select(instructor => instructor.Id).Contains(currentUser.Id)
                                   || db.Enrollments.Any(enrollment => enrollment.StudentId == currentUser.Id && enrollment.CourseId == question.Quiz.Section.CourseId)))
                           || db.AnswerOptions.Any(option =>
                               option.ImageId == fileId
                               && (option.Question.Quiz.Section.Course.Instructors.Select(instructor => instructor.Id).Contains(currentUser.Id)
                                   || db.Enrollments.Any(enrollment => enrollment.StudentId == currentUser.Id && enrollment.CourseId == option.Question.Quiz.Section.CourseId)))))
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorStoredFileNotFound);

        if (!file.CanAccess)
            throw ServiceException.Forbidden("You do not have permission to access this file.");

        return file;
    }

    private string ResolveSafePath(string relativePath)
    {
        string rootFullPath = Path.GetFullPath(storageOptions.Value.RootPath);
        string combinedFullPath = Path.GetFullPath(Path.Combine(rootFullPath, relativePath));
        string normalizedRoot = rootFullPath.EndsWith(Path.DirectorySeparatorChar)
            ? rootFullPath
            : rootFullPath + Path.DirectorySeparatorChar;

        if (!combinedFullPath.StartsWith(normalizedRoot, StringComparison.Ordinal))
            throw ServiceException.BadRequest("Invalid storage path.");

        return combinedFullPath;
    }

    private void TryDeletePhysicalFile(string fullPath)
    {
        try
        {
            if (File.Exists(fullPath))
                File.Delete(fullPath);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Failed to delete physical file at {FullPath}", fullPath);
        }
    }

    private static string NormalizeContentType(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType))
            return "application/octet-stream";

        string trimmed = contentType.Trim();
        int semicolonIndex = trimmed.IndexOf(';');
        if (semicolonIndex >= 0)
            trimmed = trimmed[..semicolonIndex].Trim();

        return trimmed.Length <= MaxContentTypeLength ? trimmed : trimmed[..MaxContentTypeLength];
    }

    private static string SanitizeFileName(string? fileName)
    {
        string baseName = Path.GetFileName(fileName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(baseName))
            return "file";

        if (baseName.Length <= MaxFileNameLength)
            return baseName;

        string extension = Path.GetExtension(baseName);
        if (extension.Length >= MaxFileNameLength)
            return baseName[..MaxFileNameLength];

        string nameWithoutExt = Path.GetFileNameWithoutExtension(baseName);
        int allowedStemLength = MaxFileNameLength - extension.Length;
        return nameWithoutExt[..allowedStemLength] + extension;
    }

    private sealed record AuthorizedFileProjection(
        uint Id,
        string StoragePath,
        string FileName,
        string ContentType,
        long SizeBytes,
        DateTime CreatedAtUtc,
        uint OwnerId,
        bool CanAccess);
}