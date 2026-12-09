using Backend.Exceptions;
using Backend.IntegrationTests.Infrastructure;
using Backend.Models.DTOs.Request;
using Backend.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Backend.IntegrationTests.UseCases;

[Collection(IntegrationTestCollection.Name)]
public sealed class SectionAndLessonServiceTests(IntegrationTestFixture fixture) {
    [Fact]
    public async Task SectionService_HandlesCrudQueriesAndBlocksDeleteWhenStudentQuizAttemptsExist()
    {
        await fixture.ResetStateAsync();
        await using var db = fixture.CreateDbContext();

        var instructor = await TestDataFactory.AddUserAsync(db, role: UserRole.Instructor);
        var student = await TestDataFactory.AddUserAsync(db, role: UserRole.Student);
        var course = await TestDataFactory.AddCourseAsync(db, instructors: [instructor]);
        await TestDataFactory.AddEnrollmentAsync(db, student, course);

        var instBundle = new UseCaseBundle(fixture, db, instructor.Id);
        var studBundle = new UseCaseBundle(fixture, db, student.Id);

        uint sec1Id = await instBundle.SectionService.CreateAsync(new CreateSectionRequestDto("Intro", 1, course.Id), CancellationToken.None);
        uint sec2Id = await instBundle.SectionService.CreateAsync(new CreateSectionRequestDto("Advanced", 2, course.Id), CancellationToken.None);

        await instBundle.SectionService.UpdateAsync(sec1Id, new UpdateSectionRequestDto("Intro Updated", 1), CancellationToken.None);
        (await Should.ThrowAsync<ServiceException>(() => instBundle.SectionService.UpdateAsync(999999, new UpdateSectionRequestDto("X", 1), CancellationToken.None))).StatusCode.ShouldBe(404);

        var sec1 = await db.Sections.SingleAsync(s => s.Id == sec1Id);
        var l1 = await TestDataFactory.AddLessonAsync(db, sec1, "Lesson 1", order: 1);
        var l2 = await TestDataFactory.AddLessonAsync(db, sec1, "Lesson 2", order: 2);
        var quiz = await TestDataFactory.AddQuizAsync(db, sec1, "Quiz 1");

        db.StudentLessonProgresses.Add(new StudentLessonProgress { StudentId = student.Id, LessonId = l1.Id, IsCompleted = true, CompletedAtUtc = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var secDto = await studBundle.SectionService.GetByIdAsync(sec1Id, CancellationToken.None);
        secDto.Title.ShouldBe("Intro Updated");
        secDto.TotalLessons.ShouldBe(2u);
        secDto.CompletedLessons.ShouldBe(1u);

        var (lessonWrapper, _) = await studBundle.SectionService.GetLessonsAsync(sec1Id, new RequestQuery { Page = 1, PageSize = 10 }, CancellationToken.None);
        lessonWrapper.Lessons.Length.ShouldBe(2);
        lessonWrapper.CompletedLessons.ShouldBe(1u);

        var (quizzes, _) = await studBundle.SectionService.GetQuizzesAsync(sec1Id, new RequestQuery { Page = 1, PageSize = 10 }, CancellationToken.None);
        quizzes.ShouldHaveSingleItem().Id.ShouldBe(quiz.Id);

        // Delete blocked if student attempt exists (409), allowed on empty section
        db.QuizAttempts.Add(new QuizAttempt { QuizId = quiz.Id, AttempterId = student.Id, StartedAtUtc = DateTime.UtcNow });
        await db.SaveChangesAsync();
        (await Should.ThrowAsync<ServiceException>(() => instBundle.SectionService.DeleteAsync(sec1Id, CancellationToken.None))).StatusCode.ShouldBe(409);

        await instBundle.SectionService.DeleteAsync(sec2Id, CancellationToken.None);
        (await db.Sections.AnyAsync(s => s.Id == sec2Id)).ShouldBeFalse();
    }

    [Fact]
    public async Task LessonService_HandlesNavigationAcrossSectionsVideoValidationAttachmentsAndProgress()
    {
        await fixture.ResetStateAsync();
        var now = new DateTimeOffset(2026, 10, 4, 10, 0, 0, TimeSpan.Zero);
        var fakeTime = new FakeTimeProvider(now);

        await using var db = fixture.CreateDbContext(fakeTime);
        var instructor = await TestDataFactory.AddUserAsync(db, role: UserRole.Instructor);
        var otherInstructor = await TestDataFactory.AddUserAsync(db, role: UserRole.Instructor);
        var student = await TestDataFactory.AddUserAsync(db, role: UserRole.Student);
        var outsider = await TestDataFactory.AddUserAsync(db, role: UserRole.Student);

        var course = await TestDataFactory.AddCourseAsync(db, instructors: [instructor]);
        var otherCourse = await TestDataFactory.AddCourseAsync(db, instructors: [instructor]);
        await TestDataFactory.AddEnrollmentAsync(db, student, course);

        var sec1 = await TestDataFactory.AddSectionAsync(db, course, "S1", 1);
        var sec2 = await TestDataFactory.AddSectionAsync(db, course, "S2", 2);
        var otherCourseSec = await TestDataFactory.AddSectionAsync(db, otherCourse, "Other", 1);

        var validVideo = await TestDataFactory.AddStoredFileAsync(db, instructor.Id, "v.mp4", "video/mp4");
        var nonVideo = await TestDataFactory.AddStoredFileAsync(db, instructor.Id, "doc.pdf", "application/pdf");
        var foreignVideo = await TestDataFactory.AddStoredFileAsync(db, otherInstructor.Id, "other.mp4", "video/mp4");

        var instBundle = new UseCaseBundle(fixture, db, instructor.Id, fakeTime);
        var studBundle = new UseCaseBundle(fixture, db, student.Id, fakeTime);
        var outsiderBundle = new UseCaseBundle(fixture, db, outsider.Id, fakeTime);

        // Video validation: non-video -> 400; foreign owner -> 403; missing -> 404
        (await Should.ThrowAsync<ServiceException>(() => instBundle.LessonService.CreateAsync(
            new CreateLessonRequestDto("BadMime", "Body", nonVideo.Id, 1, sec1.Id), CancellationToken.None))).StatusCode.ShouldBe(400);
        (await Should.ThrowAsync<ServiceException>(() => instBundle.LessonService.CreateAsync(
            new CreateLessonRequestDto("Foreign", "Body", foreignVideo.Id, 1, sec1.Id), CancellationToken.None))).StatusCode.ShouldBe(403);
        (await Should.ThrowAsync<ServiceException>(() => instBundle.LessonService.CreateAsync(
            new CreateLessonRequestDto("Missing", "Body", 999999, 1, sec1.Id), CancellationToken.None))).StatusCode.ShouldBe(404);

        // Create lessons across sec1 and sec2
        uint l1Id = await instBundle.LessonService.CreateAsync(new CreateLessonRequestDto("L1", "B1", validVideo.Id, 1, sec1.Id), CancellationToken.None);
        uint l2Id = await instBundle.LessonService.CreateAsync(new CreateLessonRequestDto("L2", "B2", null, 2, sec1.Id), CancellationToken.None);
        uint l3Id = await instBundle.LessonService.CreateAsync(new CreateLessonRequestDto("L3", "B3", null, 1, sec2.Id), CancellationToken.None);

        // Moving lesson to section in another course -> 404
        (await Should.ThrowAsync<ServiceException>(() => instBundle.LessonService.UpdateAsync(
            l2Id, new CreateLessonRequestDto("L2", "B2", null, 2, otherCourseSec.Id), CancellationToken.None))).StatusCode.ShouldBe(404);

        // Update within same course succeeds
        await instBundle.LessonService.UpdateAsync(l2Id, new CreateLessonRequestDto("L2 Updated", "B2+", validVideo.Id, 2, sec1.Id), CancellationToken.None);

        // PreviousLesson / NextLesson spans across sections!
        var l2Dto = await studBundle.LessonService.GetByIdAsync(l2Id, CancellationToken.None);
        l2Dto.Title.ShouldBe("L2 Updated");
        l2Dto.PreviousLesson!.Id.ShouldBe(l1Id);
        l2Dto.NextLesson!.Id.ShouldBe(l3Id);

        // Progress upsert: unenrolled -> 403; complete -> uncomplete -> idempotent no-op
        (await Should.ThrowAsync<ServiceException>(() => outsiderBundle.LessonService.UpdateProgressAsync(l2Id, new UpdateProgressDto(true), CancellationToken.None))).StatusCode.ShouldBe(403);
        await studBundle.LessonService.UpdateProgressAsync(l2Id, new UpdateProgressDto(true), CancellationToken.None);
        (await studBundle.LessonService.GetByIdAsync(l2Id, CancellationToken.None)).IsCompleted.ShouldBeTrue();
        await studBundle.LessonService.UpdateProgressAsync(l2Id, new UpdateProgressDto(true), CancellationToken.None); // no-op
        await studBundle.LessonService.UpdateProgressAsync(l2Id, new UpdateProgressDto(false), CancellationToken.None);
        (await studBundle.LessonService.GetByIdAsync(l2Id, CancellationToken.None)).IsCompleted.ShouldBeFalse();

        // Attachments: foreign owner -> 403; add + idempotent re-add + list + delete + delete missing -> 404
        (await Should.ThrowAsync<ServiceException>(() => instBundle.LessonService.AddAttachmentAsync(
            new AttachmentRequestDto(l1Id, foreignVideo.Id), CancellationToken.None))).StatusCode.ShouldBe(403);

        await instBundle.LessonService.AddAttachmentAsync(new AttachmentRequestDto(l1Id, nonVideo.Id), CancellationToken.None);
        await instBundle.LessonService.AddAttachmentAsync(new AttachmentRequestDto(l1Id, nonVideo.Id), CancellationToken.None); // idempotent

        var (attachments, _) = await studBundle.LessonService.GetAttachmentsAsync(l1Id, new RequestQuery { Page = 1, PageSize = 10 }, CancellationToken.None);
        attachments.ShouldHaveSingleItem().Id.ShouldBe(nonVideo.Id);

        await instBundle.LessonService.DeleteAttachmentAsync(l1Id, nonVideo.Id, CancellationToken.None);
        (await Should.ThrowAsync<ServiceException>(() => instBundle.LessonService.DeleteAttachmentAsync(l1Id, nonVideo.Id, CancellationToken.None))).StatusCode.ShouldBe(404);

        // Delete lesson
        await instBundle.LessonService.DeleteAsync(l3Id, CancellationToken.None);
        (await db.Lessons.AnyAsync(l => l.Id == l3Id)).ShouldBeFalse();
    }
}
