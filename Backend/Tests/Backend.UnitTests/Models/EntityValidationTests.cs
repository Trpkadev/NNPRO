using System.ComponentModel.DataAnnotations;
using Backend.Models.Entities;

namespace Backend.UnitTests.Models;

public sealed class EntityValidationTests {
    private static List<ValidationResult> Validate(object instance)
    {
        List<ValidationResult> results = [];
        Validator.TryValidateObject(instance, new ValidationContext(instance), results, validateAllProperties: true);
        return results;
    }

    private static StoredFile ValidFile(string contentType = "image/png", DateTime? deletedAt = null, uint id = 1) => new() {
        Id = id,
        FileName = "file.bin",
        StoragePath = "abc.bin",
        ContentType = contentType,
        SizeBytes = 100,
        CreatedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        DeletedAtUtc = deletedAt
    };

    #region AnswerOption

    [Fact]
    public void AnswerOption_WithValidImageOrNoImage_IsValid()
    {
        Validate(new AnswerOption { Text = "Option A" }).ShouldBeEmpty();
        Validate(new AnswerOption { Text = "Option A", ImageId = 1, Image = ValidFile("image/jpeg") }).ShouldBeEmpty();
    }

    [Fact]
    public void AnswerOption_WithDeletedOrNonImageFile_FailsValidation()
    {
        var deleted = new AnswerOption {
            Text = "Option A",
            ImageId = 1,
            Image = ValidFile("image/png", deletedAt: new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc))
        };
        Validate(deleted).ShouldContain(r => r.ErrorMessage == Resources.ErrorAnswerOptionImageDeleted);

