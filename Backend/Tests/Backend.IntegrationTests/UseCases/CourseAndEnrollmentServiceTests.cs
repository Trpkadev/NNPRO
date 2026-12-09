using Backend.Exceptions;
using Backend.IntegrationTests.Infrastructure;
using Backend.Models.DTOs.Request;
using Backend.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Backend.IntegrationTests.UseCases;

[Collection(IntegrationTestCollection.Name)]
public sealed class CourseAndEnrollmentServiceTests(IntegrationTestFixture fixture) {
    [Fact]
    public async Task CourseService_HandlesCreationRedactedAccessThumbnailsInstructorsUpdateAndDeleteGuard()
    {
        await fixture.ResetStateAsync();
        await using var db = fixture.CreateDbContext();

        var admin = await TestDataFactory.AddUserAsync(db, "admin_c", "admin_c@test.local", UserRole.Admin);
        var instructor = await TestDataFactory.AddUserAsync(db, "inst_c", "inst_c@test.local", UserRole.Instructor);
        var instructor2 = await TestDataFactory.AddUserAsync(db, "inst_c2", "inst_c2@test.local", UserRole.Instructor);
        var student = await TestDataFactory.AddUserAsync(db, "stud_c", "stud_c@test.local", UserRole.Student);

        // Student cannot create course -> 403
        var studBundle = new UseCaseBundle(fixture, db, student.Id);
        (await Should.ThrowAsync<ServiceException>(() => studBundle.CourseService.CreateAsync(
            new CourseCreateRequestDto("Denied", "Desc", null), CancellationToken.None))).StatusCode.ShouldBe(403);

        // Instructor creates course -> auto-assigned as instructor
        var instBundle = new UseCaseBundle(fixture, db, instructor.Id);
        uint courseId = await instBundle.CourseService.CreateAsync(
            new CourseCreateRequestDto("C# Mastery", new string('A', 60), "KEY1"), CancellationToken.None);

        // Admin creates course -> NOT auto-assigned as instructor
        var adminBundle = new UseCaseBundle(fixture, db, admin.Id);
        uint adminCourseId = await adminBundle.CourseService.CreateAsync(
            new CourseCreateRequestDto("Admin Course", "Short desc", null), CancellationToken.None);

        var (instManageable, _) = await instBundle.CourseService.GetManageableCoursesAsync(new RequestQuery { Page = 1, PageSize = 10 }, CancellationToken.None);
        instManageable.ShouldHaveSingleItem().Id.ShouldBe(courseId);

        var (adminManageable, _) = await adminBundle.CourseService.GetManageableCoursesAsync(new RequestQuery { Page = 1, PageSize = 10 }, CancellationToken.None);
        adminManageable.Length.ShouldBe(2);

        // Add section + lesson + quiz
        var courseEntity = await db.Courses.SingleAsync(c => c.Id == courseId);
        var sec = await TestDataFactory.AddSectionAsync(db, courseEntity, "S1", 1);
        await TestDataFactory.AddLessonAsync(db, sec, "L1", "Body", 1);
        var quiz = await TestDataFactory.AddQuizAsync(db, sec, "Q1");

        // Unenrolled student sees REDACTED detail (HasAccess=false, empty emails, no sections)
        var redacted = await studBundle.CourseService.GetByIdAsync(courseId, CancellationToken.None);
        redacted.HasAccess.ShouldBeFalse();
        redacted.Sections.ShouldBeEmpty();
        redacted.Instructors.ShouldHaveSingleItem().Email.ShouldBe(string.Empty);

        // Thumbnails trim description and redact email when !HasAccess
        var (thumbs, _) = await studBundle.CourseService.GetCourseThumbnailsAsync(
            new CourseThumbnailRequestDto(MaxDescriptionLength: 20) { Page = 1, PageSize = 10 }, CancellationToken.None);
        var thumb = thumbs.Single(t => t.Id == courseId);
        thumb.HasAccess.ShouldBeFalse();
        thumb.ShortDescription.ShouldBe(new string('A', 20) + "...");
        thumb.Instructors.ShouldHaveSingleItem().Email.ShouldBe(string.Empty);

        // Update course & instructors (deduped; assigning Student -> 400)
        await instBundle.CourseService.UpdateAsync(courseId, new CourseUpdateRequestDto("C# Updated", "New Desc", "KEY2"), CancellationToken.None);
        (await Should.ThrowAsync<ServiceException>(() => instBundle.CourseService.UpdateInstructorsAsync(
            courseId, new CourseUpdateInstructorsRequestDto([student.Id]), CancellationToken.None))).StatusCode.ShouldBe(400);

        await instBundle.CourseService.UpdateInstructorsAsync(courseId, new CourseUpdateInstructorsRequestDto([instructor.Id, instructor2.Id, instructor2.Id]), CancellationToken.None);
        var (instructors, _) = await instBundle.CourseService.GetInstructorsAsync(courseId, new RequestQuery { Page = 1, PageSize = 10 }, CancellationToken.None);
        instructors.Length.ShouldBe(2);

        // Full access detail for instructor & GetSectionsAsync & GetAsync
        var fullDetail = await instBundle.CourseService.GetByIdAsync(courseId, CancellationToken.None);
        fullDetail.HasAccess.ShouldBeTrue();
        fullDetail.Title.ShouldBe("C# Updated");
        fullDetail.Sections.Length.ShouldBe(1);
        fullDetail.Instructors.All(i => !string.IsNullOrEmpty(i.Email)).ShouldBeTrue();

        var (sections, _) = await instBundle.CourseService.GetSectionsAsync(courseId, new RequestQuery { Page = 1, PageSize = 10 }, CancellationToken.None);
        sections.ShouldHaveSingleItem().Id.ShouldBe(sec.Id);

        var (allCourses, _) = await adminBundle.CourseService.GetAsync(new RequestQuery { Page = 1, PageSize = 10 }, CancellationToken.None);
        allCourses.Length.ShouldBe(2);

        // Delete blocked if Student QuizAttempt exists (409), allowed otherwise
        db.QuizAttempts.Add(new QuizAttempt { QuizId = quiz.Id, AttempterId = student.Id, StartedAtUtc = DateTime.UtcNow });
        await db.SaveChangesAsync();
        (await Should.ThrowAsync<ServiceException>(() => instBundle.CourseService.DeleteAsync(courseId, CancellationToken.None))).StatusCode.ShouldBe(409);

        await adminBundle.CourseService.DeleteAsync(adminCourseId, CancellationToken.None);
        (await db.Courses.AnyAsync(c => c.Id == adminCourseId)).ShouldBeFalse();
    }

