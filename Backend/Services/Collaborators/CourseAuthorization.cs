using Backend.Data;
using Backend.Exceptions;
using Backend.Extensions;
using Backend.Logging;
using Backend.Models.Entities;
using Backend.Services.Collaborators.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Backend.Services.Collaborators;

public sealed class CourseAuthorization(AppDbContext db, ICurrentUser currentUser, ILogger<CourseAuthorization> logger) : ICourseAuthorization {
    public Task<CourseAuthorizationResult> CheckAccessAsync(uint courseId, CancellationToken ct) => CheckCourseAuthorizationAsync(courseId, false, ct);

    public Task<CourseAuthorizationResult> CheckManageAsync(uint courseId, CancellationToken ct) => CheckCourseAuthorizationAsync(courseId, true, ct);

    public Task EnsureCanAccessAsync(uint courseId, CancellationToken ct) => EnsureCoursePermissionAsync(courseId, false, ct);

    public Task EnsureCanManageAsync(uint courseId, CancellationToken ct) => EnsureCoursePermissionAsync(courseId, true, ct);

    public Task EnsureCanAccessSectionAsync(uint sectionId, CancellationToken ct)
    {
        var query = db.Sections.AsNoTracking()
            .Where(section => section.Id == sectionId)
            .Select(section => (uint?)section.CourseId);
        return EnsureCanAccessResourceAsync(query, Resources.ErrorSectionNotFound, ct);
    }

    public Task EnsureCanManageSectionAsync(uint sectionId, CancellationToken ct)
    {
        var query = db.Sections.AsNoTracking()
            .Where(section => section.Id == sectionId)
            .Select(section => (uint?)section.CourseId);
        return EnsureCanManageResourceAsync(query, Resources.ErrorSectionNotFound, ct);
    }

    public Task EnsureCanAccessLessonAsync(uint lessonId, CancellationToken ct)
    {
        var query = db.Lessons.AsNoTracking()
            .Where(lesson => lesson.Id == lessonId)
            .Select(lesson => (uint?)lesson.Section.CourseId);
        return EnsureCanAccessResourceAsync(query, Resources.ErrorLessonNotFound, ct);
    }

    public Task EnsureCanManageLessonAsync(uint lessonId, CancellationToken ct)
    {
        var query = db.Lessons.AsNoTracking()
            .Where(lesson => lesson.Id == lessonId)
            .Select(lesson => (uint?)lesson.Section.CourseId);
        return EnsureCanManageResourceAsync(query, Resources.ErrorLessonNotFound, ct);
    }

    public Task EnsureCanManageQuizAsync(uint quizId, CancellationToken ct)
    {
        var query = db.Quizzes.AsNoTracking()
            .Where(quiz => quiz.Id == quizId)
            .Select(quiz => (uint?)quiz.Section.CourseId);
        return EnsureCanManageResourceAsync(query, Resources.ErrorQuizNotFound, ct);
    }

    public Task EnsureCanManageQuestionAsync(uint questionId, CancellationToken ct)
    {
        var query = db.Questions.AsNoTracking()
            .Where(question => question.Id == questionId)
            .Select(question => (uint?)question.Quiz.Section.CourseId);
        return EnsureCanManageResourceAsync(query, Resources.ErrorQuestionNotFound, ct);
    }

    public async Task EnsureSectionBelongsToCourseAsync(uint sectionId, uint courseId, CancellationToken ct)
    {
        bool belongsToCourse = await db.Sections.AsNoTracking()
            .AnyAsync(section => section.Id == sectionId && section.CourseId == courseId, ct);
        if (!belongsToCourse)
            throw ServiceException.NotFound(Resources.ErrorSectionNotFound);
    }

    public async Task EnsureQuizBelongsToCourseAsync(uint quizId, uint courseId, CancellationToken ct)
    {
        bool belongsToCourse = await db.Quizzes.AsNoTracking()
            .AnyAsync(quiz => quiz.Id == quizId && quiz.Section.CourseId == courseId, ct);
        if (!belongsToCourse)
            throw ServiceException.NotFound(Resources.ErrorQuizNotFound);
    }

