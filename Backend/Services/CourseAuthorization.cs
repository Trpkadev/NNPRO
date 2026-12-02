using Backend.Data;
using Backend.Exceptions;
using Backend.Logging;
using Backend.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Backend.Services;

internal static class CourseAuthorization {
    public enum AccessResult {
        Allowed,
        UserNotFound,
        CourseNotFound,
        Forbidden
    }

    public async static Task<AccessResult> CheckAccessAsync(AppDbContext dbContext, uint courseId, uint userId, CancellationToken ct)
    {
        var check = await dbContext.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new {
                CourseExists = dbContext.Courses.Any(c => c.Id == courseId),
                HasCourseAccess = u.Role == UserRole.Admin
                                  || u.Role == UserRole.Instructor && dbContext.Courses.Any(c => c.Id == courseId && c.Instructors.Any(i => i.Id == userId))
                                  || u.Role == UserRole.Student && dbContext.Enrollments.Any(e => e.CourseId == courseId && e.StudentId == userId)
            })
            .FirstOrDefaultAsync(ct);

        if (check is null)
            return AccessResult.UserNotFound;
        if (!check.CourseExists)
            return AccessResult.CourseNotFound;

        return check.HasCourseAccess ? AccessResult.Allowed : AccessResult.Forbidden;
    }

    public async static Task<AccessResult> CheckManageAsync(AppDbContext dbContext, uint courseId, uint userId, CancellationToken ct)
    {
        var check = await dbContext.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new {
                CourseExists = dbContext.Courses.Any(c => c.Id == courseId),
                CanManage = u.Role == UserRole.Admin
                            || u.Role == UserRole.Instructor && dbContext.Courses.Any(c => c.Id == courseId && c.Instructors.Any(i => i.Id == userId))
            })
            .FirstOrDefaultAsync(ct);

        if (check is null)
            return AccessResult.UserNotFound;
        if (!check.CourseExists)
            return AccessResult.CourseNotFound;

        return check.CanManage ? AccessResult.Allowed : AccessResult.Forbidden;
    }

    public async static Task EnsureCanManageCourseAsync(AppDbContext dbContext, uint courseId, uint userId, ILogger logger, CancellationToken ct)
    {
        var result = await CheckManageAsync(dbContext, courseId, userId, ct);
        if (result == AccessResult.UserNotFound)
            throw ServiceException.NotFound(Resources.ErrorUserNotFound);
        if (result == AccessResult.CourseNotFound)
            throw ServiceException.NotFound(Resources.ErrorCourseNotFound);

        if (result == AccessResult.Forbidden)
        {
            logger.CourseManagementDenied(userId, courseId);
            throw ServiceException.Forbidden(Resources.ErrorCourseManagementForbidden);
        }
    }

    public async static Task EnsureCanAccessCourseAsync(AppDbContext dbContext, uint courseId, uint userId, ILogger logger, CancellationToken ct)
    {
        var result = await CheckAccessAsync(dbContext, courseId, userId, ct);
        if (result == AccessResult.UserNotFound)
            throw ServiceException.NotFound(Resources.ErrorUserNotFound);
        if (result == AccessResult.CourseNotFound)
            throw ServiceException.NotFound(Resources.ErrorCourseNotFound);

        if (result == AccessResult.Forbidden)
        {
            logger.CourseAccessDenied(userId, courseId);
            throw ServiceException.Forbidden(Resources.ErrorCourseAccessDenied);
        }
    }
}