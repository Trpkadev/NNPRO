using Backend.Configuration;
using Backend.IntegrationTests.Infrastructure;
using Backend.Models.Entities;
using Backend.Services.Collaborators;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Backend.IntegrationTests.Collaborators;

[Collection(IntegrationTestCollection.Name)]
public sealed class BackgroundServicesIntegrationTests(IntegrationTestFixture fixture) {
    [Fact]
    public async Task ExpiredQuizAttemptCleanupService_SweepsExpiredAttemptsInBatchesAndKeepsValidOnesOpen()
    {
        await fixture.ResetStateAsync();
        var start = new DateTimeOffset(2026, 9, 1, 10, 0, 0, TimeSpan.Zero);
        var fakeTime = new FakeTimeProvider(start);

        uint expired1Id, expired2Id, expired3Id, activeId, unlimitedId, submittedId;
        await using (var db = fixture.CreateDbContext(fakeTime))
        {
            var student = await TestDataFactory.AddUserAsync(db, role: UserRole.Student);
            var course = await TestDataFactory.AddCourseAsync(db);
            var section = await TestDataFactory.AddSectionAsync(db, course);
            var timedQuiz = await TestDataFactory.AddQuizAsync(db, section, title: "Timed", timeLimitSeconds: 60);
            var unlimitedQuiz = await TestDataFactory.AddQuizAsync(db, section, title: "Unlimited", timeLimitSeconds: null);

            var expired1 = new QuizAttempt { QuizId = timedQuiz.Id, AttempterId = student.Id, StartedAtUtc = start.UtcDateTime.AddSeconds(-120) };
            var expired2 = new QuizAttempt { QuizId = timedQuiz.Id, AttempterId = student.Id, StartedAtUtc = start.UtcDateTime.AddSeconds(-110) };
            var expired3 = new QuizAttempt { QuizId = timedQuiz.Id, AttempterId = student.Id, StartedAtUtc = start.UtcDateTime.AddSeconds(-100) };
            var active = new QuizAttempt { QuizId = timedQuiz.Id, AttempterId = student.Id, StartedAtUtc = start.UtcDateTime.AddSeconds(10) };
            var unlimited = new QuizAttempt { QuizId = unlimitedQuiz.Id, AttempterId = student.Id, StartedAtUtc = start.UtcDateTime.AddHours(-5) };
            var submitted = new QuizAttempt {
                QuizId = timedQuiz.Id,
                AttempterId = student.Id,
                StartedAtUtc = start.UtcDateTime.AddSeconds(-200),
                SubmittedAtUtc = start.UtcDateTime.AddSeconds(-150),
                ScorePercent = 90m,
                IsPassed = true
            };

            db.QuizAttempts.AddRange(expired1, expired2, expired3, active, unlimited, submitted);
            await db.SaveChangesAsync();

            expired1Id = expired1.Id;
            expired2Id = expired2.Id;
            expired3Id = expired3.Id;
            activeId = active.Id;
            unlimitedId = unlimited.Id;
            submittedId = submitted.Id;
        }

        var config = Options.Create(new Config {
            NetworkDelayToleranceSeconds = 5,
            QuizAttemptCleanupIntervalSeconds = 30,
            QuizAttemptCleanupBatchSize = 2 // forces 2 batches for 3 expired rows
        });

        using var service = new ExpiredQuizAttemptCleanupService(
            fixture.CreateDbContextFactory(fakeTime),
            config,
            fakeTime,
            NullLogger<ExpiredQuizAttemptCleanupService>.Instance);

        await service.StartAsync(CancellationToken.None);
        // Allow BackgroundService.ExecuteAsync to initialize PeriodicTimer on FakeTimeProvider
        await Task.Delay(100);

        // Advance past interval -> fires PeriodicTimer tick at start + 30s
        fakeTime.Advance(TimeSpan.FromSeconds(30));

        // Poll DB briefly until the background tick completes
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            await using var verifyDb = fixture.CreateDbContext(fakeTime);
            int remainingExpired = await verifyDb.QuizAttempts.CountAsync(a =>
                (a.Id == expired1Id || a.Id == expired2Id || a.Id == expired3Id) && a.SubmittedAtUtc == null);
            if (remainingExpired == 0)
                break;
            await Task.Delay(50);
        }

        await service.StopAsync(CancellationToken.None);

        await using var finalDb = fixture.CreateDbContext(fakeTime);
        var attempts = await finalDb.QuizAttempts.AsNoTracking().ToDictionaryAsync(a => a.Id);

        foreach (uint id in new[] { expired1Id, expired2Id, expired3Id })
        {
            attempts[id].SubmittedAtUtc.ShouldBe(start.UtcDateTime.AddSeconds(30));
            attempts[id].ScorePercent.ShouldBe(0m);
            attempts[id].IsPassed.ShouldBeFalse();
        }

