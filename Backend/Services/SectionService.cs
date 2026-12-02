using Backend.Data;
using Backend.Exceptions;
using Backend.Extensions;
using Backend.Logging;
using Backend.Models.DTOs.Request;
using Backend.Models.DTOs.Response;
using Backend.Models.Entities;
using Backend.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Backend.Services;

public class SectionService(AppDbContext db, ICurrentUser currentUser, IPaginationPolicy paginationPolicy, ILogger<SectionService> logger, ICourseAuthorization courseAuthorization) : ISectionService {
    public async Task<SectionResponseDto> GetByIdAsync(uint sectionId, CancellationToken ct)
    {
        var section = await db.Sections.AsNoTracking()
                          .Where(candidate => candidate.Id == sectionId)
                          .Select(candidate => new {
                              candidate.Id,
                              candidate.Title,
                              candidate.Order,
                              candidate.CourseId
                          })
                          .FirstOrDefaultAsync(ct)
                      ?? throw ServiceException.NotFound(Resources.ErrorSectionNotFound);

        await courseAuthorization.EnsureCanManageAsync(section.CourseId, ct);
        return new SectionResponseDto(section.Id, section.Title, section.Order, section.CourseId);
    }

    public async Task<(LessonResponseWrapperDto Lessons, Metadata Metadata)> GetLessonsAsync(uint sectionId, RequestQuery request, CancellationToken ct)
    {
        uint courseId = await db.Sections.AsNoTracking()
                            .Where(s => s.Id == sectionId)
                            .Select(s => (uint?)s.CourseId)
                            .FirstOrDefaultAsync(ct)
                        ?? throw ServiceException.NotFound(Resources.ErrorSectionNotFound);

        await courseAuthorization.EnsureCanAccessAsync(courseId, ct);

        var (lessons, metadata) = await db.Lessons.AsNoTracking()
            .Where(lesson => lesson.SectionId == sectionId)
            .OrderBy(lesson => lesson.Order)
            .ThenBy(lesson => lesson.Id)
            .Select(lesson => new LessonResponseDto(lesson.Id, lesson.Title, lesson.Content, lesson.VideoUrl, lesson.Order, lesson.SectionId))
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        uint completedLessons = (uint)await db.StudentLessonProgresses.AsNoTracking()
            .Where(progress => progress.StudentId == currentUser.Id && progress.IsCompleted && progress.Lesson.SectionId == sectionId)
            .CountAsync(ct);

        uint totalLessons = (uint)metadata.TotalItems;
        return (new LessonResponseWrapperDto(lessons, totalLessons, completedLessons), new Metadata(metadata, request));
    }

    public async Task<(QuizResponseDto[] Quizzes, Metadata Metadata)> GetQuizzesAsync(uint sectionId, RequestQuery request, CancellationToken ct)
    {
        uint courseId = await db.Sections.AsNoTracking()
                            .Where(s => s.Id == sectionId)
                            .Select(s => (uint?)s.CourseId)
                            .FirstOrDefaultAsync(ct)
                        ?? throw ServiceException.NotFound(Resources.ErrorSectionNotFound);

        await courseAuthorization.EnsureCanAccessAsync(courseId, ct);

        var (quizzes, metadata) = await db.Quizzes.AsNoTracking()
            .Where(quiz => quiz.SectionId == sectionId)
            .OrderBy(quiz => quiz.Id)
            .Select(quiz => new QuizResponseDto(quiz.Id, quiz.Title, quiz.MaxAttempts, quiz.TimeLimitSeconds, quiz.PassingThresholdPercent, quiz.SectionId))
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        return (quizzes, new Metadata(metadata, request));
    }

    public async Task<uint> CreateAsync(CreateSectionRequestDto request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanManageAsync(request.CourseId, ct);
        Section section = new() {
            Title = request.Title,
            Order = request.Order,
            CourseId = request.CourseId
        };
        db.Sections.Add(section);
        await db.SaveChangesAsync(ct);

        logger.SectionCreated(currentUser.Id, section.Id, section.CourseId);
        return section.Id;
    }

    public async Task UpdateAsync(uint sectionId, CreateSectionRequestDto request, CancellationToken ct)
    {
        var section = await db.Sections.FirstOrDefaultAsync(candidate => candidate.Id == sectionId, ct)
                      ?? throw ServiceException.NotFound(Resources.ErrorSectionNotFound);

        await courseAuthorization.EnsureCanManageAsync(section.CourseId, ct);
        if (section.CourseId != request.CourseId)
            await courseAuthorization.EnsureCanManageAsync(request.CourseId, ct);

        section.Title = request.Title;
        section.Order = request.Order;
        section.CourseId = request.CourseId;
        await db.SaveChangesAsync(ct);

        logger.SectionUpdated(currentUser.Id, section.Id, section.CourseId);
    }

    public async Task DeleteAsync(uint sectionId, CancellationToken ct)
    {
        var section = await db.Sections.AsNoTracking()
                          .Where(candidate => candidate.Id == sectionId)
                          .Select(candidate => new { candidate.Id, candidate.CourseId })
                          .FirstOrDefaultAsync(ct)
                      ?? throw ServiceException.NotFound(Resources.ErrorSectionNotFound);

        await courseAuthorization.EnsureCanManageAsync(section.CourseId, ct);
        await db.Sections.Where(candidate => candidate.Id == sectionId).ExecuteDeleteAsync(ct);

        logger.SectionDeleted(currentUser.Id, section.Id, section.CourseId);
    }
}