using System.IdentityModel.Tokens.Jwt;
using Backend.Exceptions;
using Backend.IntegrationTests.Infrastructure;
using Backend.Models.DTOs.Request;
using Backend.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace Backend.IntegrationTests.UseCases;

[Collection(IntegrationTestCollection.Name)]
public sealed class AdminAndUserServiceTests(IntegrationTestFixture fixture) {
    [Fact]
    public async Task AdminService_GetsDetailsProtectsLastAdminClearsTeachingCoursesAndRevokesSessions()
    {
        await fixture.ResetStateAsync();
        var now = new DateTimeOffset(2026, 10, 2, 9, 0, 0, TimeSpan.Zero);
        var fakeTime = new FakeTimeProvider(now);

        await using var db = fixture.CreateDbContext(fakeTime);
        var admin = await TestDataFactory.AddUserAsync(db, "admin1", "admin1@test.local", UserRole.Admin);
        var instructor = await TestDataFactory.AddUserAsync(db, "inst1", "inst1@test.local", UserRole.Instructor);
        var course = await TestDataFactory.AddCourseAsync(db, "Course A", instructors: [instructor]);
        var sec = await TestDataFactory.AddSectionAsync(db, course);
        var l1 = await TestDataFactory.AddLessonAsync(db, sec, order: 1);
        await TestDataFactory.AddLessonAsync(db, sec, order: 2);

        // Give instructor an active session and an enrollment/progress in another course
        var otherCourse = await TestDataFactory.AddCourseAsync(db, "Other Course");
        var otherSec = await TestDataFactory.AddSectionAsync(db, otherCourse);
        var otherLesson = await TestDataFactory.AddLessonAsync(db, otherSec);
        await TestDataFactory.AddEnrollmentAsync(db, instructor, otherCourse, now.UtcDateTime);
        db.StudentLessonProgresses.Add(new StudentLessonProgress { StudentId = instructor.Id, LessonId = otherLesson.Id, IsCompleted = true, CompletedAtUtc = now.UtcDateTime });
        await db.SaveChangesAsync();

        var bundle = new UseCaseBundle(fixture, db, currentUserId: admin.Id, timeProvider: fakeTime);
        var (tokenResp, rt) = bundle.RefreshTokenService.CreateTokenPair(instructor, "127.0.0.1", "UA", "PC");
        db.RefreshTokens.Add(rt);
        await db.SaveChangesAsync();
        string instJti = new JwtSecurityTokenHandler().ReadJwtToken(tokenResp.AccessToken).Id;

        // GetUserAsync returns stats, active session, and course progress
        var details = await bundle.AdminService.GetUserAsync(instructor.Id, CancellationToken.None);
        details.Username.ShouldBe("inst1");
        details.EnrollmentCount.ShouldBe(1);
        details.LessonProgressCount.ShouldBe(1);
        details.Sessions.Length.ShouldBe(1);
        details.EnrolledCourses.ShouldHaveSingleItem().ProgressPercent.ShouldBe(100m);

        (await Should.ThrowAsync<ServiceException>(() => bundle.AdminService.GetUserAsync(999999, CancellationToken.None))).StatusCode.ShouldBe(404);

        // Invalid role enum -> 400
        (await Should.ThrowAsync<ServiceException>(() => bundle.AdminService.UpdateUserRoleAsync(instructor.Id, (UserRole)99, null, CancellationToken.None))).StatusCode.ShouldBe(400);

        // Demoting the ONLY Admin -> 409 Conflict
        (await Should.ThrowAsync<ServiceException>(() => bundle.AdminService.UpdateUserRoleAsync(admin.Id, UserRole.Instructor, "127.0.0.1", CancellationToken.None))).StatusCode.ShouldBe(409);

        // No-op when role is unchanged
        await bundle.AdminService.UpdateUserRoleAsync(instructor.Id, UserRole.Instructor, "127.0.0.1", CancellationToken.None);

        // Demoting Instructor -> Student clears TeachingCourses, revokes tokens & blacklists JWT
        await bundle.AdminService.UpdateUserRoleAsync(instructor.Id, UserRole.Student, "127.0.0.1", CancellationToken.None);
        var demoted = await db.Users.AsNoTracking().Include(u => u.TeachingCourses).SingleAsync(u => u.Id == instructor.Id);
        demoted.Role.ShouldBe(UserRole.Student);
        demoted.TeachingCourses.ShouldBeEmpty();
        (await bundle.TokenBlacklist.IsBlacklistedAsync(instJti)).ShouldBeTrue();

        // Revoking non-existent session -> 404
        (await Should.ThrowAsync<ServiceException>(() => bundle.AdminService.RevokeSessionAsync(instructor.Id, Guid.NewGuid(), null, CancellationToken.None))).StatusCode.ShouldBe(404);
        (await Should.ThrowAsync<ServiceException>(() => bundle.AdminService.RevokeAllSessionsAsync(999999, null, CancellationToken.None))).StatusCode.ShouldBe(404);
    }

