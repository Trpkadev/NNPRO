using Backend.Exceptions;
using Backend.IntegrationTests.Infrastructure;
using Backend.Models.Entities;
using Backend.Services.Collaborators;
using Backend.Services.Collaborators.Interfaces;
using Microsoft.Extensions.Logging.Abstractions;

namespace Backend.IntegrationTests.Collaborators;

[Collection(IntegrationTestCollection.Name)]
public sealed class CourseAuthorizationIntegrationTests(IntegrationTestFixture fixture) {
    [Fact]
    public async Task CourseAuthorization_EnforcesRoleMatrixAcrossCoursesSectionsLessonsQuizzesAndQuestions()
    {
        await fixture.ResetStateAsync();
        await using var db = fixture.CreateDbContext();

        var admin = await TestDataFactory.AddUserAsync(db, role: UserRole.Admin);
        var assignedInstructor = await TestDataFactory.AddUserAsync(db, role: UserRole.Instructor);
        var otherInstructor = await TestDataFactory.AddUserAsync(db, role: UserRole.Instructor);
        var enrolledStudent = await TestDataFactory.AddUserAsync(db, role: UserRole.Student);
        var outsiderStudent = await TestDataFactory.AddUserAsync(db, role: UserRole.Student);

        var course = await TestDataFactory.AddCourseAsync(db, instructors: [assignedInstructor]);
        var otherCourse = await TestDataFactory.AddCourseAsync(db);
        await TestDataFactory.AddEnrollmentAsync(db, enrolledStudent, course);

        var section = await TestDataFactory.AddSectionAsync(db, course);
        var otherSection = await TestDataFactory.AddSectionAsync(db, otherCourse);
        var lesson = await TestDataFactory.AddLessonAsync(db, section);
        var quiz = await TestDataFactory.AddQuizAsync(db, section);
        var otherQuiz = await TestDataFactory.AddQuizAsync(db, otherSection);
        var question = await TestDataFactory.AddQuestionWithOptionsAsync(db, quiz);

        CourseAuthorization AuthFor(uint userId) => new(db, new FixedCurrentUser(userId), NullLogger<CourseAuthorization>.Instance);

        // Missing user / missing course
        (await AuthFor(999999).CheckAccessAsync(course.Id, CancellationToken.None)).ShouldBe(CourseAuthorizationResult.UserNotFound);
        (await AuthFor(admin.Id).CheckAccessAsync(999999, CancellationToken.None)).ShouldBe(CourseAuthorizationResult.CourseNotFound);
        (await Should.ThrowAsync<ServiceException>(() => AuthFor(999999).EnsureCanAccessAsync(course.Id, CancellationToken.None))).StatusCode.ShouldBe(404);
        (await Should.ThrowAsync<ServiceException>(() => AuthFor(admin.Id).EnsureCanManageAsync(999999, CancellationToken.None))).StatusCode.ShouldBe(404);

        // Admin: full access & manage
        (await AuthFor(admin.Id).CheckAccessAsync(course.Id, CancellationToken.None)).ShouldBe(CourseAuthorizationResult.Allowed);
        (await AuthFor(admin.Id).CheckManageAsync(course.Id, CancellationToken.None)).ShouldBe(CourseAuthorizationResult.Allowed);
        await AuthFor(admin.Id).EnsureCanManageSectionAsync(section.Id, CancellationToken.None);
        await AuthFor(admin.Id).EnsureCanManageLessonAsync(lesson.Id, CancellationToken.None);
        await AuthFor(admin.Id).EnsureCanManageQuizAsync(quiz.Id, CancellationToken.None);
        await AuthFor(admin.Id).EnsureCanManageQuestionAsync(question.Id, CancellationToken.None);

        // Assigned instructor: full access & manage
        await AuthFor(assignedInstructor.Id).EnsureCanAccessAsync(course.Id, CancellationToken.None);
        await AuthFor(assignedInstructor.Id).EnsureCanManageAsync(course.Id, CancellationToken.None);
        await AuthFor(assignedInstructor.Id).EnsureCanAccessSectionAsync(section.Id, CancellationToken.None);
        await AuthFor(assignedInstructor.Id).EnsureCanAccessLessonAsync(lesson.Id, CancellationToken.None);

        // Unassigned instructor: forbidden for both access and manage
        (await AuthFor(otherInstructor.Id).CheckAccessAsync(course.Id, CancellationToken.None)).ShouldBe(CourseAuthorizationResult.Forbidden);
        (await AuthFor(otherInstructor.Id).CheckManageAsync(course.Id, CancellationToken.None)).ShouldBe(CourseAuthorizationResult.Forbidden);
        (await Should.ThrowAsync<ServiceException>(() => AuthFor(otherInstructor.Id).EnsureCanAccessLessonAsync(lesson.Id, CancellationToken.None))).StatusCode.ShouldBe(403);
        (await Should.ThrowAsync<ServiceException>(() => AuthFor(otherInstructor.Id).EnsureCanManageQuizAsync(quiz.Id, CancellationToken.None))).StatusCode.ShouldBe(403);

        // Enrolled student: allowed to access, forbidden to manage
        await AuthFor(enrolledStudent.Id).EnsureCanAccessAsync(course.Id, CancellationToken.None);
        await AuthFor(enrolledStudent.Id).EnsureCanAccessSectionAsync(section.Id, CancellationToken.None);
        await AuthFor(enrolledStudent.Id).EnsureCanAccessLessonAsync(lesson.Id, CancellationToken.None);
        (await Should.ThrowAsync<ServiceException>(() => AuthFor(enrolledStudent.Id).EnsureCanManageAsync(course.Id, CancellationToken.None))).StatusCode.ShouldBe(403);
        (await Should.ThrowAsync<ServiceException>(() => AuthFor(enrolledStudent.Id).EnsureCanManageQuestionAsync(question.Id, CancellationToken.None))).StatusCode.ShouldBe(403);

        // Outsider student: forbidden to access
        (await Should.ThrowAsync<ServiceException>(() => AuthFor(outsiderStudent.Id).EnsureCanAccessAsync(course.Id, CancellationToken.None))).StatusCode.ShouldBe(403);

        // Missing nested resources -> 404
        (await Should.ThrowAsync<ServiceException>(() => AuthFor(admin.Id).EnsureCanAccessSectionAsync(999999, CancellationToken.None))).StatusCode.ShouldBe(404);
        (await Should.ThrowAsync<ServiceException>(() => AuthFor(admin.Id).EnsureCanManageLessonAsync(999999, CancellationToken.None))).StatusCode.ShouldBe(404);
        (await Should.ThrowAsync<ServiceException>(() => AuthFor(admin.Id).EnsureCanManageQuizAsync(999999, CancellationToken.None))).StatusCode.ShouldBe(404);
        (await Should.ThrowAsync<ServiceException>(() => AuthFor(admin.Id).EnsureCanManageQuestionAsync(999999, CancellationToken.None))).StatusCode.ShouldBe(404);

        // Resource belongs-to-course checks
        await AuthFor(admin.Id).EnsureSectionBelongsToCourseAsync(section.Id, course.Id, CancellationToken.None);
        await AuthFor(admin.Id).EnsureQuizBelongsToCourseAsync(quiz.Id, course.Id, CancellationToken.None);
        (await Should.ThrowAsync<ServiceException>(() => AuthFor(admin.Id).EnsureSectionBelongsToCourseAsync(otherSection.Id, course.Id, CancellationToken.None))).StatusCode.ShouldBe(404);
        (await Should.ThrowAsync<ServiceException>(() => AuthFor(admin.Id).EnsureQuizBelongsToCourseAsync(otherQuiz.Id, course.Id, CancellationToken.None))).StatusCode.ShouldBe(404);
    }
}
