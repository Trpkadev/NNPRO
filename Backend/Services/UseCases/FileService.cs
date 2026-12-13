using System.Data;
using System.Text;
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

public sealed class FileService(AppDbContext db, ICurrentUser currentUser, IOptions<FileStorageOptions> storageOptions, TimeProvider timeProvider, ILogger<FileService> logger) : IFileService {

    private static readonly Dictionary<string, SupportedFileFormat> SupportedFormats = new(StringComparer.OrdinalIgnoreCase) {
        ["image/jpeg"] = new SupportedFileFormat(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg" }, h => h.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF])),
        ["image/png"] = new SupportedFileFormat(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".png" }, h => h.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])),
        ["image/gif"] = new SupportedFileFormat(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".gif" }, h => h.StartsWith("GIF87a"u8) || h.StartsWith("GIF89a"u8)),
        ["image/webp"] = new SupportedFileFormat(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".webp" }, h => h.Length >= 12 && h.StartsWith("RIFF"u8) && h[8..12].SequenceEqual("WEBP"u8)),
        ["application/pdf"] = new SupportedFileFormat(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".pdf" }, h => h.StartsWith("%PDF-"u8)),
        ["video/mp4"] = new SupportedFileFormat(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".mp4" }, h => h.Length >= 8 && h[4..8].SequenceEqual("ftyp"u8)),
        ["video/webm"] = new SupportedFileFormat(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".webm" }, h => h.StartsWith((ReadOnlySpan<byte>)[0x1A, 0x45, 0xDF, 0xA3])),
        ["application/zip"] = new SupportedFileFormat(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".zip" }, h => h.StartsWith((ReadOnlySpan<byte>)[0x50, 0x4B, 0x03, 0x04]) || h.StartsWith((ReadOnlySpan<byte>)[0x50, 0x4B, 0x05, 0x06])),
        ["text/plain"] = new SupportedFileFormat(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".txt" }, IsValidPlainTextHeader)
    };

    public async Task<uint> UploadAsync(Stream content, string fileName, string contentType, long sizeBytes, CancellationToken ct)
    {
        if (sizeBytes <= 0)
            throw ServiceException.BadRequest(Resources.ErrorStoredFileEmpty);

        var options = storageOptions.Value;
        if (sizeBytes > options.MaxFileSizeBytes)
            throw ServiceException.BadRequest(Resources.ErrorStoredFileTooLarge);

        string safeOriginalName = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(safeOriginalName)
            || safeOriginalName.Length > StoredFile.MaxFileNameLength
            || safeOriginalName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw ServiceException.BadRequest(Resources.ErrorStoredFileInvalidType);

        string extension = Path.GetExtension(safeOriginalName);
        string normalizedContentType = NormalizeContentType(contentType);

        if (string.IsNullOrWhiteSpace(extension)
            || !SupportedFormats.TryGetValue(normalizedContentType, out var format)
            || !format.Extensions.Contains(extension))
            throw ServiceException.BadRequest(Resources.ErrorStoredFileInvalidType);

        byte[] headerBuffer = new byte[12];
        int headerBytesRead = await content.ReadAtLeastAsync(headerBuffer, headerBuffer.Length, false, ct);
        if (headerBytesRead == 0)
            throw ServiceException.BadRequest(Resources.ErrorStoredFileEmpty);

        if (!format.IsValidHeader(headerBuffer.AsSpan(0, headerBytesRead)))
            throw ServiceException.BadRequest(Resources.ErrorStoredFileInvalidType);

        long preCheckTotalUsedBytes = await db.StoredFiles.IgnoreQueryFilters()
                                          .SumAsync(f => (long?)f.SizeBytes, ct)
                                      ?? 0L;
        long remainingTotalQuota = options.MaxTotalStorageBytes - preCheckTotalUsedBytes;
        if (sizeBytes > remainingTotalQuota)
            throw ServiceException.InsufficientStorage(Resources.GlobalFileStorageQuotaExceeded);

        long preCheckUserUsedBytes = await db.StoredFiles.IgnoreQueryFilters()
                                         .Where(f => f.OwnerId == currentUser.Id)
                                         .SumAsync(f => (long?)f.SizeBytes, ct)
                                     ?? 0L;
        long remainingUserQuota = options.MaxUserStorageBytes - preCheckUserUsedBytes;
        if (sizeBytes > remainingUserQuota)
            throw ServiceException.InsufficientStorage(Resources.UserFileStorageQuotaExceeded);

        string rootPath = Path.GetFullPath(options.RootPath);
        Directory.CreateDirectory(rootPath);

        string storageFileName = $"{Guid.NewGuid():N}{extension.ToLowerInvariant()}";
        string fullPath = Path.Combine(rootPath, storageFileName);

        long actualSizeBytes;
        try
        {
            actualSizeBytes = await WriteWithLimitAsync(
                content,
                headerBuffer.AsMemory(0, headerBytesRead),
                fullPath,
                options.MaxFileSizeBytes,
                remainingTotalQuota,
                remainingUserQuota,
                ct);

            if (actualSizeBytes == 0
                || string.Equals(normalizedContentType, "text/plain", StringComparison.OrdinalIgnoreCase)
                && !await IsValidPlainTextFileAsync(fullPath, headerBuffer.AsMemory(0, headerBytesRead), ct))
                throw ServiceException.BadRequest(Resources.ErrorStoredFileInvalidType);
        }
        catch
        {
            TryDeletePhysicalFile(fullPath, 0);
            throw;
        }

        const string quotaLockName = "Elearning_file_storage_quota";

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        int? lockAcquired = await db.Database.SqlQuery<int?>($"SELECT GET_LOCK({quotaLockName}, 10) AS `Value`")
            .SingleAsync(ct);

        if (lockAcquired != 1)
        {
            TryDeletePhysicalFile(fullPath, 0);
            throw ServiceException.ServiceUnavailable(Resources.ErrorFileStorageBusy);
        }

        try
        {
            long totalUsedBytes = await db.StoredFiles.IgnoreQueryFilters()
                                      .SumAsync(f => (long?)f.SizeBytes, ct)
                                  ?? 0L;
            if (actualSizeBytes > options.MaxTotalStorageBytes - totalUsedBytes)
                throw ServiceException.InsufficientStorage(Resources.GlobalFileStorageQuotaExceeded);

            long userUsedBytes = await db.StoredFiles.IgnoreQueryFilters()
                                     .Where(f => f.OwnerId == currentUser.Id)
                                     .SumAsync(f => (long?)f.SizeBytes, ct)
                                 ?? 0L;
            if (actualSizeBytes > options.MaxUserStorageBytes - userUsedBytes)
                throw ServiceException.InsufficientStorage(Resources.UserFileStorageQuotaExceeded);

            StoredFile storedFile = new() {
                FileName = safeOriginalName,
                StoragePath = storageFileName,
                ContentType = normalizedContentType,
                SizeBytes = actualSizeBytes,
                CreatedAtUtc = timeProvider.GetUtcNow().UtcDateTime,
                OwnerId = currentUser.Id
            };

            db.StoredFiles.Add(storedFile);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            logger.StoredFileUploaded(currentUser.Id, storedFile.Id, storedFile.SizeBytes);
            return storedFile.Id;
        }
        catch
        {
            TryDeletePhysicalFile(fullPath, 0);
            throw;
        }
        finally
        {
            try
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT RELEASE_LOCK({quotaLockName})", CancellationToken.None);
            }
            catch
            {
                await db.Database.CloseConnectionAsync();
            }
        }
    }

    public async Task<FileResponseDto> GetByIdAsync(uint fileId, CancellationToken ct)
    {
        var file = await GetAuthorizedFileAsync(fileId, ct);
        return new FileResponseDto {
            Id = file.Id,
            FileName = file.FileName,
            ContentType = file.ContentType,
            SizeBytes = file.SizeBytes,
            CreatedAtUtc = file.CreatedAtUtc,
            OwnerId = file.OwnerId ?? 0
        };
    }

    public async Task<FileDownloadResult> OpenDownloadAsync(uint fileId, CancellationToken ct)
    {
        var file = await GetAuthorizedFileAsync(fileId, ct);

        string fullPath = ResolveSafePath(storageOptions.Value.RootPath, file.StoragePath);
        if (!File.Exists(fullPath))
            throw ServiceException.NotFound(Resources.ErrorStoredFileNotFound);

        FileStream stream = new(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 81920, true);
        return new FileDownloadResult(stream, file.ContentType, file.FileName);
    }

    public async Task DeleteAsync(uint fileId, CancellationToken ct)
    {
        var file = await db.StoredFiles.AsNoTracking()
                       .Where(candidate => candidate.Id == fileId && candidate.DeletedAtUtc == null)
                       .Select(candidate => new {
                           candidate.Id,
                           candidate.OwnerId
                       })
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorStoredFileNotFound);

        if (file.OwnerId != currentUser.Id)
        {
            bool isAdmin = await db.Users.AsNoTracking()
                .AnyAsync(user => user.Id == currentUser.Id && user.Role == UserRole.Admin, ct);

            if (!isAdmin)
                throw ServiceException.Forbidden(Resources.ErrorStoredFileForbidden);
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        bool lockedActiveFile = await db.StoredFiles.FromSqlInterpolated($"SELECT * FROM StoredFiles WHERE Id = {fileId} AND DeletedAtUtc IS NULL FOR UPDATE")
            .AsNoTracking()
            .AnyAsync(ct);

        if (!lockedActiveFile)
        {
            await transaction.RollbackAsync(ct);
            throw ServiceException.NotFound(Resources.ErrorStoredFileNotFound);
        }

        int updated = await db.StoredFiles.Where(candidate => candidate.Id == fileId
                                                              && candidate.DeletedAtUtc == null
                                                              && !db.Lessons.Any(lesson => lesson.VideoId == fileId || lesson.Attachments.Any(attachment => attachment.Id == fileId))
                                                              && !db.Questions.Any(question => question.ImageId == fileId)
                                                              && !db.AnswerOptions.Any(option => option.ImageId == fileId))
            .ExecuteUpdateAsync(setters => setters.SetProperty(candidate => candidate.DeletedAtUtc, nowUtc), ct);

        if (updated == 0)
        {
            await transaction.RollbackAsync(ct);
            throw ServiceException.Conflict(Resources.ErrorStoredFileInUse);
        }

        await transaction.CommitAsync(ct);

        logger.StoredFileDeleted(currentUser.Id, fileId);
    }

    private async static Task<long> WriteWithLimitAsync(
        Stream source,
        ReadOnlyMemory<byte> initialChunk,
        string fullPath,
        long maxFileBytes,
        long remainingTotalQuota,
        long remainingUserQuota,
        CancellationToken ct)
    {
        await using FileStream targetStream = new(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
        await targetStream.WriteAsync(initialChunk, ct);
        long totalWritten = initialChunk.Length;

        ValidateWriteLimits(totalWritten, maxFileBytes, remainingTotalQuota, remainingUserQuota);

        byte[] buffer = new byte[81920];
        int bytesRead;
        while ((bytesRead = await source.ReadAsync(buffer, ct)) > 0)
        {
            totalWritten += bytesRead;
            ValidateWriteLimits(totalWritten, maxFileBytes, remainingTotalQuota, remainingUserQuota);

            await targetStream.WriteAsync(buffer.AsMemory(0, bytesRead), ct);
        }

        return totalWritten;
    }

    private static void ValidateWriteLimits(long totalWritten, long maxFileBytes, long remainingTotalQuota, long remainingUserQuota)
    {
        if (totalWritten > maxFileBytes)
            throw ServiceException.BadRequest(Resources.ErrorStoredFileTooLarge);

        if (totalWritten > remainingTotalQuota)
            throw ServiceException.InsufficientStorage(Resources.GlobalFileStorageQuotaExceeded);

        if (totalWritten > remainingUserQuota)
            throw ServiceException.InsufficientStorage(Resources.UserFileStorageQuotaExceeded);
    }

    private async Task<AuthorizedFileRecord> GetAuthorizedFileAsync(uint fileId, CancellationToken ct)
    {
        uint userId = currentUser.Id;

        var result = await db.StoredFiles.AsNoTracking()
                         .Where(candidate => candidate.Id == fileId && candidate.DeletedAtUtc == null)
                         .Select(candidate => new {
                             File = new AuthorizedFileRecord(
                                 candidate.Id,
                                 candidate.FileName,
                                 candidate.StoragePath,
                                 candidate.ContentType,
                                 candidate.SizeBytes,
                                 candidate.CreatedAtUtc,
                                 candidate.OwnerId),
                             IsAuthorized = candidate.OwnerId == userId
                                            || db.Users.Any(user => user.Id == userId && user.Role == UserRole.Admin)
                                            || db.Lessons.Any(lesson =>
                                                (lesson.VideoId == fileId || lesson.Attachments.Any(attachment => attachment.Id == fileId))
                                                && (lesson.Section.Course.Instructors.Any(instructor => instructor.Id == userId)
                                                    || lesson.Section.Course.Enrollments.Any(enrollment => enrollment.StudentId == userId)))
                                            || db.Questions.Any(question =>
                                                question.ImageId == fileId
                                                && (question.Quiz.Section.Course.Instructors.Any(instructor => instructor.Id == userId)
                                                    || question.Quiz.Section.Course.Enrollments.Any(enrollment => enrollment.StudentId == userId)
                                                    && db.QuizAttempts.Any(attempt => attempt.QuizId == question.QuizId && attempt.AttempterId == userId)))
                                            || db.AnswerOptions.Any(option =>
                                                option.ImageId == fileId
                                                && (option.Question.Quiz.Section.Course.Instructors.Any(instructor => instructor.Id == userId)
                                                    || option.Question.Quiz.Section.Course.Enrollments.Any(enrollment => enrollment.StudentId == userId)
                                                    && db.QuizAttempts.Any(attempt => attempt.QuizId == option.Question.QuizId && attempt.AttempterId == userId)))
                         })
                         .FirstOrDefaultAsync(ct)
                     ?? throw ServiceException.NotFound(Resources.ErrorStoredFileNotFound);

        return !result.IsAuthorized ? throw ServiceException.Forbidden(Resources.ErrorStoredFileForbidden) : result.File;
    }

    private static bool IsValidPlainTextHeader(ReadOnlySpan<byte> header)
    {
        if (header.IsEmpty)
            return false;

        return header switch {
            [0xFF, 0xFE, 0x00, 0x00, ..] or [0x00, 0x00, 0xFE, 0xFF, ..] => false,
            [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..] or [0xEF, 0xBB, 0xBF, ..] => true,
            _ => !header.Contains((byte)0)
        };
    }

    private async static Task<bool> IsValidPlainTextFileAsync(string filePath, ReadOnlyMemory<byte> header, CancellationToken ct)
    {
        Encoding encoding = header.Span switch {
            [0xFF, 0xFE, ..] => new UnicodeEncoding(false, true, true),
            [0xFE, 0xFF, ..] => new UnicodeEncoding(true, true, true),
            [0xEF, 0xBB, 0xBF, ..] => new UTF8Encoding(true, true),
            _ => new UTF8Encoding(false, true)
        };

        try
        {
            await using FileStream stream = new(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
            using StreamReader reader = new(stream, encoding, false);

            char[] buffer = new char[4096];
            int charsRead;
            while ((charsRead = await reader.ReadAsync(buffer, ct)) > 0)
                for (int i = 0; i < charsRead; i++)
                {
                    char c = buffer[i];
                    if (char.IsControl(c) && c is not ('\r' or '\n' or '\t'))
                        return false;
                }

            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }

    private static string NormalizeContentType(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType))
            return string.Empty;

        int semicolonIndex = contentType.IndexOf(';');
        return (semicolonIndex >= 0 ? contentType[..semicolonIndex] : contentType).Trim();
    }

    private static string ResolveSafePath(string rootPath, string storagePath)
    {
        string normalizedRoot = Path.GetFullPath(rootPath);
        string rootPrefix = Path.EndsInDirectorySeparator(normalizedRoot) ? normalizedRoot : normalizedRoot + Path.DirectorySeparatorChar;
        string combinedPath = Path.GetFullPath(Path.Combine(normalizedRoot, storagePath));

        return !combinedPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)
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
            logger.StoredFilePhysicalDeleteFailedDetailed(ex, fileId, fullPath);
        }
    }

    private delegate bool HeaderValidator(ReadOnlySpan<byte> header);

    private sealed record SupportedFileFormat(HashSet<string> Extensions, HeaderValidator IsValidHeader);

    private sealed record AuthorizedFileRecord(
        uint Id,
        string FileName,
        string StoragePath,
        string ContentType,
        long SizeBytes,
        DateTime CreatedAtUtc,
        uint? OwnerId);
}