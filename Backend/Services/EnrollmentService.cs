using Backend.Exceptions;
using Backend.Extensions;
using Backend.Logging;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;
using Backend.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Backend.Services;

public class EnrollmentService(ServiceContext<EnrollmentService> ctx) : IEnrollmentService {
    public async Task<(UserResponseDto[] Users, Metadata Metadata)> GetEnrolledUsersAsync(uint id, RequestQuery request, CancellationToken ct)
    {
        await CourseAuthorization.EnsureCanManageCourseAsync(ctx.Db, id, ctx.AuthUserId, ctx.Logger, ct);

        var (users, metadata) = await ctx.Db.Enrollments.AsNoTracking()
            .Where(enrollment => enrollment.CourseId == id)
            .OrderBy(enrollment => enrollment.StudentId)
            .Select(enrollment => new UserResponseDto(
                enrollment.Student.Id,
                enrollment.Student.Username,
                enrollment.Student.Email,
                enrollment.Student.Role.ToString()))
            .ToPagedResultAsync(request, ctx.MaxUnpagedItems, ct);

        return (users, new Metadata(metadata, request));
    }

    public async Task<uint> EnrollIntoCourseAsync(EnrollmentRequestDto request, CancellationToken ct)
    {
        var course = await ctx.Db.Courses.AsNoTracking()
                         .Where(candidate => candidate.Id == request.CourseId)
                         .Select(candidate => new { candidate.Id, candidate.AccessKey })
                         .FirstOrDefaultAsync(ct)
                     ?? throw ServiceException.NotFound(Resources.ErrorCourseNotFound);

        if (course.AccessKey is not null && !string.Equals(course.AccessKey, request.AccessKey, StringComparison.Ordinal))
        {
            ctx.Logger.InvalidCourseAccessKey(ctx.AuthUserId, course.Id);
            throw ServiceException.Forbidden(Resources.ErrorCourseAccessKeyInvalid);
        }

        await EnsureStudentAsync(ctx.AuthUserId, ct);
        if (await ctx.Db.Enrollments.AsNoTracking().AnyAsync(enrollment => enrollment.StudentId == ctx.AuthUserId && enrollment.CourseId == course.Id, ct))
            throw ServiceException.Conflict(Resources.ErrorAlreadyEnrolled);

        Enrollment enrollment = new() { StudentId = ctx.AuthUserId, CourseId = course.Id };
        ctx.Db.Enrollments.Add(enrollment);
        await ctx.Db.SaveChangesAsync(ct);

        ctx.Logger.StudentEnrolled(ctx.AuthUserId, course.Id, enrollment.Id);
        return enrollment.Id;
    }

    public async Task<uint> ForceEnrollIntoCourseAsync(ForceEnrollmentRequestDto request, CancellationToken ct)
    {
        await CourseAuthorization.EnsureCanManageCourseAsync(ctx.Db, request.CourseId, ctx.AuthUserId, ctx.Logger, ct);
        await EnsureStudentAsync(request.StudentId, ct);

        if (await ctx.Db.Enrollments.AsNoTracking().AnyAsync(enrollment => enrollment.StudentId == request.StudentId && enrollment.CourseId == request.CourseId, ct))
            throw ServiceException.Conflict(Resources.ErrorAlreadyEnrolledForce);

        Enrollment enrollment = new() { StudentId = request.StudentId, CourseId = request.CourseId };
        ctx.Db.Enrollments.Add(enrollment);
        await ctx.Db.SaveChangesAsync(ct);

        ctx.Logger.StudentForceEnrolled(ctx.AuthUserId, request.StudentId, request.CourseId, enrollment.Id);
        return enrollment.Id;
    }

    public async Task UnenrollAsync(uint courseId, CancellationToken ct)
    {
        int deleted = await ctx.Db.Enrollments
            .Where(enrollment => enrollment.StudentId == ctx.AuthUserId && enrollment.CourseId == courseId)
            .ExecuteDeleteAsync(ct);
        if (deleted == 0)
            throw ServiceException.NotFound(Resources.ErrorEnrollmentNotFound);

        ctx.Logger.StudentUnenrolled(ctx.AuthUserId, courseId);
    }

    public async Task ForceUnenrollAsync(ForceEnrollmentRequestDto request, CancellationToken ct)
    {
        await CourseAuthorization.EnsureCanManageCourseAsync(ctx.Db, request.CourseId, ctx.AuthUserId, ctx.Logger, ct);

        int deleted = await ctx.Db.Enrollments
            .Where(enrollment => enrollment.StudentId == request.StudentId && enrollment.CourseId == request.CourseId)
            .ExecuteDeleteAsync(ct);
        if (deleted == 0)
            throw ServiceException.NotFound(Resources.ErrorEnrollmentNotFound);

        ctx.Logger.StudentForceUnenrolled(ctx.AuthUserId, request.StudentId, request.CourseId);
    }

    private async Task EnsureStudentAsync(uint userId, CancellationToken ct)
    {
        var role = await ctx.Db.Users.AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => (UserRole?)user.Role)
            .FirstOrDefaultAsync(ct);
        if (!role.HasValue)
            throw ServiceException.NotFound(Resources.ErrorUserNotFound);
        if (role != UserRole.Student)
            throw ServiceException.BadRequest(Resources.ErrorOnlyStudentsCanEnroll);
    }
}