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

public sealed class EnrollmentService(AppDbContext db, ICurrentUser currentUser, IPaginationPolicy paginationPolicy, IHasher hasher, ILogger<EnrollmentService> logger, TimeProvider timeProvider, ICourseAuthorization courseAuthorization) : IEnrollmentService {
    public async Task<(EnrolledStudentResponseDto[] Users, Metadata Metadata)> GetEnrolledUsersAsync(uint id, RequestQuery request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageAsync(id, ct);

        uint totalLessons = (uint)await db.Lessons.AsNoTracking()
            .CountAsync(lesson => lesson.Section.CourseId == id, ct);

        var (rawUsers, metadata) = await db.Enrollments.AsNoTracking()
            .Where(enrollment => enrollment.CourseId == id)
            .Select(enrollment => new {
                enrollment.Student.Id,
                enrollment.Student.Username,
                enrollment.Student.Email,
                enrollment.EnrolledAtUtc,
                CompletedLessons = (uint)db.StudentLessonProgresses.Count(progress => progress.StudentId == enrollment.StudentId && progress.IsCompleted && progress.Lesson.Section.CourseId == id)
            })
            .Select(item => new {
                item.Id,
                item.Username,
                item.Email,
                item.EnrolledAtUtc,
                item.CompletedLessons,
                TotalLessons = totalLessons,
                ProgressPercent = Math.Round(totalLessons == 0 ? 0m : (decimal)item.CompletedLessons * 100 / totalLessons, 2)
            })
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        EnrolledStudentResponseDto[] users = [
            .. rawUsers.Select(user => new EnrolledStudentResponseDto(
                user.Id,
                user.Username,
                user.Email,
                user.EnrolledAtUtc,
                user.CompletedLessons,
                user.TotalLessons,
                user.ProgressPercent))
        ];
        return (users, new Metadata(metadata, request));
    }

    public async Task<uint> EnrollIntoCourseAsync(EnrollmentRequestDto request, CancellationToken ct)
    {
        var state = await db.Courses.AsNoTracking()
                        .Where(candidate => candidate.Id == request.CourseId)
                        .Select(candidate => new {
                            candidate.Id,
                            candidate.AccessKey,
                            UserRole = db.Users.Where(user => user.Id == currentUser.Id)
                                .Select(user => (UserRole?)user.Role)
                                .FirstOrDefault(),
                            IsAlreadyEnrolled = db.Enrollments.Any(enrollment => enrollment.StudentId == currentUser.Id && enrollment.CourseId == candidate.Id)
                        })
                        .FirstOrDefaultAsync(ct)
                    ?? throw ServiceException.NotFound(Resources.ErrorCourseNotFound);

        if (state.AccessKey is not null)
        {
            if (request.AccessKey is null)
            {
                logger.InvalidCourseAccessKey(currentUser.Id, state.Id);
                throw ServiceException.Forbidden(Resources.ErrorCourseAccessKeyInvalid);
            }

            var hashResult = await hasher.VerifyAsync(request.AccessKey, state.AccessKey, ct);

            switch (hashResult)
            {
                case HashCheckResult.Failed:
                    logger.InvalidCourseAccessKey(currentUser.Id, state.Id);
                    throw ServiceException.Forbidden(Resources.ErrorCourseAccessKeyInvalid);

                case HashCheckResult.SuccessRehashNeeded:
                    string rehashedKey = await hasher.HashAsync(request.AccessKey, ct);
                    await db.Courses.Where(c => c.Id == request.CourseId)
                        .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.AccessKey, rehashedKey), ct);
                    break;

                case HashCheckResult.Success:
                    break;

                default:
                    throw ServiceException.BadRequest(Resources.ErrorHashResultTypeInvalid);
            }

            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        if (!state.UserRole.HasValue)
            throw ServiceException.NotFound(Resources.ErrorUserNotFound);
        if (state.UserRole != UserRole.Student)
            throw ServiceException.BadRequest(Resources.ErrorOnlyStudentsCanEnroll);
        if (state.IsAlreadyEnrolled)
            throw ServiceException.Conflict(Resources.ErrorAlreadyEnrolled);

        Enrollment enrollment = new() {
            StudentId = currentUser.Id,
            CourseId = state.Id,
            EnrolledAtUtc = timeProvider.GetUtcNow().UtcDateTime
        };

        try
        {
            db.Enrollments.Add(enrollment);
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            throw ServiceException.Conflict(Resources.ErrorAlreadyEnrolled);
        }

        logger.StudentEnrolled(currentUser.Id, state.Id, enrollment.Id);
        return enrollment.Id;
    }

    public async Task<uint> ForceEnrollIntoCourseAsync(ForceEnrollmentRequestDto request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageAsync(request.CourseId, ct);

        var studentState = await db.Users.AsNoTracking()
                               .Where(user => user.Id == request.StudentId)
                               .Select(user => new {
                                   user.Role,
                                   IsAlreadyEnrolled = db.Enrollments.Any(enrollment => enrollment.StudentId == request.StudentId && enrollment.CourseId == request.CourseId)
                               })
                               .FirstOrDefaultAsync(ct)
                           ?? throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        if (studentState.Role != UserRole.Student)
            throw ServiceException.BadRequest(Resources.ErrorOnlyStudentsCanEnroll);
        if (studentState.IsAlreadyEnrolled)
            throw ServiceException.Conflict(Resources.ErrorAlreadyEnrolledForce);

        Enrollment enrollment = new() {
            StudentId = request.StudentId,
            CourseId = request.CourseId,
            EnrolledAtUtc = timeProvider.GetUtcNow().UtcDateTime
        };

        try
        {
            db.Enrollments.Add(enrollment);
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            throw ServiceException.Conflict(Resources.ErrorAlreadyEnrolledForce);
        }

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
}