        attempts[activeId].SubmittedAtUtc.ShouldBeNull();
        attempts[unlimitedId].SubmittedAtUtc.ShouldBeNull();
        attempts[submittedId].ScorePercent.ShouldBe(90m);
        attempts[submittedId].IsPassed.ShouldBeTrue();
    }

    [Fact]
    public async Task FileCleanupService_DeletesExpiredFilesSkipsRecentActiveAndPathTraversal()
    {
        await fixture.ResetStateAsync();
        var now = new DateTimeOffset(2026, 9, 1, 12, 0, 0, TimeSpan.Zero);
        var fakeTime = new FakeTimeProvider(now);

        string expiredDiskPath = Path.Combine(fixture.FileStorageRootPath, "expired1.txt");
        string recentDiskPath = Path.Combine(fixture.FileStorageRootPath, "recent.txt");
        string activeDiskPath = Path.Combine(fixture.FileStorageRootPath, "active.txt");
        await File.WriteAllTextAsync(expiredDiskPath, "delete me");
        await File.WriteAllTextAsync(recentDiskPath, "keep recent");
        await File.WriteAllTextAsync(activeDiskPath, "keep active");

        uint expiredWithDiskId, expiredMissingDiskId, recentDeletedId, activeId, traversalId;
        await using (var db = fixture.CreateDbContext(fakeTime))
        {
            var owner = await TestDataFactory.AddUserAsync(db);

            // Deleted 2 hours ago (past 3600s retention) with file on disk
            expiredWithDiskId = (await TestDataFactory.AddStoredFileAsync(
                db, owner.Id, "expired1.txt", storagePath: "expired1.txt",
                createdAtUtc: now.UtcDateTime.AddHours(-3), deletedAtUtc: now.UtcDateTime.AddHours(-2))).Id;

            // Deleted 2 hours ago, physical file already gone -> DB row should still be cleaned
            expiredMissingDiskId = (await TestDataFactory.AddStoredFileAsync(
                db, owner.Id, "missing.txt", storagePath: "missing.txt",
                createdAtUtc: now.UtcDateTime.AddHours(-3), deletedAtUtc: now.UtcDateTime.AddHours(-2))).Id;

            // Deleted only 10 minutes ago (within 3600s retention) -> keep
            recentDeletedId = (await TestDataFactory.AddStoredFileAsync(
                db, owner.Id, "recent.txt", storagePath: "recent.txt",
                createdAtUtc: now.UtcDateTime.AddHours(-1), deletedAtUtc: now.UtcDateTime.AddMinutes(-10))).Id;

            // Active file -> keep
            activeId = (await TestDataFactory.AddStoredFileAsync(
                db, owner.Id, "active.txt", storagePath: "active.txt",
                createdAtUtc: now.UtcDateTime.AddHours(-5), deletedAtUtc: null)).Id;

            // Path traversal attempt -> skipped, DB row left intact
            traversalId = (await TestDataFactory.AddStoredFileAsync(
                db, owner.Id, "escape.txt", storagePath: "../escape.txt",
                createdAtUtc: now.UtcDateTime.AddHours(-3), deletedAtUtc: now.UtcDateTime.AddHours(-2))).Id;
        }

        var config = Options.Create(new Config { FileCleanupIntervalSeconds = 600 });
        var storageOptions = Options.Create(new FileStorageOptions {
            RootPath = fixture.FileStorageRootPath,
            DeletedFileRetentionSeconds = 3600,
            FileCleanupBatchSize = 2 // exercises keyset pagination across multiple batches
        });

        using var service = new FileCleanupService(
            fixture.CreateDbContextFactory(fakeTime),
            config,
            storageOptions,
            fakeTime,
            NullLogger<FileCleanupService>.Instance);

        await service.StartAsync(CancellationToken.None);
        // Allow BackgroundService.ExecuteAsync to initialize PeriodicTimer on FakeTimeProvider
        await Task.Delay(100);
        fakeTime.Advance(TimeSpan.FromSeconds(600));

        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            await using var verifyDb = fixture.CreateDbContext(fakeTime);
            bool stillPresent = await verifyDb.StoredFiles.IgnoreQueryFilters()
                .AnyAsync(f => f.Id == expiredWithDiskId || f.Id == expiredMissingDiskId);
            if (!stillPresent)
                break;
            await Task.Delay(50);
        }

        await service.StopAsync(CancellationToken.None);

        File.Exists(expiredDiskPath).ShouldBeFalse();
        File.Exists(recentDiskPath).ShouldBeTrue();
        File.Exists(activeDiskPath).ShouldBeTrue();

        await using var finalDb = fixture.CreateDbContext(fakeTime);
        var remainingIds = await finalDb.StoredFiles.IgnoreQueryFilters().Select(f => f.Id).ToListAsync();
        remainingIds.ShouldNotContain(expiredWithDiskId);
        remainingIds.ShouldNotContain(expiredMissingDiskId);
        remainingIds.ShouldContain(recentDeletedId);
        remainingIds.ShouldContain(activeId);
        remainingIds.ShouldContain(traversalId);
    }
}
