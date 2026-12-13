using System.Data;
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

public sealed class AdminService(AppDbContext db, ICurrentUser currentUser, ILogger<AdminService> logger, TimeProvider timeProvider, IUserService userService, IAdminSessionService adminSessionService) : IAdminService {
    public async Task<AdminUserDetailsDto> GetUserAsync(uint userId, CancellationToken ct)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var user = await db.Users.AsNoTracking()
                       .Where(candidate => candidate.Id == userId)
                       .Select(candidate => new {
                           candidate.Id,
                           candidate.Username,
                           candidate.Email,
                           candidate.Role,
                           EnrollmentCount = candidate.Enrollments.Count,
                           LessonProgressCount = candidate.LessonProgresses.Count(progress => progress.IsCompleted),
                           QuizAttemptCount = candidate.QuizAttempts.Count
                       })
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        var sessions = await db.RefreshTokens.AsNoTracking()
            .Where(token => token.UserId == userId && token.RevokedAtUtc == null && token.ExpiresAtUtc > nowUtc)
            .OrderByDescending(token => token.CreatedAtUtc)
            .Select(token => new AdminSessionResponseDto {
                SessionId = token.TokenFamilyId,
                DeviceName = token.DeviceName,
                UserAgent = token.UserAgent,
                CreatedByIp = token.CreatedByIp,
                CreatedAtUtc = token.CreatedAtUtc,
                ExpiresAtUtc = token.ExpiresAtUtc
            })
            .ToArrayAsync(ct);

        var rawEnrolledCourses = await db.Enrollments.AsNoTracking()
            .Where(enrollment => enrollment.StudentId == userId)
            .OrderBy(enrollment => enrollment.CourseId)
            .Select(enrollment => new {
                enrollment.CourseId,
                enrollment.Course.Title,
                CompletedLessons = (uint)db.StudentLessonProgresses.Count(progress =>
                    progress.StudentId == userId
                    && progress.IsCompleted
                    && progress.Lesson.Section.CourseId == enrollment.CourseId),
                TotalLessons = (uint)db.Lessons.Count(lesson => lesson.Section.CourseId == enrollment.CourseId)
            })
            .ToListAsync(ct);

        AdminUserCourseSummaryDto[] enrolledCourses = [
            .. rawEnrolledCourses.Select(course => new AdminUserCourseSummaryDto {
                Id = course.CourseId,
                Title = course.Title,
                CompletedLessons = course.CompletedLessons,
                TotalLessons = course.TotalLessons,
                ProgressPercent = course.TotalLessons == 0 ? 0m : Math.Round((decimal)course.CompletedLessons * 100 / course.TotalLessons, 2)
            })
        ];

        return new AdminUserDetailsDto {
            Id = user.Id,
            Username = user.Username,
            Email = user.Email,
            Role = user.Role.ToString(),
            EnrollmentCount = user.EnrollmentCount,
            LessonProgressCount = user.LessonProgressCount,
            QuizAttemptCount = user.QuizAttemptCount,
            ActiveSessionCount = sessions.Length,
            Sessions = sessions,
            EnrolledCourses = enrolledCourses
        };
    }

    public async Task UpdateUserRoleAsync(uint userId, UserRole role, string? adminIp, CancellationToken ct)
    {
        if (!Enum.IsDefined(role))
            throw ServiceException.BadRequest(Resources.ErrorInvalidUserRole);

        var currentRole = await db.Users.Where(candidate => candidate.Id == userId)
                              .Select(candidate => (UserRole?)candidate.Role)
                              .FirstOrDefaultAsync(ct)
                          ?? throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        if (currentRole == role)
            return;

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var user = await db.Users.Include(candidate => candidate.TeachingCourses)
                       .FirstOrDefaultAsync(candidate => candidate.Id == userId, ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorUserNotFound);


        if (user.Role == UserRole.Admin && role != UserRole.Admin)
        {
            bool hasAnotherAdmin = await db.Users.AsNoTracking()
                .AnyAsync(candidate => candidate.Id != userId && candidate.Role == UserRole.Admin, ct);
            if (!hasAnotherAdmin)
                throw ServiceException.Conflict(Resources.ErrorLastAdminCannotBeRemoved);
        }

        if (role == UserRole.Student && user.TeachingCourses.Count > 0)
            user.TeachingCourses.Clear();

        var oldRole = user.Role;
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        user.Role = role;
        await db.RefreshTokens.Where(token => token.UserId == userId && token.RevokedAtUtc == null && token.ExpiresAtUtc > nowUtc)
            .ExecuteUpdateAsync(setters => setters
                    .SetProperty(token => token.RevokedAtUtc, nowUtc)
                    .SetProperty(token => token.RevokedByIp, adminIp)
                    .SetProperty(token => token.ReasonRevoked, "User role changed"),
                ct);

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        await adminSessionService.BlacklistAccessTokensOnRoleChangeAsync(userId, nowUtc, ct);
        logger.UserRoleUpdated(currentUser.Id, userId, oldRole, role);
    }

    public Task<(AdminSessionResponseDto[] Sessions, Metadata Metadata)> GetSessionsAsync(uint userId, RequestQuery query, CancellationToken ct) => adminSessionService.GetSessionsAsync(userId, query, ct);

    public async Task RevokeSessionAsync(uint userId, Guid sessionId, string? adminIp, CancellationToken ct)
    {
        bool revoked = await adminSessionService.RevokeSessionAsync(userId, sessionId, adminIp, ct);
        if (!revoked)
            throw ServiceException.NotFound(Resources.ErrorSessionNotFound);

        logger.UserSessionRevoked(currentUser.Id, userId, sessionId, adminIp);
    }

    public async Task RevokeAllSessionsAsync(uint userId, string? adminIp, CancellationToken ct)
    {
        if (!await adminSessionService.RevokeAllSessionsAsync(userId, adminIp, ct))
            throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        logger.AllUserSessionsRevoked(currentUser.Id, userId, adminIp);
    }

    public Task UpdateAsync(uint userId, AdminUpdateUserRequestDto request, CancellationToken ct) => userService.UpdateAsync(userId, request, ct);

    public Task DeleteAsync(uint userId, CancellationToken ct) => userService.DeleteAsync(userId, ct);
}