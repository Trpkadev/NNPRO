using System.Text;
using Backend.Exceptions;
using Backend.IntegrationTests.Infrastructure;
using Backend.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Backend.IntegrationTests.UseCases;

[Collection(IntegrationTestCollection.Name)]
public sealed class FileServiceTests(IntegrationTestFixture fixture) {
    private static readonly byte[] ValidPng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];
    private static readonly byte[] ValidJpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01];
    private static readonly byte[] ValidGif = "GIF89a000000"u8.ToArray();
    private static readonly byte[] ValidWebp = "RIFF0000WEBP"u8.ToArray();
    private static readonly byte[] ValidPdf = "%PDF-1.7\n1 0"u8.ToArray();
    private static readonly byte[] ValidMp4 = [0x00, 0x00, 0x00, 0x18, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'m', (byte)'p', (byte)'4', (byte)'2'];
    private static readonly byte[] ValidWebm = [0x1A, 0x45, 0xDF, 0xA3, 0x9F, 0x42, 0x86, 0x81, 0x01, 0x42, 0xF7, 0x81];
    private static readonly byte[] ValidZip = [0x50, 0x4B, 0x03, 0x04, 0x14, 0x00, 0x00, 0x00, 0x08, 0x00, 0x00, 0x00];

    [Fact]
    public async Task UploadAsync_ValidatesAllSupportedFormatsMagicBytesSizeLimitsAndCleansUpOnFailure()
    {
        await fixture.ResetStateAsync();
        await using var db = fixture.CreateDbContext();
        var instructor = await TestDataFactory.AddUserAsync(db, role: UserRole.Instructor);

        var bundle = new UseCaseBundle(fixture, db, instructor.Id, maxFileSizeBytes: 64);

        // Supported formats succeed
        (string Name, string Mime, byte[] Data)[] validSamples = [
            ("a.png", "image/png", ValidPng),
            ("a.jpg", "image/jpeg", ValidJpeg),
            ("a.gif", "image/gif", ValidGif),
            ("a.webp", "image/webp", ValidWebp),
            ("a.pdf", "application/pdf", ValidPdf),
            ("a.mp4", "video/mp4", ValidMp4),
            ("a.webm", "video/webm", ValidWebm),
            ("a.zip", "application/zip", ValidZip),
            ("a.txt", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Hello plain text!"))
        ];

        foreach (var sample in validSamples)
        {
            using var ms = new MemoryStream(sample.Data);
            uint id = await bundle.FileService.UploadAsync(ms, sample.Name, sample.Mime, sample.Data.Length, CancellationToken.None);
            id.ShouldBeGreaterThan(0u);
        }

        // Empty / declared oversize / actual stream oversize -> 400
        (await Should.ThrowAsync<ServiceException>(() => bundle.FileService.UploadAsync(new MemoryStream(), "a.txt", "text/plain", 0, CancellationToken.None))).StatusCode.ShouldBe(400);
        (await Should.ThrowAsync<ServiceException>(() => bundle.FileService.UploadAsync(new MemoryStream(ValidPng), "a.png", "image/png", 65, CancellationToken.None))).StatusCode.ShouldBe(400);

        byte[] oversizedStream = [.. ValidPng, .. new byte[100]];
        (await Should.ThrowAsync<ServiceException>(() => bundle.FileService.UploadAsync(new MemoryStream(oversizedStream), "big.png", "image/png", 12, CancellationToken.None))).StatusCode.ShouldBe(400);

        // Spoofed extension / wrong magic bytes / NUL in text/plain / UTF-32 BOM in text/plain -> 400
        (await Should.ThrowAsync<ServiceException>(() => bundle.FileService.UploadAsync(new MemoryStream(Encoding.UTF8.GetBytes("not a png!!")), "fake.png", "image/png", 11, CancellationToken.None))).StatusCode.ShouldBe(400);
        (await Should.ThrowAsync<ServiceException>(() => bundle.FileService.UploadAsync(new MemoryStream(ValidPng), "evil.exe", "image/png", ValidPng.Length, CancellationToken.None))).StatusCode.ShouldBe(400);
        (await Should.ThrowAsync<ServiceException>(() => bundle.FileService.UploadAsync(new MemoryStream([0x41, 0x00, 0x42]), "nul.txt", "text/plain", 3, CancellationToken.None))).StatusCode.ShouldBe(400);
        (await Should.ThrowAsync<ServiceException>(() => bundle.FileService.UploadAsync(new MemoryStream([0x00, 0x00, 0xFE, 0xFF, 0x41]), "bom.txt", "text/plain", 5, CancellationToken.None))).StatusCode.ShouldBe(400);

        // Non-existent uploader -> 404 AND physical file cleaned up from disk
        int filesBefore = Directory.GetFiles(fixture.FileStorageRootPath).Length;
        var ghostBundle = new UseCaseBundle(fixture, db, currentUserId: 999999, maxFileSizeBytes: 64);
        (await Should.ThrowAsync<ServiceException>(() => ghostBundle.FileService.UploadAsync(new MemoryStream(ValidPng), "ghost.png", "image/png", ValidPng.Length, CancellationToken.None))).StatusCode.ShouldBe(404);
        Directory.GetFiles(fixture.FileStorageRootPath).Length.ShouldBe(filesBefore);
    }

    [Fact]
    public async Task AuthorizationDownloadAndDelete_EnforcesCourseQuizAttemptAccessAndReferenceLocks()
    {
        await fixture.ResetStateAsync();
        var now = new DateTimeOffset(2026, 10, 5, 10, 0, 0, TimeSpan.Zero);
        var fakeTime = new FakeTimeProvider(now);

        await using var db = fixture.CreateDbContext(fakeTime);
        var admin = await TestDataFactory.AddUserAsync(db, role: UserRole.Admin);
        var instructor = await TestDataFactory.AddUserAsync(db, role: UserRole.Instructor);
        var student = await TestDataFactory.AddUserAsync(db, role: UserRole.Student);
        var outsider = await TestDataFactory.AddUserAsync(db, role: UserRole.Student);

        var course = await TestDataFactory.AddCourseAsync(db, instructors: [instructor]);
        await TestDataFactory.AddEnrollmentAsync(db, student, course, now.UtcDateTime);
        var section = await TestDataFactory.AddSectionAsync(db, course);
        var quiz = await TestDataFactory.AddQuizAsync(db, section);

        var instBundle = new UseCaseBundle(fixture, db, instructor.Id, fakeTime);
        var studBundle = new UseCaseBundle(fixture, db, student.Id, fakeTime);
        var outsiderBundle = new UseCaseBundle(fixture, db, outsider.Id, fakeTime);
        var adminBundle = new UseCaseBundle(fixture, db, admin.Id, fakeTime);

        uint lessonPdfId = await instBundle.FileService.UploadAsync(new MemoryStream(ValidPdf), "handout.pdf", "application/pdf", ValidPdf.Length, CancellationToken.None);
        uint quizImgId = await instBundle.FileService.UploadAsync(new MemoryStream(ValidPng), "diagram.png", "image/png", ValidPng.Length, CancellationToken.None);
        uint orphanId = await instBundle.FileService.UploadAsync(new MemoryStream(ValidJpeg), "unused.jpg", "image/jpeg", ValidJpeg.Length, CancellationToken.None);

        // Attach lessonPdf to a lesson, quizImg to a question
        var lesson = await TestDataFactory.AddLessonAsync(db, section);
        var pdfEntity = await db.StoredFiles.SingleAsync(f => f.Id == lessonPdfId);
        lesson.Attachments.Add(pdfEntity);
        await db.SaveChangesAsync();

        var q = new Question { QuizId = quiz.Id, Text = "See diagram", Type = QuestionType.SingleChoice, Points = 5, ImageId = quizImgId };
        db.Questions.Add(q);
        await db.SaveChangesAsync();

        // Owner & Admin can read & download; enrolled student can read/download lesson attachment; outsider gets 403
        (await instBundle.FileService.GetByIdAsync(lessonPdfId, CancellationToken.None)).FileName.ShouldBe("handout.pdf");
        (await adminBundle.FileService.GetByIdAsync(orphanId, CancellationToken.None)).FileName.ShouldBe("unused.jpg");

        var download = await studBundle.FileService.OpenDownloadAsync(lessonPdfId, CancellationToken.None);
        await using (download.Stream)
        {
            download.ContentType.ShouldBe("application/pdf");
            byte[] read = new byte[ValidPdf.Length];
            await download.Stream.ReadExactlyAsync(read);
            read.ShouldBe(ValidPdf);
        }

        (await Should.ThrowAsync<ServiceException>(() => outsiderBundle.FileService.GetByIdAsync(lessonPdfId, CancellationToken.None))).StatusCode.ShouldBe(403);

        // Enrolled student CANNOT access quiz question image BEFORE having a QuizAttempt -> 403
        (await Should.ThrowAsync<ServiceException>(() => studBundle.FileService.GetByIdAsync(quizImgId, CancellationToken.None))).StatusCode.ShouldBe(403);

        // Once student has a QuizAttempt for that quiz -> access granted!
        db.QuizAttempts.Add(new QuizAttempt { QuizId = quiz.Id, AttempterId = student.Id, StartedAtUtc = now.UtcDateTime });
        await db.SaveChangesAsync();
        (await studBundle.FileService.GetByIdAsync(quizImgId, CancellationToken.None)).Id.ShouldBe(quizImgId);

        // Delete: non-owner non-admin -> 403; referenced file -> 409; unreferenced file -> soft-deleted
        (await Should.ThrowAsync<ServiceException>(() => studBundle.FileService.DeleteAsync(orphanId, CancellationToken.None))).StatusCode.ShouldBe(403);
        (await Should.ThrowAsync<ServiceException>(() => instBundle.FileService.DeleteAsync(lessonPdfId, CancellationToken.None))).StatusCode.ShouldBe(409);
        (await Should.ThrowAsync<ServiceException>(() => instBundle.FileService.DeleteAsync(quizImgId, CancellationToken.None))).StatusCode.ShouldBe(409);

        await instBundle.FileService.DeleteAsync(orphanId, CancellationToken.None);
        var deletedRow = await db.StoredFiles.IgnoreQueryFilters().AsNoTracking().SingleAsync(f => f.Id == orphanId);
        deletedRow.DeletedAtUtc.ShouldBe(now.UtcDateTime);

        // Already soft-deleted -> 404
        (await Should.ThrowAsync<ServiceException>(() => instBundle.FileService.GetByIdAsync(orphanId, CancellationToken.None))).StatusCode.ShouldBe(404);
    }
}