    [Fact]
    public async Task EnrollmentService_EnforcesAccessKeyRolesDuplicatesForceEnrollAndUnenroll()
    {
        await fixture.ResetStateAsync();
        var now = new DateTimeOffset(2026, 10, 3, 12, 0, 0, TimeSpan.Zero);
        var fakeTime = new FakeTimeProvider(now);

        await using var db = fixture.CreateDbContext(fakeTime);
        var instructor = await TestDataFactory.AddUserAsync(db, role: UserRole.Instructor);
        var student1 = await TestDataFactory.AddUserAsync(db, role: UserRole.Student);
        var student2 = await TestDataFactory.AddUserAsync(db, role: UserRole.Student);
        var course = await TestDataFactory.AddCourseAsync(db, accessKey: "SecretKey", instructors: [instructor]);
        var sec = await TestDataFactory.AddSectionAsync(db, course);
        var lesson = await TestDataFactory.AddLessonAsync(db, sec);

        var s1Bundle = new UseCaseBundle(fixture, db, student1.Id, fakeTime);
        var instBundle = new UseCaseBundle(fixture, db, instructor.Id, fakeTime);

        // Missing course -> 404; wrong access key -> 403; non-student self-enroll -> 400
        (await Should.ThrowAsync<ServiceException>(() => s1Bundle.EnrollmentService.EnrollIntoCourseAsync(new EnrollmentRequestDto(999999, "SecretKey"), CancellationToken.None))).StatusCode.ShouldBe(404);
        (await Should.ThrowAsync<ServiceException>(() => s1Bundle.EnrollmentService.EnrollIntoCourseAsync(new EnrollmentRequestDto(course.Id, "wrong"), CancellationToken.None))).StatusCode.ShouldBe(403);
        (await Should.ThrowAsync<ServiceException>(() => instBundle.EnrollmentService.EnrollIntoCourseAsync(new EnrollmentRequestDto(course.Id, "SecretKey"), CancellationToken.None))).StatusCode.ShouldBe(400);

        // Valid self-enroll + duplicate -> 409
        uint enrollId = await s1Bundle.EnrollmentService.EnrollIntoCourseAsync(new EnrollmentRequestDto(course.Id, "SecretKey"), CancellationToken.None);
        enrollId.ShouldBeGreaterThan(0u);
        (await Should.ThrowAsync<ServiceException>(() => s1Bundle.EnrollmentService.EnrollIntoCourseAsync(new EnrollmentRequestDto(course.Id, "SecretKey"), CancellationToken.None))).StatusCode.ShouldBe(409);

        // Force enroll: non-student -> 400; valid student2 -> succeeds; duplicate -> 409
        (await Should.ThrowAsync<ServiceException>(() => instBundle.EnrollmentService.ForceEnrollIntoCourseAsync(new ForceEnrollmentRequestDto(instructor.Id, course.Id), CancellationToken.None))).StatusCode.ShouldBe(400);
        await instBundle.EnrollmentService.ForceEnrollIntoCourseAsync(new ForceEnrollmentRequestDto(student2.Id, course.Id), CancellationToken.None);
        (await Should.ThrowAsync<ServiceException>(() => instBundle.EnrollmentService.ForceEnrollIntoCourseAsync(new ForceEnrollmentRequestDto(student2.Id, course.Id), CancellationToken.None))).StatusCode.ShouldBe(409);

        // Complete lesson for student1 and verify GetEnrolledUsersAsync progress
        db.StudentLessonProgresses.Add(new StudentLessonProgress { StudentId = student1.Id, LessonId = lesson.Id, IsCompleted = true, CompletedAtUtc = now.UtcDateTime });
        await db.SaveChangesAsync();

        var (enrolled, _) = await instBundle.EnrollmentService.GetEnrolledUsersAsync(course.Id, new RequestQuery { Page = 1, PageSize = 10 }, CancellationToken.None);
        enrolled.Length.ShouldBe(2);
        enrolled.Single(e => e.Id == student1.Id).ProgressPercent.ShouldBe(100m);
        enrolled.Single(e => e.Id == student2.Id).ProgressPercent.ShouldBe(0m);

        // Self unenroll + second unenroll -> 404
        await s1Bundle.EnrollmentService.UnenrollAsync(course.Id, CancellationToken.None);
        (await Should.ThrowAsync<ServiceException>(() => s1Bundle.EnrollmentService.UnenrollAsync(course.Id, CancellationToken.None))).StatusCode.ShouldBe(404);

        // Force unenroll + second force unenroll -> 404
        await instBundle.EnrollmentService.ForceUnenrollAsync(new ForceEnrollmentRequestDto(student2.Id, course.Id), CancellationToken.None);
        (await Should.ThrowAsync<ServiceException>(() => instBundle.EnrollmentService.ForceUnenrollAsync(new ForceEnrollmentRequestDto(student2.Id, course.Id), CancellationToken.None))).StatusCode.ShouldBe(404);
    }
}