    private async Task<CourseAuthorizationResult> CheckCourseAuthorizationAsync(uint courseId, bool canManage, CancellationToken ct)
    {
        var check = await db.Users.AsNoTracking()
            .Where(user => user.Id == currentUser.Id)
            .Select(user => new {
                user.Role,
                CourseExists = db.Courses.Any(course => course.Id == courseId),
                IsInstructor = db.Courses.Any(course => course.Id == courseId && course.Instructors.Any(instructor => instructor.Id == currentUser.Id)),
                IsEnrolledStudent = db.Enrollments.Any(enrollment => enrollment.CourseId == courseId && enrollment.StudentId == currentUser.Id)
            })
            .FirstOrDefaultAsync(ct);

        if (check is null)
            return CourseAuthorizationResult.UserNotFound;
        if (!check.CourseExists)
            return CourseAuthorizationResult.CourseNotFound;

        return HasPermission(check.Role, check.IsInstructor, check.IsEnrolledStudent, canManage)
            ? CourseAuthorizationResult.Allowed
            : CourseAuthorizationResult.Forbidden;
    }

    private async Task EnsureCanAccessResourceAsync(IQueryable<uint?> courseIdQuery, string notFoundMessage, CancellationToken ct) => await EnsureCanResourceAsync(courseIdQuery, notFoundMessage, false, ct);

    private async Task EnsureCanManageResourceAsync(IQueryable<uint?> courseIdQuery, string notFoundMessage, CancellationToken ct) => await EnsureCanResourceAsync(courseIdQuery, notFoundMessage, true, ct);

    private async Task EnsureCanResourceAsync(IQueryable<uint?> courseIdQuery, string notFoundMessage, bool canManage, CancellationToken ct)
    {
        var check = await courseIdQuery.SelectMany(courseId => db.Users.AsNoTracking()
                    .Where(user => user.Id == currentUser.Id)
                    .DefaultIfEmpty(),
                (courseId, user) => new {
                    CourseId = courseId,
                    UserId = user == null ? (uint?)null : user.Id,
                    Role = user == null ? (UserRole?)null : user.Role,
                    CourseExists = courseId.HasValue && db.Courses.Any(course => course.Id == courseId.Value),
                    IsInstructor = courseId.HasValue && db.Courses.Any(course => course.Id == courseId.Value && course.Instructors.Any(instructor => instructor.Id == currentUser.Id)),
                    IsEnrolledStudent = courseId.HasValue && db.Enrollments.Any(enrollment => enrollment.CourseId == courseId.Value && enrollment.StudentId == currentUser.Id)
                })
            .FirstOrDefaultAsync(ct);

        if (check is null)
            throw ServiceException.NotFound(notFoundMessage);
        if (check.UserId is null)
            throw ServiceException.NotFound(Resources.ErrorUserNotFound);
        if (!check.CourseExists || check.CourseId is null)
            throw ServiceException.NotFound(Resources.ErrorCourseNotFound);

        if (HasPermission(check.Role, check.IsInstructor, check.IsEnrolledStudent, canManage))
            return;

        if (canManage)
        {
            logger.CourseManagementDenied(currentUser.Id, check.CourseId.Value);
            throw ServiceException.Forbidden(Resources.ErrorCourseManagementForbidden);
        }

        logger.CourseAccessDenied(currentUser.Id, check.CourseId.Value);
        throw ServiceException.Forbidden(Resources.ErrorCourseAccessDenied);
    }

    private async Task EnsureCoursePermissionAsync(uint courseId, bool canManage, CancellationToken ct)
    {
        var result = canManage
            ? await CheckManageAsync(courseId, ct)
            : await CheckAccessAsync(courseId, ct);

        switch (result)
        {
            case CourseAuthorizationResult.UserNotFound:
                throw ServiceException.NotFound(Resources.ErrorUserNotFound);

            case CourseAuthorizationResult.CourseNotFound:
                throw ServiceException.NotFound(Resources.ErrorCourseNotFound);

            case CourseAuthorizationResult.Forbidden:
                if (canManage)
                {
                    logger.CourseManagementDenied(currentUser.Id, courseId);
                    throw ServiceException.Forbidden(Resources.ErrorCourseManagementForbidden);
                }

                logger.CourseAccessDenied(currentUser.Id, courseId);
                throw ServiceException.Forbidden(Resources.ErrorCourseAccessDenied);

            case CourseAuthorizationResult.Allowed:
                return;

            default:
                string errorMessage = canManage
                    ? Resources.ErrorUnexpectedCourseManagementAuthorizationResult
                    : Resources.ErrorUnexpectedCourseAccessAuthorizationResult;
                throw new ArgumentOutOfRangeException(nameof(courseId), courseId, errorMessage);
        }
    }

    private static bool HasPermission(UserRole? role, bool isInstructor, bool isEnrolledStudent, bool canManage) =>
        role == UserRole.Admin
        || role == UserRole.Instructor && isInstructor
        || !canManage && role == UserRole.Student && isEnrolledStudent;
}