using Backend.Data;
using Backend.Exceptions;
using Backend.Extensions;
using Backend.Logging;
using Backend.Models.Entities;
using Backend.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Backend.Services;

public sealed class CourseAuthorization(AppDbContext db, ICurrentUser currentUser, ILogger<CourseAuthorization> logger) : ICourseAuthorization {
    public async Task<CourseAuthorizationResult> CheckAccessAsync(uint courseId, CancellationToken ct)
    {
        var check = await db.Users.AsNoTracking()
            .Where(user => user.Id == currentUser.Id)
            .Select(user => new {
                CourseExists = db.Courses.Any(course => course.Id == courseId),
                HasCourseAccess =
                    user.Role == UserRole.Admin
                    || user.Role == UserRole.Instructor
                    && db.Courses.Any(course =>
                        course.Id == courseId
                        && course.Instructors.Any(instructor => instructor.Id == currentUser.Id))
                    || user.Role == UserRole.Student
                    && db.Enrollments.Any(enrollment =>
                        enrollment.CourseId == courseId
                        && enrollment.StudentId == currentUser.Id)
            })
            .FirstOrDefaultAsync(ct);

        if (check is null)
            return CourseAuthorizationResult.UserNotFound;
        if (!check.CourseExists)
            return CourseAuthorizationResult.CourseNotFound;

        return check.HasCourseAccess ? CourseAuthorizationResult.Allowed : CourseAuthorizationResult.Forbidden;
    }

    public async Task<CourseAuthorizationResult> CheckManageAsync(uint courseId, CancellationToken ct)
    {
        var check = await db.Users.AsNoTracking()
            .Where(user => user.Id == currentUser.Id)
            .Select(user => new {
                CourseExists = db.Courses.Any(course => course.Id == courseId),
                CanManage =
                    user.Role == UserRole.Admin
                    || user.Role == UserRole.Instructor
                    && db.Courses.Any(course =>
                        course.Id == courseId
                        && course.Instructors.Any(instructor => instructor.Id == currentUser.Id))
            })
            .FirstOrDefaultAsync(ct);

        if (check is null)
            return CourseAuthorizationResult.UserNotFound;
        if (!check.CourseExists)
            return CourseAuthorizationResult.CourseNotFound;

        return check.CanManage ? CourseAuthorizationResult.Allowed : CourseAuthorizationResult.Forbidden;
    }

    public async Task EnsureCanAccessAsync(uint courseId, CancellationToken ct)
    {
        var result = await CheckAccessAsync(courseId, ct);
        switch (result)
        {
            case CourseAuthorizationResult.UserNotFound:
                throw ServiceException.NotFound(Resources.ErrorUserNotFound);

            case CourseAuthorizationResult.CourseNotFound:
                throw ServiceException.NotFound(Resources.ErrorCourseNotFound);

            case CourseAuthorizationResult.Forbidden:
                logger.CourseAccessDenied(currentUser.Id, courseId);
                throw ServiceException.Forbidden(Resources.ErrorCourseAccessDenied);

            case CourseAuthorizationResult.Allowed:
                return;

            default:
                throw new ArgumentOutOfRangeException(nameof(courseId), courseId, Resources.ErrorUnexpectedCourseAccessAuthorizationResult);
        }
    }

    public async Task EnsureCanManageAsync(uint courseId, CancellationToken ct)
    {
        var result = await CheckManageAsync(courseId, ct);
        switch (result)
        {
            case CourseAuthorizationResult.UserNotFound:
                throw ServiceException.NotFound(Resources.ErrorUserNotFound);

            case CourseAuthorizationResult.CourseNotFound:
                throw ServiceException.NotFound(Resources.ErrorCourseNotFound);

            case CourseAuthorizationResult.Forbidden:
                logger.CourseManagementDenied(currentUser.Id, courseId);
                throw ServiceException.Forbidden(Resources.ErrorCourseManagementForbidden);

            case CourseAuthorizationResult.Allowed:
                return;

            default:
                throw new ArgumentOutOfRangeException(nameof(courseId), courseId, Resources.ErrorUnexpectedCourseManagementAuthorizationResult);
        }
    }
}