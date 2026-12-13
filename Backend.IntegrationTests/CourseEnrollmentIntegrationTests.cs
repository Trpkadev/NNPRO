using Backend.Exceptions;
using Backend.IntegrationTests.Infrastructure;
using Backend.Models.DTOs.Request;
using Backend.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Backend.IntegrationTests;

[Collection(IntegrationTestCollection.Name)]
public class CourseEnrollmentIntegrationTests(IntegrationTestFixture fixture) {
    [Fact]
    public async Task Instructor_creates_course_student_enrolls_and_unenrolls()
    {
        await fixture.ResetStateAsync();
        await using var db = fixture.CreateDbContext();

        var instructor = await TestDataFactory.AddUserAsync(db, "inst1", "inst1@test.local", UserRole.Instructor);
        var student = await TestDataFactory.AddUserAsync(db, "stud1", "stud1@test.local", UserRole.Student);

        var instructorServices = new AppServices(fixture, db, instructor.Id);
        uint courseId = await instructorServices.Courses.CreateAsync(
            new CourseCreateRequestDto("Public C#", "Intro course", null),
            CancellationToken.None);

        var studentServices = new AppServices(fixture, db, student.Id);

        var denied = await Assert.ThrowsAsync<ServiceException>(() =>
            studentServices.Courses.CreateAsync(
                new CourseCreateRequestDto("Nope", "Desc", null),
                CancellationToken.None));
        Assert.Equal(403, denied.StatusCode);

        uint enrollmentId = await studentServices.Enrollments.EnrollIntoCourseAsync(
            new EnrollmentRequestDto(courseId, null),
            CancellationToken.None);
        Assert.True(enrollmentId > 0);
        Assert.True(await db.Enrollments.AnyAsync(e => e.StudentId == student.Id && e.CourseId == courseId));

        await studentServices.Enrollments.UnenrollAsync(courseId, CancellationToken.None);
        Assert.False(await db.Enrollments.AnyAsync(e => e.StudentId == student.Id && e.CourseId == courseId));
    }

    [Fact]
    public async Task Closed_course_requires_access_key()
    {
        await fixture.ResetStateAsync();
        await using var db = fixture.CreateDbContext();

        var instructor = await TestDataFactory.AddUserAsync(db, role: UserRole.Instructor);
        var student = await TestDataFactory.AddUserAsync(db, role: UserRole.Student);

        var instructorServices = new AppServices(fixture, db, instructor.Id);
        uint courseId = await instructorServices.Courses.CreateAsync(
            new CourseCreateRequestDto("Locked course", "Needs key", "SecretKey1"),
            CancellationToken.None);

        var studentServices = new AppServices(fixture, db, student.Id);

        var wrongKey = await Assert.ThrowsAsync<ServiceException>(() =>
            studentServices.Enrollments.EnrollIntoCourseAsync(
                new EnrollmentRequestDto(courseId, "wrong"),
                CancellationToken.None));
        Assert.Equal(403, wrongKey.StatusCode);

        uint enrollmentId = await studentServices.Enrollments.EnrollIntoCourseAsync(
            new EnrollmentRequestDto(courseId, "SecretKey1"),
            CancellationToken.None);
        Assert.True(enrollmentId > 0);
    }
}