    [Fact]
    public async Task UserService_QueriesCoursesProgressFilesVisibilityUpdatesProfileAndGuardsDeletion()
    {
        await fixture.ResetStateAsync();
        var now = new DateTimeOffset(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);
        var fakeTime = new FakeTimeProvider(now);

        await using var db = fixture.CreateDbContext(fakeTime);
        var admin = await TestDataFactory.AddUserAsync(db, "adm", "adm@test.local", UserRole.Admin);
        var instructor = await TestDataFactory.AddUserAsync(db, "inst", "inst@test.local", UserRole.Instructor);
        string studentHash = await new Backend.Services.Collaborators.Argon2PasswordHasher().HashAsync("OldPassword1!");
        var student = await TestDataFactory.AddUserAsync(db, "stud", "stud@test.local", UserRole.Student, studentHash);
        var otherStudent = await TestDataFactory.AddUserAsync(db, "stud2", "stud2@test.local", UserRole.Student);

        var course = await TestDataFactory.AddCourseAsync(db, "C# Basics", instructors: [instructor]);
        var sec1 = await TestDataFactory.AddSectionAsync(db, course, "S1", order: 1);
        var l1 = await TestDataFactory.AddLessonAsync(db, sec1, "L1", order: 1);
        var l2 = await TestDataFactory.AddLessonAsync(db, sec1, "L2", order: 2);
        await TestDataFactory.AddEnrollmentAsync(db, student, course, now.UtcDateTime);
        db.StudentLessonProgresses.Add(new StudentLessonProgress { StudentId = student.Id, LessonId = l1.Id, IsCompleted = true, CompletedAtUtc = now.UtcDateTime });
        await db.SaveChangesAsync();

        var activeFile = await TestDataFactory.AddStoredFileAsync(db, student.Id, "notes.txt");

        // Student queries: GetMyCoursesAsync computes 50% progress & NextLesson = L2
        var studentBundle = new UseCaseBundle(fixture, db, currentUserId: student.Id, timeProvider: fakeTime);
        var (myCourses, _) = await studentBundle.UserService.GetMyCoursesAsync(new RequestQuery { Page = 1, PageSize = 10 }, CancellationToken.None);
        myCourses.ShouldHaveSingleItem().ShouldSatisfyAllConditions(
            c => c.ProgressPercent.ShouldBe(50m),
            c => c.NextLessonId.ShouldBe(l2.Id),
            c => c.NextLessonTitle.ShouldBe("L2"));

        var (progress, _) = await studentBundle.UserService.GetMyProgressAsync(course.Id, new RequestQuery { Page = 1, PageSize = 10 }, CancellationToken.None);
        progress.Select(p => (p.LessonId, p.IsCompleted)).ShouldBe([(l1.Id, true), (l2.Id, false)]);

        var (files, _) = await studentBundle.UserService.GetMyFilesAsync(new RequestQuery { Page = 1, PageSize = 10 }, CancellationToken.None);
        files.ShouldHaveSingleItem().Id.ShouldBe(activeFile.Id);

        // Visibility in GetUsersAsync: Instructor sees only students enrolled in their courses; Admin sees everyone
        var instBundle = new UseCaseBundle(fixture, db, currentUserId: instructor.Id, timeProvider: fakeTime);
        var (instUsers, _) = await instBundle.UserService.GetUsersAsync(new RequestQuery { Page = 1, PageSize = 10 }, CancellationToken.None);
        instUsers.ShouldHaveSingleItem().Id.ShouldBe(student.Id);

        var adminBundle = new UseCaseBundle(fixture, db, currentUserId: admin.Id, timeProvider: fakeTime);
        var (allUsers, _) = await adminBundle.UserService.GetUsersAsync(new RequestQuery { Page = 1, PageSize = 10 }, CancellationToken.None);
        allUsers.Length.ShouldBe(4);

        // Self update: wrong current password -> 400; duplicate email -> 409; valid update -> updates & deletes refresh cookie
        (await Should.ThrowAsync<ServiceException>(() => studentBundle.UserService.UpdateAsync(
            new UpdateUserRequestDto("stud", "stud@test.local", "WrongPass1!", null), CancellationToken.None))).StatusCode.ShouldBe(400);

        (await Should.ThrowAsync<ServiceException>(() => studentBundle.UserService.UpdateAsync(
            new UpdateUserRequestDto("stud", otherStudent.Email, "OldPassword1!", null), CancellationToken.None))).StatusCode.ShouldBe(409);

        await studentBundle.UserService.UpdateAsync(
            new UpdateUserRequestDto("stud_new", "stud_new@test.local", "OldPassword1!", "NewPassword1!"), CancellationToken.None);
        studentBundle.AuthHttpContext.Received(1).DeleteRefreshTokenCookie();
        (await db.Users.AsNoTracking().SingleAsync(u => u.Id == student.Id)).Username.ShouldBe("stud_new");

        // Deleting student while owning active StoredFile -> 409 Conflict
        (await Should.ThrowAsync<ServiceException>(() => studentBundle.UserService.DeleteAsync(CancellationToken.None))).StatusCode.ShouldBe(409);

        // Deleting last Admin -> 409 Conflict
        (await Should.ThrowAsync<ServiceException>(() => adminBundle.UserService.DeleteAsync(admin.Id, CancellationToken.None))).StatusCode.ShouldBe(409);

        // Soft-delete file -> now student can delete self
        await db.StoredFiles.Where(f => f.Id == activeFile.Id).ExecuteUpdateAsync(s => s.SetProperty(f => f.DeletedAtUtc, now.UtcDateTime));
        await studentBundle.UserService.DeleteAsync(CancellationToken.None);
        (await db.Users.AnyAsync(u => u.Id == student.Id)).ShouldBeFalse();
    }
}
