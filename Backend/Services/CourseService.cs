using Backend.Exceptions;
using Backend.Extensions;
using Backend.Logging;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;
using Backend.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Backend.Services;

public class CourseService(ServiceContext<CourseService> ctx) : ICourseService {
    public async Task<CourseResponseDto> GetByIdAsync(uint id, CancellationToken ct)
    {
        bool hasAccess = true;
        try
        {
            await CourseAuthorization.EnsureCanAccessCourseAsync(ctx.Db, id, ctx.AuthUserId, ctx.Logger, ct);
        }
        catch (ServiceException ex)
        {
            if (ex.StatusCode != 403)
                throw;

            hasAccess = false;
        }

        var course = await ctx.Db.Courses.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new CourseResponseDto(x.Id, x.Title, x.Description, hasAccess))
            .FirstOrDefaultAsync(ct);

        return course ?? throw ServiceException.NotFound(Resources.ErrorCourseNotFound);
    }

    public async Task<(CourseResponseDto[] Courses, Metadata Metadata)> GetAsync(RequestQuery requestDto, CancellationToken ct)
    {
        var (courses, paginationMetadata) = await ctx.Db.Courses.AsNoTracking()
            .Filter(requestDto.Filters)
            .OrderByProperty(requestDto.Sorting)
            .Select(x => new CourseResponseDto(x.Id, x.Title, x.Description, true))
            .ToPagedResultAsync(requestDto, ctx.MaxUnpagedItems, ct);

        return (courses, new Metadata(paginationMetadata, requestDto));
    }

    public async Task<(CourseThumbnailResponseDto[] Courses, Metadata Metadata)> GetCourseThumbnailsAsync(CourseThumbnailRequestDto requestDto, CancellationToken ct)
    {
        var (rawCourses, paginationMetadata) = await ctx.Db.Courses.AsNoTracking()
            .Filter(requestDto.Filters)
            .OrderByProperty(requestDto.Sorting)
            .Select(x => new { x.Id, x.Title, x.Description })
            .ToPagedResultAsync(requestDto, ctx.MaxUnpagedItems, ct);

        uint[] pageCourseIds = [.. rawCourses.Select(x => x.Id)];

        var enrolledCourseIds = pageCourseIds.Length > 0
            ? (await ctx.Db.Enrollments.AsNoTracking()
                .Where(x => x.StudentId == ctx.AuthUserId && pageCourseIds.AsEnumerable().Contains(x.CourseId))
                .Select(x => x.CourseId)
                .ToListAsync(ct))
            .ToHashSet()
            : [];

        bool hasMaxLength = requestDto.MaxDescriptionLength is >= 0;
        int maxLength = requestDto.MaxDescriptionLength ?? 0;

        var thumbnails = rawCourses.Select(x => new CourseThumbnailResponseDto(
            x.Id,
            x.Title,
            hasMaxLength && x.Description.Length > maxLength ? string.Concat(x.Description.AsSpan(0, maxLength), "...") : x.Description,
            enrolledCourseIds.Contains(x.Id)
        )).ToArray();

        return (thumbnails, new Metadata(paginationMetadata, requestDto));
    }

    public async Task<uint> CreateAsync(CourseCreateRequestDto requestDto, CancellationToken ct)
    {
        var role = await ctx.Db.Users.AsNoTracking()
                       .Where(candidate => candidate.Id == ctx.AuthUserId)
                       .Select(candidate => (UserRole?)candidate.Role)
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        if (role is not (UserRole.Admin or UserRole.Instructor))
            throw ServiceException.Forbidden(Resources.ErrorCreateCourseForbidden);

        Course course = new() {
            AccessKey = requestDto.AccessKey,
            Description = requestDto.Description,
            Title = requestDto.Title
        };

        if (role == UserRole.Instructor)
        {
            var instructor = ctx.Db.Users.Local.FirstOrDefault(u => u.Id == ctx.AuthUserId);
            if (instructor is null)
            {
                instructor = new User { Id = ctx.AuthUserId };
                ctx.Db.Attach(instructor);
            }

            course.Instructors.Add(instructor);
        }

        ctx.Db.Courses.Add(course);
        await ctx.Db.SaveChangesAsync(ct);

        ctx.Logger.CourseCreated(ctx.AuthUserId, course.Id);
        return course.Id;
    }

    public async Task RemoveAsync(uint id, CancellationToken ct)
    {
        await CourseAuthorization.EnsureCanManageCourseAsync(ctx.Db, id, ctx.AuthUserId, ctx.Logger, ct);
        await ctx.Db.Courses.Where(c => c.Id == id).ExecuteDeleteAsync(ct);

        ctx.Logger.CourseDeleted(ctx.AuthUserId, id);
    }

    public async Task UpdateInstructorsAsync(uint id, CourseUpdateInstructorsRequestDto requestDto, CancellationToken ct)
    {
        await CourseAuthorization.EnsureCanManageCourseAsync(ctx.Db, id, ctx.AuthUserId, ctx.Logger, ct);

        var course = await ctx.Db.Courses
                         .Include(c => c.Instructors)
                         .FirstOrDefaultAsync(c => c.Id == id, ct)
                     ?? throw ServiceException.NotFound(Resources.ErrorCourseNotFound);

        uint[] distinctInstructorIds = [.. requestDto.InstructorIds.Distinct()];
        var instructors = distinctInstructorIds.Length > 0
            ? await ctx.Db.Users
                .Where(x => distinctInstructorIds.AsEnumerable().Contains(x.Id) && (x.Role == UserRole.Instructor || x.Role == UserRole.Admin))
                .ToListAsync(ct)
            : [];

        if (instructors.Count != distinctInstructorIds.Length)
        {
            ctx.Logger.InvalidCourseInstructorsUpdate(ctx.AuthUserId, id);
            throw ServiceException.BadRequest(Resources.ErrorUserNotFound);
        }

        course.Instructors.Clear();
        foreach (var instructor in instructors)
            course.Instructors.Add(instructor);

        await ctx.Db.SaveChangesAsync(ct);
        ctx.Logger.CourseInstructorsUpdated(ctx.AuthUserId, id, instructors.Count);
    }

    public async Task UpdateAsync(uint id, CourseUpdateRequestDto requestDto, CancellationToken ct)
    {
        await CourseAuthorization.EnsureCanManageCourseAsync(ctx.Db, id, ctx.AuthUserId, ctx.Logger, ct);
        await ctx.Db.Courses.Where(c => c.Id == id)
            .ExecuteUpdateAsync(setters => setters
                    .SetProperty(c => c.Title, requestDto.Title)
                    .SetProperty(c => c.Description, requestDto.Description)
                    .SetProperty(c => c.AccessKey, requestDto.AccessKey),
                ct);

        ctx.Logger.CourseUpdated(ctx.AuthUserId, id);
    }

    public async Task<(CourseResponseDto[] Courses, Metadata Metadata)> GetManageableCoursesAsync(RequestQuery request, CancellationToken ct)
    {
        var role = await ctx.Db.Users.AsNoTracking()
                       .Where(user => user.Id == ctx.AuthUserId)
                       .Select(user => (UserRole?)user.Role)
                       .FirstOrDefaultAsync(ct)
                   ?? throw ServiceException.NotFound(Resources.ErrorUserNotFound);

        var query = ctx.Db.Courses.AsNoTracking();

        if (role != UserRole.Admin)
            query = query.Where(course => course.Instructors.Any(instructor => instructor.Id == ctx.AuthUserId));

        var (courses, metadata) = await query.Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .Select(course => new CourseResponseDto(course.Id, course.Title, course.Description, true))
            .ToPagedResultAsync(request, ctx.MaxUnpagedItems, ct);

        return (courses, new Metadata(metadata, request));
    }

    public async Task<(CourseInstructorResponseDto[] Instructors, Metadata Metadata)> GetInstructorsAsync(uint id, RequestQuery request, CancellationToken ct)
    {
        if (!await ctx.Db.Courses.AsNoTracking().AnyAsync(course => course.Id == id, ct))
            throw ServiceException.NotFound(Resources.ErrorCourseNotFound);

        var (instructors, metadata) = await ctx.Db.Courses.AsNoTracking()
            .Where(course => course.Id == id)
            .SelectMany(course => course.Instructors.OrderBy(instructor => instructor.Id)
                .Select(instructor => new CourseInstructorResponseDto(instructor.Id, instructor.Username)))
            .ToPagedResultAsync(request, ctx.MaxUnpagedItems, ct);

        return (instructors, new Metadata(metadata, request));
    }

    public async Task<(SectionResponseDto[] Sections, Metadata Metadata)> GetSectionsAsync(uint id, RequestQuery request, CancellationToken ct)
    {
        await CourseAuthorization.EnsureCanAccessCourseAsync(ctx.Db, id, ctx.AuthUserId, ctx.Logger, ct);

        var (sections, metadata) = await ctx.Db.Sections.AsNoTracking()
            .Where(section => section.CourseId == id)
            .OrderBy(section => section.Order)
            .ThenBy(section => section.Id)
            .Select(section => new SectionResponseDto(section.Id, section.Title, section.Order, section.CourseId))
            .ToPagedResultAsync(request, ctx.MaxUnpagedItems, ct);

        return (sections, new Metadata(metadata, request));
    }
}