using System.Data.Common;
using Backend.Exceptions;
using Backend.Extensions;
using Backend.IntegrationTests.Infrastructure;
using Backend.Models.DTOs.Request;
using Backend.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Backend.IntegrationTests.Persistence;

[Collection(IntegrationTestCollection.Name)]
public sealed class AppDbContextAndPaginationTests(IntegrationTestFixture fixture) {
    [Fact]
    public async Task SaveChangesAndSaveChangesAsync_AppliesAuditTimestampsAndValidatesEntities()
    {
        await fixture.ResetStateAsync();
        var fixedNow = new DateTimeOffset(2026, 7, 1, 8, 30, 0, TimeSpan.Zero);
        var fakeTime = new FakeTimeProvider(fixedNow);

        await using var db = fixture.CreateDbContext(fakeTime);
        var owner = await TestDataFactory.AddUserAsync(db);

        // Async SaveChanges fills CreatedAtUtc when default
        var fileAsync = new StoredFile {
            OwnerId = owner.Id,
            FileName = "async.txt",
            StoragePath = "async.txt",
            ContentType = "text/plain",
            SizeBytes = 10
        };
        db.StoredFiles.Add(fileAsync);
        await db.SaveChangesAsync();
        fileAsync.CreatedAtUtc.ShouldBe(fixedNow.UtcDateTime);

        // Sync SaveChanges preserves explicit CreatedAtUtc
        var explicitCreated = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var fileSync = new StoredFile {
            OwnerId = owner.Id,
            FileName = "sync.txt",
            StoragePath = "sync.txt",
            ContentType = "text/plain",
            SizeBytes = 20,
            CreatedAtUtc = explicitCreated
        };
        db.StoredFiles.Add(fileSync);
        db.SaveChanges();
        fileSync.CreatedAtUtc.ShouldBe(explicitCreated);

        // ValidateEntities skips pending FK when principal & dependent are added together
        var course = new Course { Title = "Graph Course", Description = "Desc" };
        var section = new Section { Title = "Sec 1", Order = 1, Course = course };
        var lesson = new Lesson { Title = "Les 1", Content = "Content", Order = 1, Section = section };
        db.Lessons.Add(lesson);
        await db.SaveChangesAsync();
        lesson.Id.ShouldBeGreaterThan(0u);

        // ValidateEntities throws ServiceException.BadRequest on invalid entity
        db.Courses.Add(new Course { Title = "Bad", Description = "Desc", AccessKey = "   " });
        var ex = await Should.ThrowAsync<ServiceException>(() => db.SaveChangesAsync());
        ex.StatusCode.ShouldBe(400);
    }

    [Fact]
    public async Task StoredFileQueryFilter_UniqueIndexes_And_DeleteBehaviors_WorkInMariaDb()
    {
        await fixture.ResetStateAsync();
        await using var db = fixture.CreateDbContext();

        var user = await TestDataFactory.AddUserAsync(db, username: "unique_user", email: "unique@test.local");
        var activeFile = await TestDataFactory.AddStoredFileAsync(db, user.Id, fileName: "active.txt");
        var deletedFile = await TestDataFactory.AddStoredFileAsync(db, user.Id, fileName: "deleted.txt", deletedAtUtc: DateTime.UtcNow);

        // Global query filter hides soft-deleted StoredFiles unless IgnoreQueryFilters() is used
        (await db.StoredFiles.Select(f => f.Id).ToListAsync()).ShouldBe([activeFile.Id]);
        (await db.StoredFiles.IgnoreQueryFilters().CountAsync()).ShouldBe(2);

        // Unique username index enforced by MariaDB
        db.Users.Add(new User { Username = "unique_user", Email = "other@test.local", PasswordHash = TestDataFactory.PlaceholderPasswordHash });
        await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync());
        db.ChangeTracker.Clear();

        // DeleteBehavior.Restrict prevents deleting Question referenced by AttempterAnswer
        var course = await TestDataFactory.AddCourseAsync(db);
        var section = await TestDataFactory.AddSectionAsync(db, course);
        var quiz = await TestDataFactory.AddQuizAsync(db, section);
        var question = await TestDataFactory.AddQuestionWithOptionsAsync(db, quiz);
        var attempt = new QuizAttempt { QuizId = quiz.Id, AttempterId = user.Id, StartedAtUtc = DateTime.UtcNow };
        db.QuizAttempts.Add(attempt);
        await db.SaveChangesAsync();

        db.AttempterAnswers.Add(new AttempterAnswer { QuizAttemptId = attempt.Id, QuestionId = question.Id, SelectedOptionIds = [] });
        await db.SaveChangesAsync();

        await Should.ThrowAsync<DbException>(() =>
            db.Questions.Where(q => q.Id == question.Id).ExecuteDeleteAsync());
    }

    [Fact]
    public async Task QueryableExtensions_ToPagedResultAsync_HandlesPagingOverflowAndUnpagedLimits()
    {
        await fixture.ResetStateAsync();
        await using var db = fixture.CreateDbContext();

        for (int i = 1; i <= 5; i++)
            await TestDataFactory.AddCourseAsync(db, title: $"Course {i}");

        // Paged query
        var (page2, meta2) = await db.Courses.AsNoTracking()
            .OrderBy(c => c.Id)
            .ToPagedResultAsync(new RequestQuery { Page = 2, PageSize = 2 }, maxItemsWithoutPagination: 3);
        page2.Length.ShouldBe(2);
        meta2.TotalItems.ShouldBe(5);
        meta2.TotalPages.ShouldBe(3);
        meta2.HasNextPage.ShouldBeTrue();
        meta2.HasPreviousPage.ShouldBeTrue();

        // Page beyond totalPages returns empty array without error
        var (emptyPage, emptyMeta) = await db.Courses.AsNoTracking()
            .OrderBy(c => c.Id)
            .ToPagedResultAsync(new RequestQuery { Page = 10, PageSize = 2 }, maxItemsWithoutPagination: 3);
        emptyPage.ShouldBeEmpty();
        emptyMeta.TotalItems.ShouldBe(5);

        // Unpaged within limit succeeds
        var (all, allMeta) = await db.Courses.AsNoTracking()
            .OrderBy(c => c.Id)
            .ToPagedResultAsync(new RequestQuery(), maxItemsWithoutPagination: 5);
        all.Length.ShouldBe(5);
        allMeta.Page.ShouldBe(1);
        allMeta.PageSize.ShouldBe(5);

        // Unpaged exceeding limit throws PaginationNeededException
        await Should.ThrowAsync<PaginationNeededException>(() =>
            db.Courses.AsNoTracking().ToPagedResultAsync(new RequestQuery(), maxItemsWithoutPagination: 4));
    }
}
