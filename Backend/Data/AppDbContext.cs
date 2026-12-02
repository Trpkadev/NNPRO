using Backend.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Backend.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options) {
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<Enrollment> Enrollments => Set<Enrollment>();
    public DbSet<Section> Sections => Set<Section>();
    public DbSet<Lesson> Lessons => Set<Lesson>();
    public DbSet<LessonAttachment> LessonAttachments => Set<LessonAttachment>();
    public DbSet<StudentLessonProgress> StudentLessonProgresses => Set<StudentLessonProgress>();
    public DbSet<Quiz> Quizzes => Set<Quiz>();
    public DbSet<Question> Questions => Set<Question>();
    public DbSet<AnswerOption> AnswerOptions => Set<AnswerOption>();
    public DbSet<QuizAttempt> QuizAttempts => Set<QuizAttempt>();
    public DbSet<AttempterAnswer> AttempterAnswers => Set<AttempterAnswer>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>(entity => {
            entity.HasIndex(u => u.Username).IsUnique();
            entity.HasIndex(u => u.Email).IsUnique();
        });

        modelBuilder.Entity<RefreshToken>(entity => {
            entity.HasIndex(r => r.TokenHash).IsUnique();
            entity.HasIndex(r => r.JwtId);
            entity.HasIndex(r => r.TokenFamilyId);
            entity.HasIndex(r => r.UserId);
            entity.HasOne(r => r.User)
                .WithMany(u => u.RefreshTokens)
                .HasForeignKey(r => r.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Course>()
            .HasMany(c => c.Instructors)
            .WithMany(u => u.TeachingCourses)
            .UsingEntity("CourseInstructors");

        modelBuilder.Entity<Section>(entity => {
            entity.HasIndex(s => new { s.CourseId, s.Order });
            entity.HasOne(s => s.Course)
                .WithMany(c => c.Sections)
                .HasForeignKey(s => s.CourseId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Lesson>(entity => {
            entity.HasIndex(l => new { l.SectionId, l.Order });
            entity.HasOne(l => l.Section)
                .WithMany(s => s.Lessons)
                .HasForeignKey(l => l.SectionId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<LessonAttachment>()
            .HasOne(a => a.Lesson)
            .WithMany(l => l.Attachments)
            .HasForeignKey(a => a.LessonId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Quiz>(entity => {
            entity.Property(q => q.PassingThresholdPercent).HasPrecision(5, 2);
            entity.HasOne(q => q.Section)
                .WithMany(s => s.Quizzes)
                .HasForeignKey(q => q.SectionId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Question>(entity => {
            entity.HasOne(q => q.Quiz)
                .WithMany(qz => qz.Questions)
                .HasForeignKey(q => q.QuizId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AnswerOption>()
            .HasOne(a => a.Question)
            .WithMany(q => q.AnswerOptions)
            .HasForeignKey(a => a.QuestionId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Enrollment>(entity => {
            entity.HasIndex(e => new { e.StudentId, e.CourseId }).IsUnique();
            entity.HasOne(e => e.Student)
                .WithMany(u => u.Enrollments)
                .HasForeignKey(e => e.StudentId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Course)
                .WithMany(c => c.Enrollments)
                .HasForeignKey(e => e.CourseId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<StudentLessonProgress>(entity => {
            entity.HasIndex(p => new { p.StudentId, p.LessonId }).IsUnique();
            entity.HasOne(p => p.Student)
                .WithMany(u => u.LessonProgresses)
                .HasForeignKey(p => p.StudentId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(p => p.Lesson)
                .WithMany()
                .HasForeignKey(p => p.LessonId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<QuizAttempt>(entity => {
            entity.Property(qa => qa.ScorePercent).HasPrecision(5, 2);
            entity.HasIndex(attempt => new { attempt.SubmittedAtUtc, attempt.QuizId });
            entity.HasIndex(a => new {
                a.AttempterId, a.QuizId
            });
            entity.HasOne(a => a.Attempter)
                .WithMany(u => u.QuizAttempts)
                .HasForeignKey(a => a.AttempterId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(a => a.Quiz)
                .WithMany()
                .HasForeignKey(a => a.QuizId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AttempterAnswer>(entity => {
            entity.HasIndex(a => new { a.QuizAttemptId, a.QuestionId }).IsUnique();
            entity.HasOne(a => a.QuizAttempt)
                .WithMany(qa => qa.AttempterAnswers)
                .HasForeignKey(a => a.QuizAttemptId)
                .OnDelete(DeleteBehavior.Cascade);

            // Restrict avoids multiple cascade paths in SQL Server and MariaDB.
            entity.HasOne(a => a.Question)
                .WithMany()
                .HasForeignKey(a => a.QuestionId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}