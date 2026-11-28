using Backend.Data;
using Backend.Exceptions;
using Backend.Logging;
using Backend.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Backend.Services;

internal static class CourseAuthorization {
    public async static Task EnsureCanManageCourseAsync(AppDbContext dbContext, uint courseId, uint userId, CancellationToken ct, ILogger? logger = null)
    {
        var check = await dbContext.Users.AsNoTracking()
                        .Where(u => u.Id == userId)
                        .Select(u => new {
                            CourseExists = dbContext.Courses.Any(c => c.Id == courseId),
                            CanManage = u.Role == UserRole.Admin
                                        || u.Role == UserRole.Instructor && dbContext.Courses.Any(c => c.Id == courseId && c.Instructors.Any(i => i.Id == userId))
                        })
                        .FirstOrDefaultAsync(ct)
                    ?? throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        if (!check.CourseExists)
            throw ServiceException.NotFound(Resources.ErrorCourseNotFound);

        if (!check.CanManage)
        {
            logger?.CourseManagementDenied(userId, courseId);
            throw ServiceException.Forbidden(Resources.ErrorCourseManagementForbidden);
        }
    }

    public async static Task EnsureCanAccessCourseAsync(AppDbContext dbContext, uint courseId, uint userId, CancellationToken ct, ILogger? logger = null)
    {
        var check = await dbContext.Users.AsNoTracking()
                        .Where(u => u.Id == userId)
                        .Select(u => new {
                            CourseExists = dbContext.Courses.Any(c => c.Id == courseId),
                            HasCourseAccess = u.Role == UserRole.Admin
                                              || u.Role == UserRole.Instructor && dbContext.Courses.Any(c => c.Id == courseId && c.Instructors.Any(i => i.Id == userId))
                                              || u.Role == UserRole.Student && dbContext.Enrollments.Any(e => e.CourseId == courseId && e.StudentId == userId)
                        })
                        .FirstOrDefaultAsync(ct)
                    ?? throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        if (!check.CourseExists)
            throw ServiceException.NotFound(Resources.ErrorCourseNotFound);

        if (!check.HasCourseAccess)
        {
            logger?.CourseAccessDenied(userId, courseId);
            throw ServiceException.Forbidden(Resources.ErrorCourseAccessDenied);
        }
    }
}