        var wrongType = new AnswerOption {
            Text = "Option A",
            ImageId = 1,
            Image = ValidFile("video/mp4")
        };
        Validate(wrongType).ShouldContain(r => r.ErrorMessage == Resources.ErrorAnswerOptionImageInvalidType);
    }

    #endregion

    #region AttempterAnswer

    [Fact]
    public void AttempterAnswer_WithTooManyZeroOrDuplicateOptions_FailsValidation()
    {
        var tooMany = new AttempterAnswer { SelectedOptionIds = Enumerable.Range(1, Question.MaxAnswerOptionsCount + 1).Select(i => (uint)i).ToArray() };
        Validate(tooMany).ShouldContain(r => r.ErrorMessage == Resources.ErrorAttempterAnswerTooManyOptions);

        var containsZero = new AttempterAnswer { SelectedOptionIds = [0, 1] };
        Validate(containsZero).ShouldContain(r => r.ErrorMessage == Resources.ErrorAttempterAnswerInvalidOptionForQuestion);

        var duplicate = new AttempterAnswer { SelectedOptionIds = [2, 2] };
        Validate(duplicate).ShouldContain(r => r.ErrorMessage == Resources.ErrorAttempterAnswerDuplicateOptions);
    }

    [Fact]
    public void AttempterAnswer_WithLoadedNavigations_EnforcesQuizPointsAndOptionRules()
    {
        var question = new Question {
            Id = 5,
            QuizId = 10,
            Text = "Q",
            Type = QuestionType.SingleChoice,
            Points = 10,
            AnswerOptions = [
                new AnswerOption { Id = 100, Text = "A", IsCorrect = true },
                new AnswerOption { Id = 101, Text = "B", IsCorrect = false }
            ]
        };

        var valid = new AttempterAnswer {
            QuizAttempt = new QuizAttempt { QuizId = 10, StartedAtUtc = DateTime.UtcNow },
            Question = question,
            SelectedOptionIds = [100],
            AwardedPoints = 10,
            IsFullyCorrect = true
        };
        Validate(valid).ShouldBeEmpty();

        var wrongQuiz = new AttempterAnswer {
            QuizAttempt = new QuizAttempt { QuizId = 99, StartedAtUtc = DateTime.UtcNow },
            Question = question,
            SelectedOptionIds = [100],
            AwardedPoints = 10,
            IsFullyCorrect = true
        };
        Validate(wrongQuiz).ShouldContain(r => r.ErrorMessage == Resources.ErrorAttempterAnswerQuestionMismatchQuiz);

        var excessivePoints = new AttempterAnswer {
            Question = question,
            AwardedPoints = 11,
            IsFullyCorrect = false
        };
        Validate(excessivePoints).ShouldContain(r => r.ErrorMessage == Resources.ErrorAttempterAnswerAwardedPointsInvalid);

        var wrongFullyCorrectFlag = new AttempterAnswer {
            Question = question,
            AwardedPoints = 10,
            IsFullyCorrect = false
        };
        Validate(wrongFullyCorrectFlag).ShouldContain(r => r.ErrorMessage == Resources.ErrorAttempterAnswerAwardedPointsInvalid);

        var multipleForSingleChoice = new AttempterAnswer {
            Question = question,
            SelectedOptionIds = [100, 101],
            AwardedPoints = 0,
            IsFullyCorrect = false
        };
        Validate(multipleForSingleChoice).ShouldContain(r => r.ErrorMessage == Resources.ErrorAttempterAnswerSingleChoiceMaxOneOption);

        var optionFromOtherQuestion = new AttempterAnswer {
            Question = question,
            SelectedOptionIds = [999],
            AwardedPoints = 0,
            IsFullyCorrect = false
        };
        Validate(optionFromOtherQuestion).ShouldContain(r => r.ErrorMessage == Resources.ErrorAttempterAnswerInvalidOptionForQuestion);
    }

    #endregion

    #region Course & Enrollment & User

    [Fact]
    public void Course_ValidatesAccessKeyStudentInstructorAndDuplicates()
    {
        Validate(new Course { Title = "C#", Description = "Intro", AccessKey = null }).ShouldBeEmpty();
        Validate(new Course { Title = "C#", Description = "Intro", AccessKey = "SECRET" }).ShouldBeEmpty();

        Validate(new Course { Title = "C#", Description = "Intro", AccessKey = "   " })
            .ShouldContain(r => r.ErrorMessage == Resources.ValidationCourseAccessKeyWhitespace);

        var withStudentInstructor = new Course {
            Title = "C#",
            Instructors = [new User { Id = 1, Role = UserRole.Student }]
        };
        Validate(withStudentInstructor).ShouldContain(r => r.ErrorMessage == Resources.ValidationUserStudentCannotTeachCourses);

        var withDuplicateInstructors = new Course {
            Title = "C#",
            Instructors = [
                new User { Id = 5, Role = UserRole.Instructor },
                new User { Id = 5, Role = UserRole.Instructor }
            ]
        };
        Validate(withDuplicateInstructors).ShouldContain(r => r.ErrorMessage == Resources.ValidationCourseDuplicateInstructors);
    }

    [Fact]
    public void Enrollment_ValidatesTimestampAndInstructorConflict()
    {
        var now = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc);
        Validate(new Enrollment { StudentId = 1, CourseId = 2, EnrolledAtUtc = now }).ShouldBeEmpty();

        Validate(new Enrollment { StudentId = 1, CourseId = 2, EnrolledAtUtc = default })
            .ShouldContain(r => r.ErrorMessage == Resources.ValidationEnrollmentEnrolledAtRequired);

        var instructorEnrolling = new Enrollment {
            StudentId = 7,
            CourseId = 2,
            EnrolledAtUtc = now,
            Course = new Course { Title = "C#", Instructors = [new User { Id = 7, Role = UserRole.Instructor }] }
        };
        Validate(instructorEnrolling).ShouldContain(r => r.ErrorMessage == Resources.ValidationEnrollmentInstructorCannotEnroll);
    }

    [Fact]
    public void User_ValidatesRoleTeachingCoursesAndDataAnnotations()
    {
        var validStudent = new User { Username = "john_doe-1.2", Email = "john@example.com", PasswordHash = "hash", Role = UserRole.Student };
        Validate(validStudent).ShouldBeEmpty();

        var studentTeaching = new User {
            Username = "john_doe",
            Email = "john@example.com",
            PasswordHash = "hash",
            Role = UserRole.Student,
            TeachingCourses = [new Course { Title = "Course" }]
        };
        Validate(studentTeaching).ShouldContain(r => r.ErrorMessage == Resources.ValidationUserStudentCannotTeachCourses);

        var badUsername = new User { Username = "bad name!", Email = "john@example.com", PasswordHash = "hash" };
        Validate(badUsername).ShouldNotBeEmpty();
    }

    #endregion

    #region Lesson

    [Fact]
    public void Lesson_ValidatesVideoAndAttachmentsRules()
    {
        var valid = new Lesson {
            Title = "L1",
            Content = "Body",
            SectionId = 1,
            VideoId = 1,
            Video = ValidFile("video/mp4", id: 1),
            Attachments = [ValidFile("application/pdf", id: 2), ValidFile("text/plain", id: 3)]
        };
        Validate(valid).ShouldBeEmpty();

        var deletedVideo = new Lesson {
            Title = "L1",
            Content = "Body",
            SectionId = 1,
            Video = ValidFile("video/mp4", deletedAt: new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc))
        };
        Validate(deletedVideo).ShouldContain(r => r.ErrorMessage == Resources.ErrorLessonVideoDeleted);

        var invalidVideoMime = new Lesson {
            Title = "L1",
            Content = "Body",
            SectionId = 1,
            Video = ValidFile("image/png")
        };
        Validate(invalidVideoMime).ShouldContain(r => r.ErrorMessage == Resources.ErrorLessonVideoInvalidType);

        var tooManyAttachments = new Lesson {
            Title = "L1",
            Content = "Body",
            SectionId = 1,
            Attachments = Enumerable.Range(1, Lesson.MaxAttachmentsCount + 1).Select(i => ValidFile("text/plain", id: (uint)i)).ToList()
        };
        Validate(tooManyAttachments).ShouldContain(r => r.ErrorMessage == Resources.ErrorLessonMaxAttachmentsExceeded);

        var deletedAttachment = new Lesson {
            Title = "L1",
            Content = "Body",
            SectionId = 1,
            Attachments = [ValidFile("text/plain", deletedAt: new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc), id: 1)]
        };
        Validate(deletedAttachment).ShouldContain(r => r.ErrorMessage == Resources.ErrorLessonAttachmentDeleted);

        var duplicateAttachments = new Lesson {
            Title = "L1",
            Content = "Body",
            SectionId = 1,
            Attachments = [ValidFile("text/plain", id: 9), ValidFile("text/plain", id: 9)]
        };
        Validate(duplicateAttachments).ShouldContain(r => r.ErrorMessage == Resources.ErrorLessonDuplicateAttachments);
    }

    #endregion

    #region Question

    [Fact]
    public void Question_ValidatesImageAndAllQuestionTypes()
    {
        // Empty options allowed during creation
        Validate(new Question { Text = "Q", Type = QuestionType.SingleChoice, Points = 5 }).ShouldBeEmpty();

        // Deleted or non-image file
        Validate(new Question { Text = "Q", Type = QuestionType.SingleChoice, Points = 5, Image = ValidFile("image/png", deletedAt: new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc)) })
            .ShouldContain(r => r.ErrorMessage == Resources.ErrorQuestionImageDeleted);
        Validate(new Question { Text = "Q", Type = QuestionType.SingleChoice, Points = 5, Image = ValidFile("application/pdf") })
            .ShouldContain(r => r.ErrorMessage == Resources.ErrorQuestionImageInvalidType);

        // Max options exceeded
        var tooMany = new Question {
            Text = "Q",
            Type = QuestionType.MultipleChoice,
            Points = 5,
            AnswerOptions = Enumerable.Range(1, Question.MaxAnswerOptionsCount + 1).Select(i => new AnswerOption { Text = $"Opt {i}", IsCorrect = i == 1 }).ToList()
        };
        Validate(tooMany).ShouldContain(r => r.ErrorMessage == Resources.ErrorQuestionMaxOptionsExceeded);

        // Duplicate option texts (trimmed)
        var duplicate = new Question {
            Text = "Q",
            Type = QuestionType.SingleChoice,
            Points = 5,
            AnswerOptions = [new AnswerOption { Text = "Same", IsCorrect = true }, new AnswerOption { Text = " Same ", IsCorrect = false }]
        };
        Validate(duplicate).ShouldContain(r => r.ErrorMessage == Resources.ErrorQuestionDuplicateAnswerOptions);

        // MultipleChoice: < 2 options or 0 correct
        var mcOneOption = new Question { Text = "Q", Type = QuestionType.MultipleChoice, Points = 5, AnswerOptions = [new AnswerOption { Text = "A", IsCorrect = false }] };
        var mcErrors = Validate(mcOneOption);
        mcErrors.ShouldContain(r => r.ErrorMessage == Resources.ErrorQuestionMultipleChoiceMinOptions);
        mcErrors.ShouldContain(r => r.ErrorMessage == Resources.ErrorQuestionMultipleChoiceMinCorrectAnswers);

        // SingleChoice: < 2 options or != 1 correct
        var scTwoCorrect = new Question {
            Text = "Q",
            Type = QuestionType.SingleChoice,
            Points = 5,
            AnswerOptions = [new AnswerOption { Text = "A", IsCorrect = true }, new AnswerOption { Text = "B", IsCorrect = true }]
        };
        Validate(scTwoCorrect).ShouldContain(r => r.ErrorMessage == Resources.ErrorQuestionSingleChoiceExactOneCorrectAnswer);

        var scOneOption = new Question { Text = "Q", Type = QuestionType.SingleChoice, Points = 5, AnswerOptions = [new AnswerOption { Text = "A", IsCorrect = true }] };
        Validate(scOneOption).ShouldContain(r => r.ErrorMessage == Resources.ErrorQuestionSingleChoiceMinOptions);

        // TrueFalse: valid case-insensitive, invalid labels, wrong count of correct answers
        var tfValid = new Question {
            Text = "Q",
            Type = QuestionType.TrueFalse,
            Points = 5,
            AnswerOptions = [new AnswerOption { Text = "true", IsCorrect = true }, new AnswerOption { Text = "False", IsCorrect = false }]
        };
        Validate(tfValid).ShouldBeEmpty();

        var tfInvalid = new Question {
            Text = "Q",
            Type = QuestionType.TrueFalse,
            Points = 5,
            AnswerOptions = [new AnswerOption { Text = "Yes", IsCorrect = true }, new AnswerOption { Text = "No", IsCorrect = true }]
        };
        var tfErrors = Validate(tfInvalid);
        tfErrors.ShouldContain(r => r.ErrorMessage == Resources.ErrorQuestionTrueFalseOptionsInvalid);
        tfErrors.ShouldContain(r => r.ErrorMessage == Resources.ErrorQuestionTrueFalseExactOneCorrectAnswer);

        // Invalid enum value (caught by [EnumDataType] and also guarded inside Validate)
        var invalidType = new Question {
            Text = "Q",
            Type = (QuestionType)255,
            Points = 5,
            AnswerOptions = [new AnswerOption { Text = "A", IsCorrect = true }, new AnswerOption { Text = "B", IsCorrect = false }]
        };
        Validate(invalidType).ShouldNotBeEmpty();
        invalidType.Validate(new ValidationContext(invalidType))
            .ShouldContain(r => r.ErrorMessage == Resources.ErrorQuestionTypeInvalid);
    }

    #endregion

    #region QuizAttempt, RefreshToken, StoredFile, StudentLessonProgress

    [Fact]
    public void QuizAttempt_ValidatesTimestampsScoresPassingAndAnswers()
    {
        var start = new DateTime(2026, 3, 1, 10, 0, 0, DateTimeKind.Utc);

        Validate(new QuizAttempt { QuizId = 1, AttempterId = 2, StartedAtUtc = start }).ShouldBeEmpty();

        Validate(new QuizAttempt { QuizId = 1, AttempterId = 2, StartedAtUtc = default })
            .ShouldContain(r => r.ErrorMessage == Resources.ValidationQuizAttemptStartedAtRequired);

        Validate(new QuizAttempt { QuizId = 1, AttempterId = 2, StartedAtUtc = start, SubmittedAtUtc = start.AddSeconds(-1) })
            .ShouldContain(r => r.ErrorMessage == Resources.ValidationQuizAttemptSubmissionBeforeStart);

        Validate(new QuizAttempt { QuizId = 1, AttempterId = 2, StartedAtUtc = start, ScorePercent = 50m })
            .ShouldContain(r => r.ErrorMessage == Resources.ValidationUnsubmittedQuizAttemptMustNotHaveResult);

        Validate(new QuizAttempt {
            QuizId = 1,
            AttempterId = 2,
            StartedAtUtc = start,
            SubmittedAtUtc = start.AddMinutes(5),
            ScorePercent = 70m,
            IsPassed = false,
            Quiz = new Quiz { Title = "Q", SectionId = 1, PassingThresholdPercent = 60m }
        }).ShouldContain(r => r.ErrorMessage == Resources.ValidationQuizAttemptIsPassedMismatch);

        Validate(new QuizAttempt {
            QuizId = 1,
            AttempterId = 2,
            StartedAtUtc = start,
            AttempterAnswers = [
                new AttempterAnswer { QuestionId = 4, Question = new Question { Id = 4, QuizId = 1 } },
                new AttempterAnswer { QuestionId = 4, Question = new Question { Id = 4, QuizId = 2 } }
            ]
        }).ShouldSatisfyAllConditions(
            errors => errors.ShouldContain(r => r.ErrorMessage == Resources.ValidationQuizAttemptDuplicateQuestionAnswers),
            errors => errors.ShouldContain(r => r.ErrorMessage == Resources.ValidationQuizAttemptAnswerQuestionMismatchQuiz));
    }

    [Fact]
    public void RefreshToken_ValidatesFamilyTimestampsAndReplacementInvariants()
    {
        var created = new DateTime(2026, 3, 1, 12, 0, 0, DateTimeKind.Utc);
        var valid = new RefreshToken {
            TokenHash = "HASH_A",
            JwtId = "jti1",
            TokenFamilyId = Guid.NewGuid(),
            UserId = 1,
            CreatedAtUtc = created,
            ExpiresAtUtc = created.AddDays(1),
            AccessTokenExpiresAtUtc = created.AddMinutes(10)
        };
        Validate(valid).ShouldBeEmpty();
        valid.IsRevoked.ShouldBeFalse();

        var invalid = new RefreshToken {
            TokenHash = "HASH_A",
            JwtId = "jti1",
            TokenFamilyId = Guid.Empty,
            UserId = 1,
            CreatedAtUtc = created,
            ExpiresAtUtc = created,
            AccessTokenExpiresAtUtc = created,
            RevokedAtUtc = created.AddMinutes(-1)
        };
        var errors = Validate(invalid);
        errors.ShouldContain(r => r.ErrorMessage == Resources.ValidationRefreshTokenFamilyIdRequired);
        errors.ShouldContain(r => r.ErrorMessage == Resources.ValidationRefreshTokenExpiresBeforeCreated);
        errors.ShouldContain(r => r.ErrorMessage == Resources.ValidationRefreshTokenAccessTokenExpiresBeforeCreated);
        errors.ShouldContain(r => r.ErrorMessage == Resources.ValidationRefreshTokenRevokedBeforeCreated);

        var badReplacement = new RefreshToken {
            TokenHash = "HASH_A",
            JwtId = "jti1",
            TokenFamilyId = Guid.NewGuid(),
            UserId = 1,
            CreatedAtUtc = created,
            ExpiresAtUtc = created.AddDays(1),
            ReplacedByTokenHash = "hash_a"
        };
        var replaceErrors = Validate(badReplacement);
        replaceErrors.ShouldContain(r => r.ErrorMessage == Resources.ValidationRefreshTokenReplacedBySelf);
        replaceErrors.ShouldContain(r => r.ErrorMessage == Resources.ValidationRefreshTokenReplacedMustBeRevoked);

        var whitespaceReplacement = new RefreshToken {
            TokenHash = "HASH_A",
            JwtId = "jti1",
            TokenFamilyId = Guid.NewGuid(),
            UserId = 1,
            CreatedAtUtc = created,
            ExpiresAtUtc = created.AddDays(1),
            RevokedAtUtc = created.AddMinutes(1),
            ReplacedByTokenHash = "   "
        };
        Validate(whitespaceReplacement).ShouldContain(r => r.ErrorMessage == Resources.ValidationRefreshTokenReplacedByHashInvalid);
        whitespaceReplacement.IsRevoked.ShouldBeTrue();
    }

    [Fact]
    public void StoredFile_ValidatesCreatedAndDeletedTimestamps()
    {
        var created = new DateTime(2026, 3, 1, 12, 0, 0, DateTimeKind.Utc);
        Validate(new StoredFile { FileName = "a.txt", StoragePath = "a.txt", ContentType = "text/plain", SizeBytes = 1, CreatedAtUtc = created }).ShouldBeEmpty();

        Validate(new StoredFile { FileName = "a.txt", StoragePath = "a.txt", ContentType = "text/plain", SizeBytes = 1, CreatedAtUtc = default })
            .ShouldContain(r => r.ErrorMessage == Resources.ValidationStoredFileCreatedAtRequired);

        Validate(new StoredFile { FileName = "a.txt", StoragePath = "a.txt", ContentType = "text/plain", SizeBytes = 1, CreatedAtUtc = created, DeletedAtUtc = created.AddSeconds(-1) })
            .ShouldContain(r => r.ErrorMessage == Resources.ValidationStoredFileDeletedBeforeCreated);
    }

    [Fact]
    public void StudentLessonProgress_ValidatesCompletionTimestampConsistency()
    {
        var now = new DateTime(2026, 3, 1, 12, 0, 0, DateTimeKind.Utc);
        Validate(new StudentLessonProgress { StudentId = 1, LessonId = 2, IsCompleted = false, CompletedAtUtc = null }).ShouldBeEmpty();
        Validate(new StudentLessonProgress { StudentId = 1, LessonId = 2, IsCompleted = true, CompletedAtUtc = now }).ShouldBeEmpty();

        Validate(new StudentLessonProgress { StudentId = 1, LessonId = 2, IsCompleted = true, CompletedAtUtc = null })
            .ShouldContain(r => r.ErrorMessage == Resources.ValidationStudentLessonProgressCompletionTimestamp);

        Validate(new StudentLessonProgress { StudentId = 1, LessonId = 2, IsCompleted = false, CompletedAtUtc = now })
            .ShouldContain(r => r.ErrorMessage == Resources.ValidationStudentLessonProgressCompletionTimestamp);

        Validate(new StudentLessonProgress { StudentId = 1, LessonId = 2, IsCompleted = true, CompletedAtUtc = default(DateTime) })
            .ShouldContain(r => r.ErrorMessage == Resources.ValidationStudentLessonProgressCompletionTimestamp);
    }

    #endregion
}
