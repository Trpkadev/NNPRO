using Backend.Data;
using Backend.Exceptions;
using Backend.Extensions;
using Backend.Logging;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;
using Backend.Services.Collaborators.Interfaces;
using Backend.Services.UseCases.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Backend.Services.UseCases;

public class EnrollmentService(AppDbContext db, ICurrentUser currentUser, IPaginationPolicy paginationPolicy, ILogger<EnrollmentService> logger, TimeProvider timeProvider, ICourseAuthorization courseAuthorization) : IEnrollmentService {
    public async Task<(UserResponseDto[] Users, Metadata Metadata)> GetEnrolledUsersAsync(uint id, RequestQuery request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageAsync(id, ct);

        var (rawUsers, metadata) = await db.Users.AsNoTracking()
            .Where(user => user.Enrollments.Any(enrollment => enrollment.CourseId == id))
            .Select(user => new {
                user.Id,
                user.Username,
                user.Email,
                user.Role
            })
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        UserResponseDto[] users = [.. rawUsers.Select(user => new UserResponseDto(user.Id, user.Username, user.Email, user.Role.ToString()))];
        return (users, new Metadata(metadata, request));
    }

    public async Task<uint> EnrollIntoCourseAsync(EnrollmentRequestDto request, CancellationToken ct)
    {
        var course = await db.Courses.AsNoTracking()
                         .Where(candidate => candidate.Id == request.CourseId)
                         .Select(candidate => new { candidate.Id, candidate.AccessKey })
                         .FirstOrDefaultAsync(ct)
                     ?? throw ServiceException.NotFound(Resources.ErrorCourseNotFound);

        if (course.AccessKey is not null && !string.Equals(course.AccessKey, request.AccessKey, StringComparison.Ordinal))
        {
            logger.InvalidCourseAccessKey(currentUser.Id, course.Id);
            throw ServiceException.Forbidden(Resources.ErrorCourseAccessKeyInvalid);
        }

        await EnsureStudentAsync(currentUser.Id, ct);
        if (await db.Enrollments.AsNoTracking().AnyAsync(enrollment => enrollment.StudentId == currentUser.Id && enrollment.CourseId == course.Id, ct))
            throw ServiceException.Conflict(Resources.ErrorAlreadyEnrolled);

        Enrollment enrollment = new() {
            StudentId = currentUser.Id,
            CourseId = course.Id,
            EnrolledAtUtc = timeProvider.GetUtcNow().UtcDateTime
        };
        db.Enrollments.Add(enrollment);
        await db.SaveChangesAsync(ct);

        logger.StudentEnrolled(currentUser.Id, course.Id, enrollment.Id);
        return enrollment.Id;
    }

    public async Task<uint> ForceEnrollIntoCourseAsync(ForceEnrollmentRequestDto request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageAsync(request.CourseId, ct);
        await EnsureStudentAsync(request.StudentId, ct);

        if (await db.Enrollments.AsNoTracking().AnyAsync(enrollment => enrollment.StudentId == request.StudentId && enrollment.CourseId == request.CourseId, ct))
            throw ServiceException.Conflict(Resources.ErrorAlreadyEnrolledForce);

        Enrollment enrollment = new() {
            StudentId = request.StudentId,
            CourseId = request.CourseId,
            EnrolledAtUtc = timeProvider.GetUtcNow().UtcDateTime
        };
        db.Enrollments.Add(enrollment);
        await db.SaveChangesAsync(ct);

        logger.StudentForceEnrolled(currentUser.Id, request.StudentId, request.CourseId, enrollment.Id);
        return enrollment.Id;
    }

    public async Task UnenrollAsync(uint courseId, CancellationToken ct)
    {
        int deleted = await db.Enrollments
            .Where(enrollment => enrollment.StudentId == currentUser.Id && enrollment.CourseId == courseId)
            .ExecuteDeleteAsync(ct);
        if (deleted == 0)
            throw ServiceException.NotFound(Resources.ErrorEnrollmentNotFound);

        logger.StudentUnenrolled(currentUser.Id, courseId);
    }

    public async Task ForceUnenrollAsync(ForceEnrollmentRequestDto request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageAsync(request.CourseId, ct);

        int deleted = await db.Enrollments
            .Where(enrollment => enrollment.StudentId == request.StudentId && enrollment.CourseId == request.CourseId)
            .ExecuteDeleteAsync(ct);
        if (deleted == 0)
            throw ServiceException.NotFound(Resources.ErrorEnrollmentNotFound);

        logger.StudentForceUnenrolled(currentUser.Id, request.StudentId, request.CourseId);
    }

    private async Task EnsureStudentAsync(uint userId, CancellationToken ct)
    {
        var role = await db.Users.AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => (UserRole?)user.Role)
            .FirstOrDefaultAsync(ct);
        if (!role.HasValue)
            throw ServiceException.NotFound(Resources.ErrorUserNotFound);
        if (role != UserRole.Student)
            throw ServiceException.BadRequest(Resources.ErrorOnlyStudentsCanEnroll);
    }
}