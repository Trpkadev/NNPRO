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
        await courseAuthorization.EnsureCanAccessSectionAsync(sectionId, ct);

        var (rawLessons, metadata) = await db.Lessons.AsNoTracking()
            .Where(lesson => lesson.SectionId == sectionId)
            .Select(lesson => new {
                lesson.Id,
                lesson.Title,
                lesson.Content,
                lesson.VideoId,
                lesson.Attachments,
                lesson.Order,
                lesson.SectionId
            })
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        LessonResponseDto[] lessons = [.. rawLessons.Select(lesson => new LessonResponseDto(lesson.Id, lesson.Title, lesson.Content, lesson.VideoId, [.. lesson.Attachments.Select(x => x.Id)], lesson.Order, lesson.SectionId))];
        uint completedLessons = (uint)await db.StudentLessonProgresses.AsNoTracking()
            .Where(progress => progress.StudentId == currentUser.Id && progress.IsCompleted && progress.Lesson.SectionId == sectionId)
            .CountAsync(ct);

        uint totalLessons = (uint)await db.Lessons.AsNoTracking()
            .Where(lesson => lesson.SectionId == sectionId)
            .CountAsync(ct);
        return (new LessonResponseWrapperDto(lessons, totalLessons, completedLessons), new Metadata(metadata, request));
    }

    public async Task<(QuizResponseDto[] Quizzes, Metadata Metadata)> GetQuizzesAsync(uint sectionId, RequestQuery request, CancellationToken ct)
    {
        await courseAuthorization.EnsureCanAccessSectionAsync(sectionId, ct);

        var (rawQuizzes, metadata) = await db.Quizzes.AsNoTracking()
            .Where(quiz => quiz.SectionId == sectionId)
            .Select(quiz => new {
                quiz.Id,
                quiz.Title,
                quiz.MaxAttempts,
                quiz.TimeLimitSeconds,
                quiz.PassingThresholdPercent,
                quiz.SectionId
            })
            .Filter(request.Filters)
            .OrderByProperty(request.Sorting)
            .ToPagedResultAsync(request, paginationPolicy.MaxUnpagedItems, ct);

        QuizResponseDto[] quizzes = [.. rawQuizzes.Select(quiz => new QuizResponseDto(quiz.Id, quiz.Title, quiz.MaxAttempts, quiz.TimeLimitSeconds, quiz.PassingThresholdPercent, quiz.SectionId))];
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