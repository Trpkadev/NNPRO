using Backend.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Backend.Data;

public static class DbInitializer {
    public async static Task SeedUsersAsync(IDbContextFactory<AppDbContext> dbContextFactory, CancellationToken ct = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(ct);

        await ExecuteWithLockAsync(dbContext, "nnpro_seed_users", async () => {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);

            (string Username, string Email, string Password, UserRole Role)[] defaultUsers = [
                ("admin", "admin@example.com", "admin", UserRole.Admin),
                ("student", "student@example.com", "student", UserRole.Student),
                ("instructor", "instructor@example.com", "instructor", UserRole.Instructor),
                ("student2", "student2@example.com", "student2", UserRole.Student),
                ("instructor2", "instructor2@example.com", "instructor2", UserRole.Instructor),
                ("student3", "student3@example.com", "student3", UserRole.Student),
                ("instructor3", "instructor3@example.com", "instructor3", UserRole.Instructor)
            ];

            string[] usernames = [.. defaultUsers.Select(u => u.Username)];
            string[] emails = [.. defaultUsers.Select(u => u.Email)];

            var existingUsers = await dbContext.Users.AsNoTracking()
                .Where(u => usernames.AsEnumerable().Contains(u.Username) || emails.AsEnumerable().Contains(u.Email))
                .Select(u => new { u.Username, u.Email })
                .ToListAsync(ct);

            var existingUsernames = existingUsers.Select(u => u.Username).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var existingEmails = existingUsers.Select(u => u.Email).ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach ((string username, string email, string password, var role) in defaultUsers)
            {
                if (existingUsernames.Contains(username) || existingEmails.Contains(email))
                    continue;

                dbContext.Users.Add(new User {
                    Username = username,
                    Email = email,
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
                    Role = role
                });
            }

            await dbContext.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }, ct);
    }

    public async static Task SeedCoursesAsync(IDbContextFactory<AppDbContext> dbContextFactory, CancellationToken ct = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(ct);

        await ExecuteWithLockAsync(dbContext, "nnpro_seed_courses", async () => {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);

            if (await dbContext.Courses.AnyAsync(ct))
                return;

            string[] seedUsernames = ["instructor", "instructor2", "instructor3", "student", "student2", "student3"];
            var usersByUsername = await dbContext.Users
                .Where(u => seedUsernames.AsEnumerable().Contains(u.Username))
                .ToDictionaryAsync(u => u.Username, ct);

            usersByUsername.TryGetValue("instructor", out var instructor1);
            usersByUsername.TryGetValue("instructor2", out var instructor2);
            usersByUsername.TryGetValue("instructor3", out var instructor3);
            usersByUsername.TryGetValue("student", out var student1);
            usersByUsername.TryGetValue("student2", out var student2);
            usersByUsername.TryGetValue("student3", out var student3);

            List<User> primaryInstructors = instructor1 is not null ? [instructor1] : [];
            var secondaryInstructors = instructor2 is not null ? [instructor2] : primaryInstructors;
            List<User> bothInstructors = [.. new[] { instructor1, instructor2, instructor3 }.OfType<User>()];

            // 1. Příprava lekcí a příloh
            var lessonCsharp1 = new Lesson {
                Title = "Proměnné, datové typy a operátory",
                Content = "# Proměnné a datové typy\n\nV jazyce C# používáme silnou typovou kontrolu (`int`, `uint`, `string`, `decimal`, `bool`).",
                VideoUrl = "https://example.com/videos/csharp-variables",
                Order = 1,
                Attachments = [
                    new LessonAttachment {
                        FileName = "csharp-datove-typy-tahak.pdf",
                        Url = "https://example.com/files/csharp-datove-typy-tahak.pdf",
                        ContentType = "application/pdf",
                        SizeBytes = 245_760
                    },
                    new LessonAttachment {
                        FileName = "ukazkovy-kod-lekce1.zip",
                        Url = "https://example.com/files/ukazkovy-kod-lekce1.zip",
                        ContentType = "application/zip",
                        SizeBytes = 18_432
                    }
                ]
            };

            var lessonCsharp2 = new Lesson {
                Title = "Řídicí struktury: podmínky a cykly",
                Content = "# Podmínky a cykly\n\nUkázka použití `if`, `switch` expressions, `foreach` a `while`.",
                VideoUrl = "https://example.com/videos/csharp-control-flow",
                Order = 2
            };

            var lessonCsharp3 = new Lesson {
                Title = "Třídy, rozhraní a dědičnost",
                Content = "# OOP v C#\n\nZapouzdření, polymorfismus a práce s `record` typy.",
                Order = 1,
                Attachments = [
                    new LessonAttachment {
                        FileName = "oop-principy-prezentace.pdf",
                        Url = "https://example.com/files/oop-principy-prezentace.pdf",
                        ContentType = "application/pdf",
                        SizeBytes = 512_000
                    }
                ]
            };

            var lessonAsp1 = new Lesson {
                Title = "Návrh endpointů a DTO objektů",
                Content = "# REST API a DTO\n\nOddělení databázových entit od kontraktů API pomocí Data Transfer Objects.",
                VideoUrl = "https://example.com/videos/aspnet-rest-dto",
                Order = 1
            };

            var lessonAsp2 = new Lesson {
                Title = "DbContext, relace a migrace",
                Content = "# Entity Framework Core\n\nKonfigurace relací 1:N a M:N pomocí Fluent API.",
                Order = 1,
                Attachments = [
                    new LessonAttachment {
                        FileName = "ef-core-migrace-navod.md",
                        Url = "https://example.com/files/ef-core-migrace-navod.md",
                        ContentType = "text/markdown",
                        SizeBytes = 8_192
                    }
                ]
            };

            var lessonSec1 = new Lesson {
                Title = "Hashování hesel a JWT tokeny",
                Content = "# Bezpečná autentizace\n\nProč používat BCrypt/Argon2 a krátkodobé access tokeny s rotací refresh tokenů.",
                VideoUrl = "https://example.com/videos/security-jwt-hashing",
                Order = 1
            };

            var lessonSql1 = new Lesson {
                Title = "Tabulky, primární klíče a vztahy",
                Content = "# Relační model\n\nNormalizace dat, primární a cizí klíče, kardinalita vztahů a integrita referencí.",
                VideoUrl = "https://example.com/videos/sql-relational-model",
                Order = 1
            };

            var lessonSql2 = new Lesson {
                Title = "JOIN dotazy a agregace",
                Content = "# SQL dotazy\n\nPorovnání INNER, LEFT a RIGHT JOIN. Praktické použití `GROUP BY`, `HAVING`, `COUNT` a `SUM`.",
                Order = 2
            };

            var lessonReact1 = new Lesson {
                Title = "Komponenty, props a stav",
                Content = "# React základy\n\nFunkční komponenty, jednosměrné předávání dat a lokální stav pomocí hooku `useState`.",
                VideoUrl = "https://example.com/videos/react-components",
                Order = 1
            };

            var lessonReact2 = new Lesson {
                Title = "Efekty, formuláře a validace",
                Content = "# Interaktivní UI\n\nPoužití `useEffect`, řízené formuláře a validace vstupu s TypeScript typy.",
                Order = 2
            };

            var lessonGit1 = new Lesson {
                Title = "Commity, větve a merge",
                Content = "# Git workflow\n\nVytvoření větve, atomické commity, merge a řešení běžných konfliktů.",
                VideoUrl = "https://example.com/videos/git-workflow",
                Order = 1
            };

            var lessonGit2 = new Lesson {
                Title = "Pull requesty a code review",
                Content = "# Týmová spolupráce\n\nJak připravit kvalitní pull request, reagovat na review a uchovávat čistou historii.",
                Order = 2
            };

            var lessonAlgo1 = new Lesson {
                Title = "Časová složitost a Big O",
                Content = "# Analýza algoritmů\n\nRozdíl mezi časovou složitostí v průměrném a nejhorším případě.",
                VideoUrl = "https://example.com/videos/big-o",
                Order = 1
            };

            var lessonAlgo2 = new Lesson {
                Title = "Stromy, grafy a rekurze",
                Content = "# Datové struktury\n\nPrůchod stromem, depth-first search, breadth-first search a typické chyby rekurze.",
                Order = 2
            };

            var lessonTesting1 = new Lesson {
                Title = "Unit testy a Arrange-Act-Assert",
                Content = "# Testování .NET\n\nNávrh malé, izolované jednotky testu podle vzoru Arrange-Act-Assert.",
                VideoUrl = "https://example.com/videos/dotnet-unit-tests",
                Order = 1
            };

            var lessonTesting2 = new Lesson {
                Title = "Integrační testy a WebApplicationFactory",
                Content = "# End-to-end testování API\n\nSpuštění API hostu, izolovaná databáze a ověření HTTP kontraktu.",
                Order = 2
            };

            // 2. Příprava kvízů, otázek a možností odpovědí
            var q1Opt1 = new AnswerOption { Text = "decimal", IsCorrect = true };
            var q1Opt2 = new AnswerOption { Text = "float", IsCorrect = false };
            var q1Opt3 = new AnswerOption { Text = "double", IsCorrect = false };

            var q2Opt1 = new AnswerOption { Text = "struct", IsCorrect = true };
            var q2Opt2 = new AnswerOption { Text = "enum", IsCorrect = true };
            var q2Opt3 = new AnswerOption { Text = "class", IsCorrect = false };

            var q3Opt1 = new AnswerOption { Text = "Pravda", IsCorrect = true };
            var q3Opt2 = new AnswerOption { Text = "Nepravda", IsCorrect = false };

            var q1 = new Question {
                Text = "Který datový typ v C# je nejvhodnější pro přesné finanční výpočty?",
                Type = QuestionType.SingleChoice,
                Points = 2,
                AnswerOptions = [q1Opt1, q1Opt2, q1Opt3]
            };

            var q2 = new Question {
                Text = "Které z následujících klíčových slov definují hodnotový typ (value type)?",
                ImageUrl = "https://example.com/images/csharp-type-hierarchy.png",
                Type = QuestionType.MultipleChoice,
                Points = 3,
                AnswerOptions = [q2Opt1, q2Opt2, q2Opt3]
            };

            var q3 = new Question {
                Text = "Typ `string` je v C# neměnný (immutable).",
                Type = QuestionType.TrueFalse,
                Points = 1,
                AnswerOptions = [q3Opt1, q3Opt2]
            };

            var csharpQuiz = new Quiz {
                Title = "Ověření znalostí: Základy C#",
                MaxAttempts = 3,
                TimeLimitSeconds = 600,
                PassingThresholdPercent = 70m,
                RandomizeQuestions = true,
                RandomizeAnswers = true,
                Questions = [q1, q2, q3]
            };

            var qAsp1Opt1 = new AnswerOption { Text = ".Include()", IsCorrect = true };
            var qAsp1Opt2 = new AnswerOption { Text = ".AsNoTracking()", IsCorrect = false };
            var qAsp1Opt3 = new AnswerOption { Text = ".SaveChangesAsync()", IsCorrect = false };

            var qAsp1 = new Question {
                Text = "Která metoda v EF Core načte navigační vlastnost v jednom dotazu (eager loading)?",
                Type = QuestionType.SingleChoice,
                Points = 2,
                AnswerOptions = [qAsp1Opt1, qAsp1Opt2, qAsp1Opt3]
            };

            var aspQuiz = new Quiz {
                Title = "Kvíz: ASP.NET Core & EF Core",
                MaxAttempts = 2,
                TimeLimitSeconds = 900,
                PassingThresholdPercent = 75m,
                RandomizeQuestions = false,
                RandomizeAnswers = true,
                Questions = [qAsp1]
            };

            // 3. Kurzy se sekcemi a přiřazenými instruktory
            var csharpCourse = new Course {
                Title = "Základy programování v C#",
                Description = "Praktický úvod do proměnných, podmínek, cyklů, metod a objektově orientovaného programování v jazyce C#.",
                Instructors = bothInstructors,
                Sections = [
                    new Section {
                        Title = "Úvod do jazyka C# a .NET",
                        Order = 1,
                        Lessons = [lessonCsharp1, lessonCsharp2],
                        Quizzes = [csharpQuiz]
                    },
                    new Section {
                        Title = "Objektově orientované programování",
                        Order = 2,
                        Lessons = [lessonCsharp3]
                    }
                ]
            };

            var aspNetCourse = new Course {
                Title = "Vývoj webových API v ASP.NET Core",
                Description = "Naučíte se navrhovat REST API, pracovat s controllery, DTO objekty, validací a databází pomocí Entity Framework Core.",
                Instructors = primaryInstructors,
                Sections = [
                    new Section {
                        Title = "Architektura REST API a Controllery",
                        Order = 1,
                        Lessons = [lessonAsp1]
                    },
                    new Section {
                        Title = "Entity Framework Core a migrace",
                        Order = 2,
                        Lessons = [lessonAsp2],
                        Quizzes = [aspQuiz]
                    }
                ]
            };

            var sqlCourse = new Course {
                Title = "Databáze a SQL pro vývojáře",
                Description = "Kurz pokrývá návrh relačních databází, SQL dotazy, vazby mezi tabulkami, indexy a základní optimalizaci.",
                Instructors = secondaryInstructors,
                Sections = [
                    new Section {
                        Title = "Relační model a SQL základy",
                        Order = 1,
                        Lessons = [lessonSql1, lessonSql2]
                    }
                ]
            };

            var reactCourse = new Course {
                Title = "Frontend s Reactem a TypeScriptem",
                Description = "Vytvořte moderní webovou aplikaci s Reactem, komponentami, stavem, routováním a typovou kontrolou v TypeScriptu.",
                Instructors = secondaryInstructors,
                Sections = [
                    new Section {
                        Title = "Komponenty a interaktivní UI",
                        Order = 1,
                        Lessons = [lessonReact1, lessonReact2]
                    }
                ]
            };

            var gitCourse = new Course {
                Title = "Git a týmová spolupráce",
                Description = "Od základních příkazů Gitu až po práci s větvemi, pull requesty, řešením konfliktů a code review.",
                Instructors = bothInstructors,
                Sections = [
                    new Section {
                        Title = "Workflow pro jednotlivce i tým",
                        Order = 1,
                        Lessons = [lessonGit1, lessonGit2]
                    }
                ]
            };

            var securityCourse = new Course {
                Title = "Úvod do kybernetické bezpečnosti",
                Description = "Seznamte se s nejčastějšími hrozbami, bezpečným ukládáním hesel, autentizací a ochranou webových aplikací.",
                AccessKey = "bezpecnost2026",
                Instructors = secondaryInstructors,
                Sections = [
                    new Section {
                        Title = "Základy autentizace a kryptografie",
                        Order = 1,
                        Lessons = [lessonSec1]
                    }
                ]
            };

            var algoCourse = new Course {
                Title = "Algoritmy a datové struktury",
                Description = "Pochopte principy třídění, vyhledávání, rekurze, stromů a grafů s důrazem na časovou a paměťovou složitost.",
                Instructors = primaryInstructors,
                Sections = [
                    new Section {
                        Title = "Analýza a základní datové struktury",
                        Order = 1,
                        Lessons = [lessonAlgo1, lessonAlgo2]
                    }
                ]
            };

            var testingCourse = new Course {
                Title = "Automatizované testování v .NET",
                Description = "Praktický kurz unit testů, integračních testů, mockování závislostí a testování webových endpointů.",
                Instructors = bothInstructors,
                Sections = [
                    new Section {
                        Title = "Testovací strategie",
                        Order = 1,
                        Lessons = [lessonTesting1, lessonTesting2]
                    }
                ]
            };

            dbContext.Courses.AddRange(
                csharpCourse,
                aspNetCourse,
                sqlCourse,
                reactCourse,
                gitCourse,
                securityCourse,
                algoCourse,
                testingCourse
            );

            await dbContext.SaveChangesAsync(ct);

            await SeedStudentActivityAsync(dbContext, student1, student2, student3,
                new CourseSeedReferences(csharpCourse, aspNetCourse, sqlCourse, reactCourse, gitCourse, securityCourse, algoCourse, testingCourse),
                new LessonSeedReferences(lessonCsharp1, lessonCsharp2, lessonCsharp3, lessonAsp1, lessonAsp2, lessonSec1, lessonSql1, lessonSql2, lessonReact1, lessonReact2, lessonGit1, lessonGit2, lessonAlgo1, lessonAlgo2, lessonTesting1, lessonTesting2),
                new QuizSeedReferences(csharpQuiz, aspQuiz, q1, q2, q3, qAsp1, q1Opt1, q1Opt2, q2Opt1, q2Opt2, q3Opt1, qAsp1Opt1),
                ct);
            await transaction.CommitAsync(ct);
        }, ct);
    }

    private async static Task SeedStudentActivityAsync(AppDbContext dbContext, User? student1, User? student2, User? student3, CourseSeedReferences courseReferences, LessonSeedReferences lessonReferences, QuizSeedReferences quizReferences, CancellationToken ct)
    {
        SeedStudent1Activity(dbContext, student1, courseReferences, lessonReferences, quizReferences);
        SeedStudent2Activity(dbContext, student2, courseReferences, lessonReferences, quizReferences);
        SeedStudent3Activity(dbContext, student3, courseReferences, lessonReferences, quizReferences);
        await dbContext.SaveChangesAsync(ct);
    }

    private static void SeedStudent1Activity(AppDbContext dbContext, User? student1, CourseSeedReferences courseReferences, LessonSeedReferences lessonReferences, QuizSeedReferences quizReferences)
    {
        var (csharpCourse, aspNetCourse, sqlCourse, reactCourse, gitCourse, securityCourse, algoCourse, testingCourse) = courseReferences;
        var (lessonCsharp1, lessonCsharp2, lessonCsharp3, lessonAsp1, lessonAsp2, lessonSec1, lessonSql1, lessonSql2, lessonReact1, lessonReact2, lessonGit1, lessonGit2, lessonAlgo1, lessonAlgo2, lessonTesting1, lessonTesting2) = lessonReferences;
        var (csharpQuiz, aspQuiz, q1, q2, q3, qAsp1, q1Opt1, q1Opt2, q2Opt1, q2Opt2, q3Opt1, qAsp1Opt1) = quizReferences;

        var enrollments = dbContext.Set<Enrollment>();
        var lessonProgresses = dbContext.Set<StudentLessonProgress>();
        var quizAttempts = dbContext.Set<QuizAttempt>();

        if (student1 is null)
            return;

        enrollments.AddRange(
            new Enrollment { StudentId = student1.Id, CourseId = csharpCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-7) },
            new Enrollment { StudentId = student1.Id, CourseId = aspNetCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-3) },
            new Enrollment { StudentId = student1.Id, CourseId = securityCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-1) },
            new Enrollment { StudentId = student1.Id, CourseId = sqlCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-12) },
            new Enrollment { StudentId = student1.Id, CourseId = gitCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-9) },
            new Enrollment { StudentId = student1.Id, CourseId = testingCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-2) }
        );

        lessonProgresses.AddRange(
            new StudentLessonProgress {
                StudentId = student1.Id,
                LessonId = lessonCsharp1.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-6)
            },
            new StudentLessonProgress {
                StudentId = student1.Id,
                LessonId = lessonCsharp2.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-5)
            },
            new StudentLessonProgress {
                StudentId = student1.Id,
                LessonId = lessonCsharp3.Id,
                IsCompleted = false,
                CompletedAtUtc = null
            },
            new StudentLessonProgress {
                StudentId = student1.Id,
                LessonId = lessonAsp1.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-2)
            },
            new StudentLessonProgress {
                StudentId = student1.Id,
                LessonId = lessonSql1.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-10)
            },
            new StudentLessonProgress {
                StudentId = student1.Id,
                LessonId = lessonSql2.Id,
                IsCompleted = false,
                CompletedAtUtc = null
            },
            new StudentLessonProgress {
                StudentId = student1.Id,
                LessonId = lessonGit1.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-7)
            },
            new StudentLessonProgress {
                StudentId = student1.Id,
                LessonId = lessonTesting1.Id,
                IsCompleted = false,
                CompletedAtUtc = null
            }
        );

        // Úspěšný pokus (6/6 bodů = 100 %)
        var passedAttempt = new QuizAttempt {
            QuizId = csharpQuiz.Id,
            AttempterId = student1.Id,
            StartedAtUtc = DateTime.UtcNow.AddDays(-5).AddMinutes(-8),
            SubmittedAtUtc = DateTime.UtcNow.AddDays(-5),
            ScorePercent = 100m,
            IsPassed = true,
            AttempterAnswers = [
                new AttempterAnswer {
                    QuestionId = q1.Id,
                    SelectedOptionIds = [q1Opt1.Id],
                    IsFullyCorrect = true,
                    AwardedPoints = 2
                },
                new AttempterAnswer {
                    QuestionId = q2.Id,
                    SelectedOptionIds = [q2Opt1.Id, q2Opt2.Id],
                    IsFullyCorrect = true,
                    AwardedPoints = 3
                },
                new AttempterAnswer {
                    QuestionId = q3.Id,
                    SelectedOptionIds = [q3Opt1.Id],
                    IsFullyCorrect = true,
                    AwardedPoints = 1
                }
            ]
        };

        // Rozpracovaný (neodevzdaný) pokus
        var inProgressAttempt = new QuizAttempt {
            QuizId = aspQuiz.Id,
            AttempterId = student1.Id,
            StartedAtUtc = DateTime.UtcNow.AddMinutes(-3),
            SubmittedAtUtc = null,
            ScorePercent = 0m,
            IsPassed = false
        };

        quizAttempts.AddRange(passedAttempt, inProgressAttempt);
    }

    private static void SeedStudent2Activity(AppDbContext dbContext, User? student2, CourseSeedReferences courseReferences, LessonSeedReferences lessonReferences, QuizSeedReferences quizReferences)
    {
        var (csharpCourse, aspNetCourse, sqlCourse, reactCourse, gitCourse, securityCourse, algoCourse, testingCourse) = courseReferences;
        var (lessonCsharp1, lessonCsharp2, lessonCsharp3, lessonAsp1, lessonAsp2, lessonSec1, lessonSql1, lessonSql2, lessonReact1, lessonReact2, lessonGit1, lessonGit2, lessonAlgo1, lessonAlgo2, lessonTesting1, lessonTesting2) = lessonReferences;
        var (csharpQuiz, aspQuiz, q1, q2, q3, qAsp1, q1Opt1, q1Opt2, q2Opt1, q2Opt2, q3Opt1, qAsp1Opt1) = quizReferences;

        var enrollments = dbContext.Set<Enrollment>();
        var lessonProgresses = dbContext.Set<StudentLessonProgress>();
        var quizAttempts = dbContext.Set<QuizAttempt>();

        if (student2 is null)
            return;

        enrollments.AddRange(
            new Enrollment { StudentId = student2.Id, CourseId = csharpCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-4) },
            new Enrollment { StudentId = student2.Id, CourseId = sqlCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-2) },
            new Enrollment { StudentId = student2.Id, CourseId = reactCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-8) },
            new Enrollment { StudentId = student2.Id, CourseId = gitCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-6) },
            new Enrollment { StudentId = student2.Id, CourseId = algoCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-5) }
        );

        lessonProgresses.AddRange(
            new StudentLessonProgress {
                StudentId = student2.Id,
                LessonId = lessonCsharp1.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-3)
            },
            new StudentLessonProgress {
                StudentId = student2.Id,
                LessonId = lessonReact1.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-6)
            },
            new StudentLessonProgress {
                StudentId = student2.Id,
                LessonId = lessonReact2.Id,
                IsCompleted = false,
                CompletedAtUtc = null
            },
            new StudentLessonProgress {
                StudentId = student2.Id,
                LessonId = lessonGit1.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-4)
            },
            new StudentLessonProgress {
                StudentId = student2.Id,
                LessonId = lessonAlgo1.Id,
                IsCompleted = false,
                CompletedAtUtc = null
            }
        );

        // Neúspěšný pokus (1/6 bodů = 16.67 %)
        var failedAttempt = new QuizAttempt {
            QuizId = csharpQuiz.Id,
            AttempterId = student2.Id,
            StartedAtUtc = DateTime.UtcNow.AddDays(-3).AddMinutes(-5),
            SubmittedAtUtc = DateTime.UtcNow.AddDays(-3),
            ScorePercent = 16.67m,
            IsPassed = false,
            AttempterAnswers = [
                new AttempterAnswer {
                    QuestionId = q1.Id,
                    SelectedOptionIds = [q1Opt2.Id],
                    IsFullyCorrect = false,
                    AwardedPoints = 0
                },
                new AttempterAnswer {
                    QuestionId = q2.Id,
                    SelectedOptionIds = [q2Opt1.Id],
                    IsFullyCorrect = false,
                    AwardedPoints = 0
                },
                new AttempterAnswer {
                    QuestionId = q3.Id,
                    SelectedOptionIds = [q3Opt1.Id],
                    IsFullyCorrect = true,
                    AwardedPoints = 1
                }
            ]
        };

        quizAttempts.Add(failedAttempt);
    }

    private static void SeedStudent3Activity(AppDbContext dbContext, User? student3, CourseSeedReferences courseReferences, LessonSeedReferences lessonReferences, QuizSeedReferences quizReferences)
    {
        var (csharpCourse, aspNetCourse, sqlCourse, reactCourse, gitCourse, securityCourse, algoCourse, testingCourse) = courseReferences;
        var (lessonCsharp1, lessonCsharp2, lessonCsharp3, lessonAsp1, lessonAsp2, lessonSec1, lessonSql1, lessonSql2, lessonReact1, lessonReact2, lessonGit1, lessonGit2, lessonAlgo1, lessonAlgo2, lessonTesting1, lessonTesting2) = lessonReferences;
        var (csharpQuiz, aspQuiz, q1, q2, q3, qAsp1, q1Opt1, q1Opt2, q2Opt1, q2Opt2, q3Opt1, qAsp1Opt1) = quizReferences;

        var enrollments = dbContext.Set<Enrollment>();
        var lessonProgresses = dbContext.Set<StudentLessonProgress>();
        var quizAttempts = dbContext.Set<QuizAttempt>();

        if (student3 is null)
            return;

        enrollments.AddRange(
            new Enrollment { StudentId = student3.Id, CourseId = aspNetCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-11) },
            new Enrollment { StudentId = student3.Id, CourseId = testingCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-7) },
            new Enrollment { StudentId = student3.Id, CourseId = securityCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-5) },
            new Enrollment { StudentId = student3.Id, CourseId = reactCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-3) }
        );

        lessonProgresses.AddRange(
            new StudentLessonProgress {
                StudentId = student3.Id,
                LessonId = lessonAsp1.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-9)
            },
            new StudentLessonProgress {
                StudentId = student3.Id,
                LessonId = lessonAsp2.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-8)
            },
            new StudentLessonProgress {
                StudentId = student3.Id,
                LessonId = lessonTesting1.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-5)
            },
            new StudentLessonProgress {
                StudentId = student3.Id,
                LessonId = lessonTesting2.Id,
                IsCompleted = false,
                CompletedAtUtc = null
            },
            new StudentLessonProgress {
                StudentId = student3.Id,
                LessonId = lessonSec1.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-4)
            },
            new StudentLessonProgress {
                StudentId = student3.Id,
                LessonId = lessonReact1.Id,
                IsCompleted = false,
                CompletedAtUtc = null
            }
        );

        quizAttempts.Add(new QuizAttempt {
            QuizId = aspQuiz.Id,
            AttempterId = student3.Id,
            StartedAtUtc = DateTime.UtcNow.AddDays(-6).AddMinutes(-10),
            SubmittedAtUtc = DateTime.UtcNow.AddDays(-6),
            ScorePercent = 100m,
            IsPassed = true,
            AttempterAnswers = [
                new AttempterAnswer {
                    QuestionId = qAsp1.Id,
                    SelectedOptionIds = [qAsp1Opt1.Id],
                    IsFullyCorrect = true,
                    AwardedPoints = 2
                }
            ]
        });
    }

    private async static Task ExecuteWithLockAsync(AppDbContext dbContext, string lockName, Func<Task> action, CancellationToken cancellationToken)
    {
        bool canUnlockDbMutex = false;
        await dbContext.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await using (var lockCmd = dbContext.Database.GetDbConnection().CreateCommand())
            {
                lockCmd.CommandText = "SELECT GET_LOCK(@lockName, 30);";
                var param = lockCmd.CreateParameter();
                param.ParameterName = "@lockName";
                param.Value = lockName;
                lockCmd.Parameters.Add(param);

                object? result = await lockCmd.ExecuteScalarAsync(cancellationToken);
                if (result is null or DBNull || Convert.ToInt32(result) != 1)
                    throw new TimeoutException(string.Format(Resources.ErrorDatabaseLockAcquisitionFailed, lockName));

                canUnlockDbMutex = true;
            }

            await action();
        }
        finally
        {
            if (canUnlockDbMutex)
            {
                await using var releaseCmd = dbContext.Database.GetDbConnection().CreateCommand();
                releaseCmd.CommandText = "SELECT RELEASE_LOCK(@lockName);";
                var param = releaseCmd.CreateParameter();
                param.ParameterName = "@lockName";
                param.Value = lockName;
                releaseCmd.Parameters.Add(param);

                await releaseCmd.ExecuteScalarAsync(CancellationToken.None);
            }
        }
    }

    private sealed record CourseSeedReferences(
        Course CsharpCourse,
        Course AspNetCourse,
        Course SqlCourse,
        Course ReactCourse,
        Course GitCourse,
        Course SecurityCourse,
        Course AlgoCourse,
        Course TestingCourse);

    private sealed record LessonSeedReferences(
        Lesson LessonCsharp1,
        Lesson LessonCsharp2,
        Lesson LessonCsharp3,
        Lesson LessonAsp1,
        Lesson LessonAsp2,
        Lesson LessonSec1,
        Lesson LessonSql1,
        Lesson LessonSql2,
        Lesson LessonReact1,
        Lesson LessonReact2,
        Lesson LessonGit1,
        Lesson LessonGit2,
        Lesson LessonAlgo1,
        Lesson LessonAlgo2,
        Lesson LessonTesting1,
        Lesson LessonTesting2);

    private sealed record QuizSeedReferences(
        Quiz CsharpQuiz,
        Quiz AspQuiz,
        Question Q1,
        Question Q2,
        Question Q3,
        Question QAsp1,
        AnswerOption Q1Opt1,
        AnswerOption Q1Opt2,
        AnswerOption Q2Opt1,
        AnswerOption Q2Opt2,
        AnswerOption Q3Opt1,
        AnswerOption QAsp1Opt1);
}