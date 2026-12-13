using System.ComponentModel.DataAnnotations;
using Backend.Exceptions;
using Backend.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Backend.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options, TimeProvider timeProvider) : DbContext(options) {
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<StoredFile> StoredFiles => Set<StoredFile>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<Enrollment> Enrollments => Set<Enrollment>();
    public DbSet<Section> Sections => Set<Section>();
    public DbSet<Lesson> Lessons => Set<Lesson>();
    public DbSet<StudentLessonProgress> StudentLessonProgresses => Set<StudentLessonProgress>();
    public DbSet<Quiz> Quizzes => Set<Quiz>();
    public DbSet<Question> Questions => Set<Question>();
    public DbSet<AnswerOption> AnswerOptions => Set<AnswerOption>();
    public DbSet<QuizAttempt> QuizAttempts => Set<QuizAttempt>();
    public DbSet<AttempterAnswer> AttempterAnswers => Set<AttempterAnswer>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }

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
            entity.HasIndex(r => r.ExpiresAtUtc);
            entity.HasOne(r => r.User)
                .WithMany(u => u.RefreshTokens)
                .HasForeignKey(r => r.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<StoredFile>(entity => {
            entity.HasIndex(f => f.StoragePath).IsUnique();
            entity.HasIndex(f => f.OwnerId);
            entity.HasIndex(f => f.DeletedAtUtc);
            entity.HasQueryFilter(f => f.DeletedAtUtc == null);
            entity.HasOne(f => f.Owner)
                .WithMany()
                .HasForeignKey(f => f.OwnerId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Course>()
            .HasMany(c => c.Instructors)
            .WithMany(u => u.TeachingCourses)
            .UsingEntity("CourseInstructors");

        modelBuilder.Entity<Section>(entity => {
            entity.HasIndex(s => new { s.CourseId, s.Order })
                .IsUnique();
            entity.HasOne(s => s.Course)
                .WithMany(c => c.Sections)
                .HasForeignKey(s => s.CourseId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Lesson>(entity => {
            entity.HasIndex(l => new { l.SectionId, l.Order })
                .IsUnique();
            entity.HasOne(l => l.Section)
                .WithMany(s => s.Lessons)
                .HasForeignKey(l => l.SectionId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(l => l.Video)
                .WithMany()
                .HasForeignKey(l => l.VideoId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasMany(l => l.Attachments)
                .WithMany()
                .UsingEntity("LessonAttachments");
        });

        modelBuilder.Entity<Quiz>(entity => {
            entity.Property(q => q.PassingThresholdPercent)
                .HasPrecision(5, 2);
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
            entity.HasOne(q => q.Image)
                .WithMany()
                .HasForeignKey(q => q.ImageId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<AnswerOption>(entity => {
            entity.HasOne(a => a.Question)
                .WithMany(q => q.AnswerOptions)
                .HasForeignKey(a => a.QuestionId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(a => a.Image)
                .WithMany()
                .HasForeignKey(a => a.ImageId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Enrollment>(entity => {
            entity.HasIndex(e => new { e.StudentId, e.CourseId })
                .IsUnique();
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
            entity.HasIndex(p => new { p.StudentId, p.LessonId })
                .IsUnique();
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
            entity.Property(qa => qa.ScorePercent)
                .HasPrecision(5, 2);
            entity.HasIndex(attempt => new { attempt.SubmittedAtUtc, attempt.QuizId });
            entity.HasIndex(attempt => new { attempt.SubmittedAtUtc, attempt.StartedAtUtc });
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
            entity.HasIndex(a => new { a.QuizAttemptId, a.QuestionId })
                .IsUnique();
            entity.HasOne(a => a.QuizAttempt)
                .WithMany(qa => qa.AttempterAnswers)
                .HasForeignKey(a => a.QuizAttemptId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(a => a.Question)
                .WithMany()
                .HasForeignKey(a => a.QuestionId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    public override int SaveChanges()
    {
        ApplyAuditTimestamps();
        ValidateEntities();
        return base.SaveChanges();
    }

    public async override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        ApplyAuditTimestamps();
        ValidateEntities();
        return await base.SaveChangesAsync(cancellationToken);
    }

    private void ApplyAuditTimestamps()
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        foreach (var entry in ChangeTracker.Entries<StoredFile>())
            if (entry.State == EntityState.Added && entry.Entity.CreatedAtUtc == default)
                entry.Property(f => f.CreatedAtUtc).CurrentValue = nowUtc;
    }

    private void ValidateEntities()
    {
        ChangeTracker.DetectChanges();

        List<string> errors = [];
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified))
                continue;

            HashSet<string> pendingPrincipalFkNames = [];
            foreach (var fk in entry.Metadata.GetForeignKeys())
                if (fk.Properties.Count == 1 && fk.DependentToPrincipal is not null && entry.Reference(fk.DependentToPrincipal.Name).TargetEntry?.State == EntityState.Added)
                    pendingPrincipalFkNames.Add(fk.Properties[0].Name);

            ValidationContext context = new(entry.Entity);
            List<ValidationResult> results = [];
            if (!Validator.TryValidateObject(entry.Entity, context, results, true))
                errors.AddRange(results
                    .Where(r => (!r.MemberNames.Any() || !r.MemberNames.All(pendingPrincipalFkNames.Contains)) && !string.IsNullOrWhiteSpace(r.ErrorMessage))
                    .Select(r => r.ErrorMessage!));
        }

        if (errors.Count > 0)
            throw ServiceException.BadRequest(string.Join(" ", errors));
    }

    private sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(v => v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(), v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
}