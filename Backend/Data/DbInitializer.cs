using Backend.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Backend.Data;

public static class DbInitializer {
    public async static Task SeedDevelopmentDataIfEmptyAsync(IDbContextFactory<AppDbContext> dbContextFactory, CancellationToken ct = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(ct);

        await ExecuteWithLockAsync(dbContext, "nnpro_seed_development_data", async () => {
            if (await dbContext.Users.AnyAsync(ct) || await dbContext.Courses.AnyAsync(ct))
                return;

            await SeedUsersAsync(dbContextFactory, ct);
            await SeedCoursesAsync(dbContextFactory, ct);
        }, ct);
    }

    private async static Task SeedUsersAsync(IDbContextFactory<AppDbContext> dbContextFactory, CancellationToken ct = default)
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

    private async static Task SeedCoursesAsync(IDbContextFactory<AppDbContext> dbContextFactory, CancellationToken ct = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(ct);

        await ExecuteWithLockAsync(dbContext, "nnpro_seed_courses", async () => {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);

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

            var q3 = CreateTrueFalseQuestion("Typ `string` je v C# neměnný (immutable).", true);
            var q4 = CreateQuestion(
                "Který operátor vrátí zbytek po celočíselném dělení?",
                QuestionType.SingleChoice,
                1,
                ("%", true),
                ("/", false),
                ("//", false),
                ("**", false));
            var q5 = CreateQuestion(
                "Které z těchto typů jsou celočíselné typy v C#?",
                QuestionType.MultipleChoice,
                2,
                ("int", true),
                ("long", true),
                ("decimal", false),
                ("bool", false));
            var q6 = CreateTrueFalseQuestion("Výraz `10 / 3` typu `int` v C# vrátí hodnotu `3`.", true);
            var q7 = CreateQuestion(
                "Jaký je výsledek výrazu `5 + 2 * 3`?",
                QuestionType.SingleChoice,
                1,
                ("21", false),
                ("11", true),
                ("15", false),
                ("10", false));

            var csharpQuiz = new Quiz {
                Title = "Ověření znalostí: Základy C#",
                MaxAttempts = 3,
                TimeLimitSeconds = 600,
                PassingThresholdPercent = 70m,
                RandomizeQuestions = true,
                RandomizeAnswers = true,
                Questions = [q1, q2, q3]
            };

            var csharpMethodsQuiz = new Quiz {
                Title = "C#: Metody, kolekce a operátory",
                MaxAttempts = 3,
                TimeLimitSeconds = 600,
                PassingThresholdPercent = 70m,
                RandomizeQuestions = true,
                RandomizeAnswers = true,
                Questions = [q4, q5, q6, q7]
            };

            var qAsp1 = CreateQuestion(
                "Která metoda v EF Core načte navigační vlastnost v jednom dotazu (eager loading)?",
                QuestionType.SingleChoice,
                2,
                (".Include()", true),
                (".AsNoTracking()", false),
                (".SaveChangesAsync()", false),
                (".ToList()", false));
            var qAsp2 = CreateQuestion(
                "Které z těchto typů jsou běžně registrované jako služby v ASP.NET Core DI kontejneru?",
                QuestionType.MultipleChoice,
                2,
                ("Scoped", true),
                ("Singleton", true),
                ("Transient", true),
                ("RequestOnly", false));
            var qAsp3 = CreateTrueFalseQuestion("Metoda `SaveChangesAsync` uloží změny sledované kontextem do databáze.", true);
            var qAsp4 = CreateQuestion(
                "K čemu slouží DTO v REST API?",
                QuestionType.SingleChoice,
                2,
                ("K oddělení kontraktu API od interních databázových entit", true),
                ("K automatickému šifrování databáze", false),
                ("K nahrazení HTTP status kódů", false),
                ("K ukládání sessions na klientovi", false));
            var qAsp5 = CreateTrueFalseQuestion("`AsNoTracking` je vhodné použít pro dotaz, jehož výsledky nebudeme upravovat.", true);

            var aspQuiz = new Quiz {
                Title = "Kvíz: ASP.NET Core & EF Core",
                MaxAttempts = 2,
                TimeLimitSeconds = 900,
                PassingThresholdPercent = 75m,
                RandomizeQuestions = false,
                RandomizeAnswers = true,
                Questions = [qAsp1]
            };

            var aspSecurityQuiz = new Quiz {
                Title = "ASP.NET Core: DI, DTO a dotazování",
                MaxAttempts = 3,
                TimeLimitSeconds = 720,
                PassingThresholdPercent = 70m,
                RandomizeQuestions = true,
                RandomizeAnswers = true,
                Questions = [qAsp2, qAsp3, qAsp4, qAsp5]
            };

            var sqlQuiz = new Quiz {
                Title = "SQL: Relační model a dotazy",
                MaxAttempts = 3,
                TimeLimitSeconds = 720,
                PassingThresholdPercent = 70m,
                RandomizeQuestions = true,
                RandomizeAnswers = true,
                Questions = [
                    CreateQuestion(
                        "Který klíč jednoznačně identifikuje řádek tabulky?",
                        QuestionType.SingleChoice,
                        1,
                        ("Primární klíč", true),
                        ("Cizí klíč", false),
                        ("Index", false),
                        ("Alias", false)),
                    CreateQuestion(
                        "Které z těchto příkazů slouží ke čtení nebo změně dat?",
                        QuestionType.MultipleChoice,
                        2,
                        ("SELECT", true),
                        ("INSERT", true),
                        ("UPDATE", true),
                        ("GRANT", false)),
                    CreateTrueFalseQuestion("`LEFT JOIN` zachová všechny řádky z levé tabulky, i když pro ně neexistuje shoda v pravé tabulce.", true),
                    CreateQuestion(
                        "Která klauzule filtruje skupiny vytvořené pomocí `GROUP BY`?",
                        QuestionType.SingleChoice,
                        1,
                        ("WHERE", false),
                        ("HAVING", true),
                        ("ORDER BY", false),
                        ("DISTINCT", false)),
                    CreateTrueFalseQuestion("Primární klíč může obsahovat hodnotu `NULL`.", false)
                ]
            };

            var reactQuiz = new Quiz {
                Title = "React a TypeScript: Komponenty a stav",
                MaxAttempts = 3,
                TimeLimitSeconds = 720,
                PassingThresholdPercent = 70m,
                RandomizeQuestions = true,
                RandomizeAnswers = true,
                Questions = [
                    CreateQuestion(
                        "K čemu slouží `props` v React komponentě?",
                        QuestionType.SingleChoice,
                        1,
                        ("K předávání dat z rodičovské komponenty", true),
                        ("K přímému zápisu do databáze", false),
                        ("K definici CSS proměnných", false),
                        ("K automatickému směrování URL", false)),
                    CreateQuestion(
                        "Které hooky jsou součástí Reactu?",
                        QuestionType.MultipleChoice,
                        2,
                        ("useState", true),
                        ("useEffect", true),
                        ("useRouteTable", false),
                        ("useDatabase", false)),
                    CreateTrueFalseQuestion("Komponenta Reactu může při každém renderu přímo měnit props.", false),
                    CreateQuestion(
                        "Co obvykle vrací volání `useState`?",
                        QuestionType.SingleChoice,
                        1,
                        ("Dvojici aktuální hodnoty a funkce pro její změnu", true),
                        ("Promise a callback", false),
                        ("Pouze hodnotu stavu", false),
                        ("DOM element a ref", false)),
                    CreateTrueFalseQuestion("TypeScript typová kontrola sama o sobě validuje data přijatá za běhu z HTTP API.", false)
                ]
            };

            var gitQuiz = new Quiz {
                Title = "Git workflow a code review",
                MaxAttempts = 3,
                TimeLimitSeconds = 600,
                PassingThresholdPercent = 70m,
                RandomizeQuestions = true,
                RandomizeAnswers = true,
                Questions = [
                    CreateQuestion(
                        "Který příkaz vytvoří novou větev a přepne na ni?",
                        QuestionType.SingleChoice,
                        1,
                        ("git switch -c feature/nova-funkce", true),
                        ("git merge feature/nova-funkce", false),
                        ("git status --branch", false),
                        ("git push --delete", false)),
                    CreateQuestion(
                        "Které příkazy mohou zobrazit změny v pracovním stromu?",
                        QuestionType.MultipleChoice,
                        2,
                        ("git diff", true),
                        ("git status", true),
                        ("git log", false),
                        ("git tag", false)),
                    CreateTrueFalseQuestion("Commit vytvořený lokálně se automaticky objeví na vzdáleném repozitáři.", false),
                    CreateQuestion(
                        "Co je hlavním účelem code review?",
                        QuestionType.SingleChoice,
                        1,
                        ("Zachytit problémy a zlepšit srozumitelnost změn před jejich začleněním", true),
                        ("Nahradit automatické testy", false),
                        ("Změnit autora všech commitů", false),
                        ("Zabránit používání větví", false))
                ]
            };

            var securityQuiz = new Quiz {
                Title = "Bezpečnost: Hesla a webová autentizace",
                MaxAttempts = 2,
                TimeLimitSeconds = 720,
                PassingThresholdPercent = 75m,
                RandomizeQuestions = true,
                RandomizeAnswers = true,
                Questions = [
                    CreateQuestion(
                        "Proč se hesla ukládají pomocí pomalé jednosměrné hashovací funkce se salt?",
                        QuestionType.SingleChoice,
                        2,
                        ("Aby případný únik databáze neodhalil hesla v původní podobě", true),
                        ("Aby bylo možné heslo obnovit bez uživatele", false),
                        ("Aby se odstranila potřeba autorizace", false),
                        ("Aby mělo každé heslo stejnou délku", false)),
                    CreateQuestion(
                        "Které vlastnosti zlepšují bezpečnost refresh tokenů?",
                        QuestionType.MultipleChoice,
                        2,
                        ("Ukládání pouze jejich hashů na serveru", true),
                        ("Rotace při použití", true),
                        ("Vkládání do URL query stringu", false),
                        ("Neomezená platnost", false)),
                    CreateTrueFalseQuestion("JWT payload je automaticky zašifrovaný a nelze jej přečíst bez tajného klíče.", false),
                    CreateQuestion(
                        "K čemu slouží parametr `HttpOnly` u cookie?",
                        QuestionType.SingleChoice,
                        1,
                        ("Zabraňuje přístupu ke cookie z JavaScriptu v prohlížeči", true),
                        ("Šifruje obsah cookie na serveru", false),
                        ("Vynucuje její odeslání pouze přes POST", false),
                        ("Zakazuje cookie na HTTPS", false)),
                    CreateTrueFalseQuestion("Autorizaci je nutné ověřovat na serveru, i když frontend skrývá nepovolené ovládací prvky.", true)
                ]
            };

            var algorithmsQuiz = new Quiz {
                Title = "Algoritmy a datové struktury",
                MaxAttempts = 3,
                TimeLimitSeconds = 720,
                PassingThresholdPercent = 70m,
                RandomizeQuestions = true,
                RandomizeAnswers = true,
                Questions = [
                    CreateQuestion(
                        "Jaká je časová složitost binárního vyhledávání v seřazeném poli?",
                        QuestionType.SingleChoice,
                        2,
                        ("O(log n)", true),
                        ("O(n)", false),
                        ("O(n log n)", false),
                        ("O(1) pro libovolnou velikost vstupu", false)),
                    CreateQuestion(
                        "Která struktura typicky umožňuje efektivní práci FIFO?",
                        QuestionType.SingleChoice,
                        1,
                        ("Fronta", true),
                        ("Zásobník", false),
                        ("Binární halda", false),
                        ("Hash set", false)),
                    CreateTrueFalseQuestion("Průchod do hloubky (DFS) lze implementovat pomocí zásobníku nebo rekurze.", true),
                    CreateQuestion(
                        "Které algoritmy mají typickou časovou složitost O(n log n)?",
                        QuestionType.MultipleChoice,
                        2,
                        ("Merge sort", true),
                        ("Heap sort", true),
                        ("Linear search", false),
                        ("Bubble sort v nejhorším případě", false)),
                    CreateTrueFalseQuestion("V neorientovaném grafu představuje každá hrana obousměrné spojení.", true)
                ]
            };

            var testingQuiz = new Quiz {
                Title = "Testování aplikací v .NET",
                MaxAttempts = 3,
                TimeLimitSeconds = 720,
                PassingThresholdPercent = 70m,
                RandomizeQuestions = true,
                RandomizeAnswers = true,
                Questions = [
                    CreateQuestion(
                        "Co znamenají části vzoru Arrange–Act–Assert?",
                        QuestionType.SingleChoice,
                        1,
                        ("Příprava, vykonání akce, ověření výsledku", true),
                        ("Registrace, autorizace, audit", false),
                        ("Build, publish, deploy", false),
                        ("Mock, stub, spy", false)),
                    CreateQuestion(
                        "Co je vhodné ověřovat integračním testem webového API?",
                        QuestionType.MultipleChoice,
                        2,
                        ("HTTP status a tvar odpovědi", true),
                        ("Spolupráci endpointu s databázovou vrstvou", true),
                        ("Soukromou implementační proměnnou jiné třídy", false),
                        ("Barvu editoru vývojáře", false)),
                    CreateTrueFalseQuestion("Unit test by měl být pokud možno izolovaný od externí databáze a sítě.", true),
                    CreateQuestion(
                        "K čemu slouží testovací double typu mock?",
                        QuestionType.SingleChoice,
                        1,
                        ("Nahrazuje závislost a umožňuje řídit nebo ověřovat její interakce", true),
                        ("Automaticky vytváří produkční databázové migrace", false),
                        ("Nahrazuje kompilátor", false),
                        ("Zrychluje HTTP přenos kompresí", false)),
                    CreateTrueFalseQuestion("Test závislý na pořadí spuštění ostatních testů je obvykle robustní a nezávislý.", false)
                ]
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
                    },
                    CreateSection("Metody, kolekce a výjimky", 3, csharpMethodsQuiz,
                        CreateLesson("Metody a parametry", "# Metody v C#\n\nMetody pojmenovávají opakovaně použitelnou logiku. Parametry mohou být předávány hodnotou nebo pomocí `ref` a `out`; návratový typ popisuje výsledek volání.", 1, "https://example.com/videos/csharp-methods"),
                        CreateLesson("Kolekce a generické typy", "# Kolekce\n\n`List<T>`, `Dictionary<TKey, TValue>` a `HashSet<T>` uchovávají skupiny hodnot. Generické typy zachovávají typovou bezpečnost bez zbytečného přetypování.", 2,
                            attachments: [CreateAttachment("kolekce-v-csharp.pdf", "application/pdf", 186_000)]),
                        CreateLesson("Výjimky a jejich zpracování", "# Výjimky\n\nNeočekávané situace zachycujeme pomocí `try`/`catch` a prostředky uvolňujeme přes `using`. Výjimky používej pro chybové stavy, ne jako běžné řízení programu.", 3)),
                    CreateSection("LINQ a asynchronní programování", 4,
                        CreateLesson("LINQ: filtrování a projekce", "# LINQ\n\n`Where` filtruje prvky, `Select` vytváří projekci a `OrderBy` řadí výsledek. Odložené vykonání znamená, že dotaz běží až při enumeraci.", 1),
                        CreateLesson("Async a await", "# Asynchronní metody\n\n`async` a `await` umožňují neblokující čekání na I/O. `Task<T>` reprezentuje budoucí výsledek; synchronní CPU práci samotné `await` nezrychlí.", 2, "https://example.com/videos/csharp-async"),
                        CreateLesson("Základy jednotkových testů", "# Testování metod\n\nTest rozděl na přípravu, vykonání a ověření. Pokrývej běžné případy, hraniční hodnoty i neplatné vstupy.", 3)),
                    CreateSection("Design patterns and clean code", 5,
                        CreateLesson("Composition over inheritance", "# Composition over inheritance\n\nPrefer small objects composed behind clear interfaces when behavior needs to vary independently. Inheritance is useful when the subtype truly preserves the base type's contract.", 1, "https://example.com/videos/csharp-composition"),
                        CreateLesson("Dependency injection in practice", "# Dependency injection\n\nConstructor injection makes required dependencies explicit and keeps application logic testable. Keep registrations near the composition root.", 2,
                            attachments: [CreateAttachment("dependency-injection-exercise.zip", "application/zip", 32_768)]),
                        CreateLesson("Refactoring legacy methods", "# Refactoring safely\n\nCharacterization tests capture existing behavior before changing structure. Make one small transformation at a time and keep the suite green.", 3)),
                    CreateSection("Working with files and diagnostics", 6,
                        CreateLesson("Streams and asynchronous file I/O", "# Streams\n\nUse `FileStream` for large files and asynchronous APIs when waiting on storage. Dispose streams deterministically with `await using` where supported.", 1),
                        CreateLesson("Structured logging", "# Structured logging\n\nLog events with named properties instead of interpolated strings. Include useful identifiers, but never write passwords, tokens, or private payloads.", 2),
                        CreateLesson("Configuration and options", "# Options pattern\n\nBind related configuration to a typed options class, validate it on startup, and keep secret values outside committed settings files.", 3,
                            attachments: [CreateAttachment("options-pattern-lab.md", "text/markdown", 3_584)]))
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
                    },
                    CreateSection("Autentizace a autorizace API", 3, aspSecurityQuiz,
                        CreateLesson("Autentizace pomocí bearer tokenů", "# Bearer tokeny\n\nKlient posílá přístupový token v hlavičce `Authorization: Bearer`. Server ověří podpis, platnost, issuer a audience tokenu.", 1,
                            "https://example.com/videos/aspnet-bearer-tokens"),
                        CreateLesson("Autorizace podle rolí a zásad", "# Autorizace\n\nAutentizace určuje, kdo uživatel je; autorizace rozhoduje, co smí provést. Přístupová pravidla vynucuj na serveru pomocí rolí nebo policy.", 2,
                            attachments: [CreateAttachment("autorizace-api-checklist.md", "text/markdown", 4_096)]),
                        CreateLesson("Validace vstupu a Problem Details", "# Validace API\n\nVstupní DTO validuj na hranici API. Chyby vracej konzistentním formátem Problem Details bez interních detailů implementace.", 3)),
                    CreateSection("Nasazení a provoz", 4,
                        CreateLesson("Konfigurace podle prostředí", "# Konfigurace aplikace\n\nTajné hodnoty nepatří do zdrojového kódu. Načítej je z prostředí nebo správce secrets a při startu ověř povinné nastavení.", 1),
                        CreateLesson("Health checks a logování", "# Provozní diagnostika\n\nHealth endpointy rozlišují dostupnost procesu a jeho závislostí. Strukturované logy mají obsahovat kontext, ale ne hesla ani tokeny.", 2),
                        CreateLesson("Kontejnery a graceful shutdown", "# Kontejnerizace\n\nAplikace má běžet s nejnižšími potřebnými oprávněními a při ukončení korektně dokončit nebo zrušit probíhající práci.", 3)),
                    CreateSection("Background processing and messaging", 5,
                        CreateLesson("Hosted services and cancellation", "# Background services\n\nA hosted service should observe the stopping token, avoid blocking startup, and release resources when the host shuts down.", 1),
                        CreateLesson("Reliable message handling", "# Message processing\n\nAssume messages may be delivered more than once. Idempotent handlers and explicit retry limits prevent duplicate side effects and endless retry loops.", 2,
                            attachments: [CreateAttachment("message-handler-checklist.pdf", "application/pdf", 74_752)]),
                        CreateLesson("Outbox pattern overview", "# Transactional outbox\n\nPersist domain changes and outgoing events in the same database transaction. A separate dispatcher publishes pending events and marks them delivered.", 3)),
                    CreateSection("API versioning and documentation", 6,
                        CreateLesson("Designing stable API contracts", "# Stable contracts\n\nTreat response shapes as public contracts. Add optional fields carefully, document breaking changes, and avoid exposing persistence entities directly.", 1),
                        CreateLesson("OpenAPI as a collaboration tool", "# OpenAPI\n\nAn accurate OpenAPI document supports client generation, exploratory testing, and review of endpoint behavior before implementation is complete.", 2),
                        CreateLesson("Pagination, filtering, and sorting", "# Collection endpoints\n\nSet reasonable page-size limits, validate sort fields against an allowlist, and use deterministic ordering so clients can navigate results consistently.", 3,
                            attachments: [CreateAttachment("api-pagination-examples.json", "application/json", 2_048)]))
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
                    },
                    CreateSection("Návrh schématu a integrita dat", 2, sqlQuiz,
                        CreateLesson("Normalizace tabulek", "# Normalizace\n\nNormalizace omezuje duplicity a anomálie při zápisu. Každý sloupec by měl popisovat klíč, celý klíč a nic než klíč.", 1),
                        CreateLesson("Cizí klíče a referenční integrita", "# Relace\n\nCizí klíč propojuje řádky tabulek a databáze může vynucovat, aby odkazovaný záznam existoval.", 2, "https://example.com/videos/sql-foreign-keys"),
                        CreateLesson("Indexy a jejich kompromisy", "# Indexy\n\nIndexy urychlují vybrané dotazy za cenu místa a pomalejších zápisů. Indexuj podle skutečných přístupových vzorů a ověřuj plán dotazu.", 3,
                            attachments: [CreateAttachment("sql-indexy-priklady.sql", "text/plain", 5_120)])),
                    CreateSection("Pokročilé dotazy a transakce", 3,
                        CreateLesson("Poddotazy a CTE", "# Složitější dotazy\n\nCommon Table Expressions pojmenovávají mezivýsledky a mohou zlepšit čitelnost složitějšího SQL.", 1),
                        CreateLesson("Transakce a izolace", "# Transakce\n\nTransakce seskupuje změny, které mají proběhnout atomicky. Úroveň izolace určuje, jak souběžné transakce vidí rozpracovaná data.", 2),
                        CreateLesson("Stránkování a řazení", "# Stránkování\n\nStabilní stránkování vyžaduje deterministické řazení. U velkých datasetů může být vhodnější keyset pagination než vysoký offset.", 3)),
                    CreateSection("Analytics and window functions", 4,
                        CreateLesson("Window functions", "# Window functions\n\nWindow functions calculate values across related rows without collapsing them like `GROUP BY`. Use `PARTITION BY` and `ORDER BY` to define each window.", 1, "https://example.com/videos/sql-window-functions"),
                        CreateLesson("Common table expressions for reports", "# Readable reporting queries\n\nBuild analytical queries in named stages: filter the source set, calculate aggregates, then join descriptive dimensions for presentation.", 2),
                        CreateLesson("Reading query execution plans", "# Query plans\n\nInspect estimated rows, join strategies, and index usage before optimizing. Confirm improvements with representative data and measured timings.", 3,
                            attachments: [CreateAttachment("query-plan-exercise.sql", "text/plain", 6_144)])),
                    CreateSection("Data imports and safe schema changes", 5,
                        CreateLesson("Importing CSV data safely", "# Data imports\n\nValidate encoding, headers, required fields, and duplicate keys before writing imported records. Report rejected rows without logging sensitive values.", 1),
                        CreateLesson("Online schema migration basics", "# Safe migrations\n\nFor high-availability systems, separate additive schema changes from application rollout and destructive cleanup. Check compatibility with old and new application versions.", 2),
                        CreateLesson("Backups and restore drills", "# Recovery practice\n\nA backup is useful only if it can be restored. Schedule restore drills and verify both data integrity and recovery time.", 3))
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
                    },
                    CreateSection("Kompozice a navigace", 2, reactQuiz,
                        CreateLesson("Kompozice komponent", "# Komponenty\n\nKomponentu rozděl podle odpovědnosti a skládáním menších komponent vytvářej větší obrazovky. Props tvoří explicitní rozhraní mezi rodičem a potomkem.", 1),
                        CreateLesson("Navigace v jednostránkové aplikaci", "# Routing\n\nRouter mapuje URL na obrazovku a podporuje parametry i vnořené layouty. Chráněná stránka musí být doplněna odpovídající autorizací API.", 2),
                        CreateLesson("Správa formulářů", "# Formuláře\n\nFormulář drží vstup uživatele, validuje jej a při odeslání převádí na DTO očekávané API.", 3,
                            attachments: [CreateAttachment("formulare-checklist.pdf", "application/pdf", 98_304)])),
                    CreateSection("Přístupnost a výkon", 3,
                        CreateLesson("Přístupné ovládací prvky", "# Přístupnost\n\nPoužívej sémantické HTML, viditelný focus, popisky formulářových polí a klávesnicí ovladatelné interakce.", 1),
                        CreateLesson("Optimalizace načítání", "# Výkon frontendu\n\nNačítej velké části aplikace podle potřeby, omez zbytečné renderování a měř výkon na realistických zařízeních.", 2),
                        CreateLesson("Testování UI", "# Testování komponent\n\nTestuj chování, které uživatel skutečně pozoruje: přístupné názvy, interakce a stav po dokončení požadavku.", 3)),
                    CreateSection("State management and data fetching", 4,
                        CreateLesson("Choosing local and shared state", "# State ownership\n\nKeep state close to the components that use it. Promote it only when multiple parts of the interface need a consistent source of truth.", 1),
                        CreateLesson("Loading, error, and empty states", "# Async UI states\n\nEvery data-driven screen should communicate loading, failure, empty results, and success. Preserve useful context when a retry is possible.", 2,
                            attachments: [CreateAttachment("async-ui-state-matrix.csv", "text/csv", 1_536)]),
                        CreateLesson("Caching and invalidation", "# Client-side caching\n\nA cache needs explicit freshness and invalidation rules. Update or refetch affected data after mutations so the UI does not present stale results.", 3)),
                    CreateSection("Internationalization and forms", 5,
                        CreateLesson("Translating interface text", "# Internationalization\n\nKeep user-facing strings in locale resources, interpolate values safely, and allow layouts to expand for longer translations.", 1),
                        CreateLesson("Accessible form validation", "# Form validation\n\nAssociate errors with fields, announce validation feedback to assistive technology, and validate on both client and server.", 2),
                        CreateLesson("Dates, numbers, and locale formatting", "# Locale-aware formatting\n\nUse locale-aware formatters for dates and numbers. Store timestamps consistently and convert them for display at the boundary.", 3,
                            attachments: [CreateAttachment("i18n-form-exercises.md", "text/markdown", 2_560)]))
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
                    },
                    CreateSection("Větvení a řešení konfliktů", 2, gitQuiz,
                        CreateLesson("Strategie větvení", "# Větve\n\nKrátce žijící větve usnadňují review a snižují rozsah konfliktů. Před sdílením ověř, že větev vychází z aktuálního základu.", 1),
                        CreateLesson("Řešení merge konfliktů", "# Konflikty při merge\n\nPři konfliktu porovnej záměr obou změn, uprav výsledný soubor a spusť relevantní testy před vytvořením commitu.", 2),
                        CreateLesson("Rebase a čistá historie", "# Rebase\n\nRebase přehrává commity na nový základ. Již sdílenou historii přepisuj jen po dohodě s týmem.", 3)),
                    CreateSection("Pull requesty a automatizace", 3,
                        CreateLesson("Kvalitní pull request", "# Pull request\n\nPopiš důvod změny, její rozsah a způsob ověření. Malé, soustředěné změny se reviewují snadněji.", 1),
                        CreateLesson("CI kontrola změn", "# Continuous Integration\n\nAutomatické buildy, testy a statická analýza poskytují zpětnou vazbu při každé změně.", 2),
                        CreateLesson("Bezpečná práce s historií", "# Ochrana historie\n\nNikdy necommituj tajné klíče. Pokud se secret dostane do historie, nestačí jej pouze smazat z posledního commitu — je třeba ho zneplatnit.", 3)),
                    CreateSection("Release management and repository hygiene", 4,
                        CreateLesson("Semantic versioning and changelogs", "# Release notes\n\nCommunicate user-visible changes, migration requirements, and known limitations. Follow the versioning policy used by the project rather than guessing compatibility.", 1),
                        CreateLesson("Git tags and reproducible releases", "# Reproducible releases\n\nTag reviewed commits and record the source revision used to build an artifact. Build output should be traceable to its source and dependencies.", 2),
                        CreateLesson("Keeping a repository maintainable", "# Repository hygiene\n\nRemove generated output from version control, keep ignore rules current, and document repeatable development commands.", 3)),
                    CreateSection("Collaborating across time zones", 5,
                        CreateLesson("Small, reviewable changes", "# Collaborative delivery\n\nA focused change makes review faster and reduces merge conflicts. Split independent work without hiding dependencies between changes.", 1),
                        CreateLesson("Writing useful review comments", "# Constructive review\n\nExplain the risk or maintainability concern, suggest a concrete direction, and distinguish blockers from optional improvements.", 2),
                        CreateLesson("Resolving feedback with context", "# Review follow-up\n\nReply with the change or rationale, rerun relevant checks, and resolve threads only when the concern has been addressed.", 3))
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
                    },
                    CreateSection("Webové hrozby a obrana", 2, securityQuiz,
                        CreateLesson("Cross-site scripting", "# XSS\n\nXSS vzniká, když se nedůvěryhodný obsah interpretuje jako kód v prohlížeči. Escapuj výstup a sanitizuj povolené HTML.", 1),
                        CreateLesson("CSRF a bezpečné cookies", "# CSRF\n\nPro požadavky měnící stav ověř původ požadavku a používej odpovídající ochranu proti CSRF. Cookie nastav podle potřeb `Secure`, `HttpOnly` a `SameSite`.", 2),
                        CreateLesson("Omezení přístupu a nejmenší oprávnění", "# Princip nejmenších oprávnění\n\nKaždý endpoint musí ověřit oprávnění pro konkrétní zdroj. Skrytí tlačítka ve frontendu není bezpečnostní kontrola.", 3,
                            attachments: [CreateAttachment("web-security-review.md", "text/markdown", 6_144)])),
                    CreateSection("Tajemství, audit a incidenty", 3,
                        CreateLesson("Správa tajných hodnot", "# Secrets management\n\nPoužívej oddělené klíče pro prostředí, omez jejich přístup a pravidelně rotuj hodnoty, které mohly být odhaleny.", 1),
                        CreateLesson("Bezpečnostní auditní logy", "# Audit\n\nZaznamenávej důležité bezpečnostní události s identitou aktéra a cílem, ale nikdy neloguj přístupové tokeny ani hesla.", 2),
                        CreateLesson("Základy reakce na incident", "# Reakce na incident\n\nNejprve omez dopad, uchovej potřebné důkazy, zneplatni kompromitované přihlašovací údaje a zdokumentuj nápravná opatření.", 3)),
                    CreateSection("Threat modeling and secure coding", 4,
                        CreateLesson("Threat modeling a small feature", "# Threat modeling\n\nIdentify assets, trust boundaries, entry points, and likely abuse cases before implementation. Revisit the model when the feature or its exposure changes.", 1,
                            attachments: [CreateAttachment("threat-model-worksheet.md", "text/markdown", 4_608)]),
                        CreateLesson("Validating untrusted input", "# Input validation\n\nValidate type, length, range, and allowed values at system boundaries. Use parameterized database queries and context-appropriate output encoding.", 2),
                        CreateLesson("Dependency and supply-chain risks", "# Dependency security\n\nReview dependency provenance, update vulnerable packages, and minimize unnecessary dependencies. Lockfiles improve reproducibility but do not replace review.", 3)),
                    CreateSection("Privacy and data protection", 5,
                        CreateLesson("Data minimization", "# Privacy by design\n\nCollect only data required for a stated purpose. Define retention periods and remove data when it is no longer needed.", 1),
                        CreateLesson("Encryption at rest and in transit", "# Protecting stored data\n\nUse authenticated transport and protect sensitive stored data with managed keys. Plan key backup, rotation, and recovery before an incident.", 2),
                        CreateLesson("Responsible security disclosure", "# Coordinated disclosure\n\nProvide a clear reporting channel, acknowledge reports promptly, and coordinate remediation and communication with affected users.", 3))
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
                    },
                    CreateSection("Třídění a vyhledávání", 2, algorithmsQuiz,
                        CreateLesson("Lineární a binární vyhledávání", "# Vyhledávání\n\nLineární vyhledávání má složitost O(n). Binární vyhledávání dosahuje O(log n), ale vyžaduje seřazený vstup.", 1),
                        CreateLesson("Třídicí algoritmy", "# Řazení\n\nMerge sort zaručuje O(n log n) časovou složitost a vyžaduje pomocnou paměť. Výběr algoritmu závisí na velikosti a vlastnostech vstupu.", 2),
                        CreateLesson("Analýza složitosti", "# Big O\n\nAsymptotická složitost popisuje růst nákladů s velikostí vstupu. Rozlišuj časovou a prostorovou složitost.", 3)),
                    CreateSection("Grafy a dynamické programování", 3,
                        CreateLesson("Reprezentace grafů", "# Grafy\n\nSeznam sousedů je úsporný pro řídké grafy; matice sousednosti nabízí rychlé ověření hrany za cenu O(V²) prostoru.", 1),
                        CreateLesson("Prohledávání do šířky a hloubky", "# BFS a DFS\n\nBFS používá frontu a hledá nejkratší cestu v neohodnoceném grafu. DFS prochází jednu větev do hloubky.", 2),
                        CreateLesson("Dynamické programování", "# Dynamické programování\n\nRozlož problém na překrývající se podproblémy a zapamatuj jejich výsledky. Zvol rekurzivní memoizaci nebo iterativní tabulaci.", 3)),
                    CreateSection("Greedy methods and graph algorithms", 4,
                        CreateLesson("Greedy choice and correctness", "# Greedy algorithms\n\nA greedy algorithm commits to a locally attractive choice. Prove that the choice preserves an optimal solution before relying on it.", 1),
                        CreateLesson("Shortest paths and their assumptions", "# Shortest paths\n\nBreadth-first search handles unweighted graphs. Dijkstra's algorithm requires non-negative edge weights; choose an algorithm that matches the graph's assumptions.", 2,
                            attachments: [CreateAttachment("graph-algorithms-reference.pdf", "application/pdf", 128_000)]),
                        CreateLesson("Disjoint sets and spanning trees", "# Disjoint-set union\n\nUnion-find supports efficient connectivity checks and is commonly used by Kruskal's minimum spanning tree algorithm.", 3)),
                    CreateSection("Problem solving lab", 5,
                        CreateLesson("Break a problem into invariants", "# Problem solving\n\nState what must remain true after each operation. Invariants help derive algorithms and expose edge cases before implementation.", 1),
                        CreateLesson("Compare brute force and optimized solutions", "# Algorithm design\n\nStart with a clear correct baseline, estimate its complexity, and optimize the bottleneck while preserving the same observable behavior.", 2),
                        CreateLesson("Benchmarking without misleading results", "# Benchmarking\n\nUse representative inputs, warm up the runtime, repeat measurements, and report both workload and environment.", 3))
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
                    },
                    CreateSection("Pokrytí a kvalita testů", 2, testingQuiz,
                        CreateLesson("Hraniční případy a testovací data", "# Testovací případy\n\nOvěř prázdné hodnoty, mezní hodnoty a neplatné vstupy. Testovací data drž malá, srozumitelná a nezávislá na pořadí.", 1),
                        CreateLesson("Mockování závislostí", "# Izolace jednotek\n\nNahrazuj pouze závislosti, jejichž chování potřebuje test řídit. Nadměrné mockování může test svázat s implementačními detaily.", 2),
                        CreateLesson("Pokrytí kódu a jeho limity", "# Code coverage\n\nPokrytí ukazuje, který kód testy vykonaly; samo o sobě nedokazuje správnost ani kvalitu assertions.", 3)),
                    CreateSection("Integrační testování API", 3,
                        CreateLesson("Testování HTTP kontraktu", "# API kontrakt\n\nOvěř status kód, hlavičky i serializované tělo. Testy mají pokrývat úspěšné i chybové odpovědi.", 1),
                        CreateLesson("Testovací databáze a izolace", "# Databázové testy\n\nKaždý test musí mít předvídatelný stav databáze a nesmí záviset na lokálních datech vývojáře.", 2),
                        CreateLesson("Spolehlivé testy v CI", "# Testy v CI\n\nOdstraň závislost na pořadí a čase, nastav limity pro externí zdroje a při selhání zachovej diagnostické výstupy.", 3)),
                    CreateSection("Contract testing and test doubles", 4,
                        CreateLesson("Consumer-driven contract tests", "# Contract testing\n\nA contract test captures assumptions made by a consumer and verifies that a provider continues to satisfy them.", 1),
                        CreateLesson("Choosing fakes, stubs, and mocks", "# Test doubles\n\nUse a fake for a lightweight working implementation, a stub for controlled responses, and a mock when a specific interaction is part of the behavior.", 2),
                        CreateLesson("Testing retries and timeouts", "# Resilience tests\n\nInject time and controllable dependencies to test retry policies deterministically. Verify both the final result and the number of attempted calls.", 3,
                            attachments: [CreateAttachment("resilience-test-cases.csv", "text/csv", 2_304)])),
                    CreateSection("Performance and resilience testing", 5,
                        CreateLesson("Load and stress test scenarios", "# Performance testing\n\nModel realistic arrival rates and user journeys. Separate steady-state load tests from stress tests intended to discover capacity limits.", 1),
                        CreateLesson("Testing graceful degradation", "# Resilience\n\nSimulate slow or unavailable dependencies and verify that the application fails clearly, bounds resource use, and recovers when the dependency returns.", 2),
                        CreateLesson("Flaky test investigation", "# Stabilizing test suites\n\nClassify flaky failures by shared state, timing, and external dependencies. Fix the source of nondeterminism instead of adding arbitrary sleeps.", 3))
                ]
            };

            var additionalCourses = CreateAdditionalSeedCourses(instructor1, instructor2, instructor3);
            Course[] seedCourses = [
                csharpCourse,
                aspNetCourse,
                sqlCourse,
                reactCourse,
                gitCourse,
                securityCourse,
                algoCourse,
                testingCourse,
                .. additionalCourses
            ];
            var existingCourses = await dbContext.Courses.Include(course => course.Sections).ToListAsync(ct);
            if (existingCourses.Count == 0)
            {
                dbContext.Courses.AddRange(seedCourses);

                await dbContext.SaveChangesAsync(ct);

                await SeedStudentActivityAsync(dbContext, student1, student2, student3,
                    new CourseSeedReferences(csharpCourse, aspNetCourse, sqlCourse, reactCourse, gitCourse, securityCourse, algoCourse, testingCourse),
                    new LessonSeedReferences(lessonCsharp1, lessonCsharp2, lessonCsharp3, lessonAsp1, lessonAsp2, lessonSec1, lessonSql1, lessonSql2, lessonReact1, lessonReact2, lessonGit1, lessonGit2, lessonAlgo1, lessonAlgo2, lessonTesting1, lessonTesting2),
                    new QuizSeedReferences(
                        csharpQuiz, aspQuiz, q1, q2, q3, qAsp1, q1Opt1, q1Opt2, q2Opt1, q2Opt2,
                        q3.AnswerOptions.Single(option => option.IsCorrect),
                        qAsp1.AnswerOptions.Single(option => option.IsCorrect)),
                    ct);
            }
            else
            {
                foreach (var seedCourse in seedCourses)
                {
                    var existingCourse = existingCourses.FirstOrDefault(course => course.Title == seedCourse.Title);
                    if (existingCourse is null)
                    {
                        dbContext.Courses.Add(seedCourse);
                        continue;
                    }

                    var existingSectionTitles = existingCourse.Sections
                        .Select(section => section.Title)
                        .ToHashSet(StringComparer.OrdinalIgnoreCase);
                    int nextSectionOrder = existingCourse.Sections
                                               .Select(section => (int)section.Order)
                                               .DefaultIfEmpty(0)
                                               .Max()
                                           + 1;

                    foreach (var section in seedCourse.Sections)
                    {
                        if (!existingSectionTitles.Add(section.Title))
                            continue;

                        if (nextSectionOrder > ushort.MaxValue)
                            throw new InvalidOperationException($"Course '{existingCourse.Title}' has no available section order for seed data.");

                        section.Course = existingCourse;
                        section.CourseId = existingCourse.Id;
                        section.Order = (ushort)nextSectionOrder++;
                        existingCourse.Sections.Add(section);
                    }
                }

                await dbContext.SaveChangesAsync(ct);
            }

            await SeedSupplementalLearningActivityAsync(
                dbContext,
                student1,
                student2,
                student3,
                [.. seedCourses.Select(course => course.Title)],
                ct);
            await transaction.CommitAsync(ct);
        }, ct);
    }

    private async static Task SeedSupplementalLearningActivityAsync(AppDbContext dbContext, User? student1, User? student2, User? student3, string[] seededCourseTitles, CancellationToken ct)
    {
        User[] students = [.. new[] { student1, student2, student3 }.OfType<User>()];
        if (students.Length == 0)
            return;

        uint[] studentIds = [.. students.Select(student => student.Id)];
        var existingEnrollments = (await dbContext.Enrollments.AsNoTracking()
                .Where(enrollment => studentIds.AsEnumerable().Contains(enrollment.StudentId))
                .Select(enrollment => new { enrollment.StudentId, enrollment.CourseId })
                .ToListAsync(ct))
            .Select(enrollment => (enrollment.StudentId, enrollment.CourseId))
            .ToHashSet();
        var existingProgress = (await dbContext.StudentLessonProgresses.AsNoTracking()
                .Where(progress => studentIds.AsEnumerable().Contains(progress.StudentId))
                .Select(progress => new { progress.StudentId, progress.LessonId })
                .ToListAsync(ct))
            .Select(progress => (progress.StudentId, progress.LessonId))
            .ToHashSet();

        var courses = await dbContext.Courses
            .Include(course => course.Sections)
            .ThenInclude(section => section.Lessons)
            .Where(course => seededCourseTitles.AsEnumerable().Contains(course.Title))
            .OrderBy(course => course.Title)
            .ToListAsync(ct);
        var nowUtc = DateTime.UtcNow;

        for (int studentIndex = 0; studentIndex < students.Length; studentIndex++)
        {
            var student = students[studentIndex];
            for (int courseIndex = 0; courseIndex < courses.Count; courseIndex++)
            {
                var course = courses[courseIndex];
                if (existingEnrollments.Add((student.Id, course.Id)))
                    dbContext.Enrollments.Add(new Enrollment {
                        StudentId = student.Id,
                        CourseId = course.Id,
                        EnrolledAtUtc = nowUtc.AddDays(-1 - (studentIndex * 3 + courseIndex * 2))
                    });

                Lesson[] lessons = [
                    .. course.Sections
                        .OrderBy(section => section.Order)
                        .SelectMany(section => section.Lessons.OrderBy(lesson => lesson.Order))
                ];
                if (lessons.Length == 0)
                    continue;

                int completedLessonCount = Math.Min(lessons.Length, 1 + (studentIndex + courseIndex) % 4);
                for (int lessonIndex = 0; lessonIndex < completedLessonCount; lessonIndex++)
                {
                    var lesson = lessons[lessonIndex];
                    if (existingProgress.Add((student.Id, lesson.Id)))
                        dbContext.StudentLessonProgresses.Add(new StudentLessonProgress {
                            StudentId = student.Id,
                            LessonId = lesson.Id,
                            IsCompleted = true,
                            CompletedAtUtc = nowUtc.AddDays(-1 - (studentIndex + courseIndex + lessonIndex))
                        });
                }

                if (completedLessonCount < lessons.Length)
                {
                    var inProgressLesson = lessons[completedLessonCount];
                    if (existingProgress.Add((student.Id, inProgressLesson.Id)))
                        dbContext.StudentLessonProgresses.Add(new StudentLessonProgress {
                            StudentId = student.Id,
                            LessonId = inProgressLesson.Id,
                            IsCompleted = false,
                            CompletedAtUtc = null
                        });
                }
            }
        }

        await dbContext.SaveChangesAsync(ct);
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
            new Enrollment { StudentId = student1.Id, CourseId = testingCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-2) },
            new Enrollment { StudentId = student1.Id, CourseId = reactCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-8) },
            new Enrollment { StudentId = student1.Id, CourseId = algoCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-6) }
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
            },
            new StudentLessonProgress {
                StudentId = student1.Id,
                LessonId = lessonAsp2.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-1)
            },
            new StudentLessonProgress {
                StudentId = student1.Id,
                LessonId = lessonSec1.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-1)
            },
            new StudentLessonProgress {
                StudentId = student1.Id,
                LessonId = lessonReact1.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-7)
            },
            new StudentLessonProgress {
                StudentId = student1.Id,
                LessonId = lessonReact2.Id,
                IsCompleted = false,
                CompletedAtUtc = null
            },
            new StudentLessonProgress {
                StudentId = student1.Id,
                LessonId = lessonGit2.Id,
                IsCompleted = false,
                CompletedAtUtc = null
            },
            new StudentLessonProgress {
                StudentId = student1.Id,
                LessonId = lessonAlgo1.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-4)
            },
            new StudentLessonProgress {
                StudentId = student1.Id,
                LessonId = lessonAlgo2.Id,
                IsCompleted = false,
                CompletedAtUtc = null
            },
            new StudentLessonProgress {
                StudentId = student1.Id,
                LessonId = lessonTesting2.Id,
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

        var secondCsharpAttempt = new QuizAttempt {
            QuizId = csharpQuiz.Id,
            AttempterId = student1.Id,
            StartedAtUtc = DateTime.UtcNow.AddDays(-4).AddMinutes(-6),
            SubmittedAtUtc = DateTime.UtcNow.AddDays(-4),
            ScorePercent = 66.67m,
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
        var aspAttempt = new QuizAttempt {
            QuizId = aspQuiz.Id,
            AttempterId = student1.Id,
            StartedAtUtc = DateTime.UtcNow.AddDays(-2).AddMinutes(-8),
            SubmittedAtUtc = DateTime.UtcNow.AddDays(-2),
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
        };

        quizAttempts.AddRange(passedAttempt, inProgressAttempt, secondCsharpAttempt, aspAttempt);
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
            new Enrollment { StudentId = student2.Id, CourseId = algoCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-5) },
            new Enrollment { StudentId = student2.Id, CourseId = aspNetCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-4) },
            new Enrollment { StudentId = student2.Id, CourseId = securityCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-3) },
            new Enrollment { StudentId = student2.Id, CourseId = testingCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-2) }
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
            },
            new StudentLessonProgress {
                StudentId = student2.Id,
                LessonId = lessonCsharp2.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-3)
            },
            new StudentLessonProgress {
                StudentId = student2.Id,
                LessonId = lessonCsharp3.Id,
                IsCompleted = false,
                CompletedAtUtc = null
            },
            new StudentLessonProgress {
                StudentId = student2.Id,
                LessonId = lessonAsp1.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-2)
            },
            new StudentLessonProgress {
                StudentId = student2.Id,
                LessonId = lessonAsp2.Id,
                IsCompleted = false,
                CompletedAtUtc = null
            },
            new StudentLessonProgress {
                StudentId = student2.Id,
                LessonId = lessonSec1.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-2)
            },
            new StudentLessonProgress {
                StudentId = student2.Id,
                LessonId = lessonSql1.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-1)
            },
            new StudentLessonProgress {
                StudentId = student2.Id,
                LessonId = lessonSql2.Id,
                IsCompleted = false,
                CompletedAtUtc = null
            },
            new StudentLessonProgress {
                StudentId = student2.Id,
                LessonId = lessonGit2.Id,
                IsCompleted = false,
                CompletedAtUtc = null
            },
            new StudentLessonProgress {
                StudentId = student2.Id,
                LessonId = lessonAlgo2.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-1)
            },
            new StudentLessonProgress {
                StudentId = student2.Id,
                LessonId = lessonTesting1.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-1)
            },
            new StudentLessonProgress {
                StudentId = student2.Id,
                LessonId = lessonTesting2.Id,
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

        var passedCsharpAttempt = new QuizAttempt {
            QuizId = csharpQuiz.Id,
            AttempterId = student2.Id,
            StartedAtUtc = DateTime.UtcNow.AddDays(-2).AddMinutes(-7),
            SubmittedAtUtc = DateTime.UtcNow.AddDays(-2),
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
        var aspAttempt = new QuizAttempt {
            QuizId = aspQuiz.Id,
            AttempterId = student2.Id,
            StartedAtUtc = DateTime.UtcNow.AddDays(-1).AddMinutes(-8),
            SubmittedAtUtc = DateTime.UtcNow.AddDays(-1),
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
        };

        quizAttempts.AddRange(failedAttempt, passedCsharpAttempt, aspAttempt);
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
            new Enrollment { StudentId = student3.Id, CourseId = reactCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-3) },
            new Enrollment { StudentId = student3.Id, CourseId = csharpCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-8) },
            new Enrollment { StudentId = student3.Id, CourseId = sqlCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-6) },
            new Enrollment { StudentId = student3.Id, CourseId = gitCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-4) },
            new Enrollment { StudentId = student3.Id, CourseId = algoCourse.Id, EnrolledAtUtc = DateTime.UtcNow.AddDays(-2) }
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
            },
            new StudentLessonProgress {
                StudentId = student3.Id,
                LessonId = lessonCsharp1.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-7)
            },
            new StudentLessonProgress {
                StudentId = student3.Id,
                LessonId = lessonCsharp2.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-6)
            },
            new StudentLessonProgress {
                StudentId = student3.Id,
                LessonId = lessonCsharp3.Id,
                IsCompleted = false,
                CompletedAtUtc = null
            },
            new StudentLessonProgress {
                StudentId = student3.Id,
                LessonId = lessonSql1.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-5)
            },
            new StudentLessonProgress {
                StudentId = student3.Id,
                LessonId = lessonSql2.Id,
                IsCompleted = false,
                CompletedAtUtc = null
            },
            new StudentLessonProgress {
                StudentId = student3.Id,
                LessonId = lessonReact2.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-2)
            },
            new StudentLessonProgress {
                StudentId = student3.Id,
                LessonId = lessonGit1.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-3)
            },
            new StudentLessonProgress {
                StudentId = student3.Id,
                LessonId = lessonGit2.Id,
                IsCompleted = false,
                CompletedAtUtc = null
            },
            new StudentLessonProgress {
                StudentId = student3.Id,
                LessonId = lessonAlgo1.Id,
                IsCompleted = true,
                CompletedAtUtc = DateTime.UtcNow.AddDays(-1)
            },
            new StudentLessonProgress {
                StudentId = student3.Id,
                LessonId = lessonAlgo2.Id,
                IsCompleted = false,
                CompletedAtUtc = null
            }
        );

        quizAttempts.AddRange(
            new QuizAttempt {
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
            },
            new QuizAttempt {
                QuizId = csharpQuiz.Id,
                AttempterId = student3.Id,
                StartedAtUtc = DateTime.UtcNow.AddDays(-4).AddMinutes(-8),
                SubmittedAtUtc = DateTime.UtcNow.AddDays(-4),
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
            },
            new QuizAttempt {
                QuizId = csharpQuiz.Id,
                AttempterId = student3.Id,
                StartedAtUtc = DateTime.UtcNow.AddDays(-3).AddMinutes(-6),
                SubmittedAtUtc = DateTime.UtcNow.AddDays(-3),
                ScorePercent = 66.67m,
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
            });
    }

    private static Section CreateSection(string title, ushort order, params Lesson[] lessons) => new() {
        Title = title,
        Order = order,
        Lessons = lessons
    };

    private static Course[] CreateAdditionalSeedCourses(User? instructor1, User? instructor2, User? instructor3)
    {
        string[] fieldGuideTopics = [
            "Requirements and problem framing",
            "Domain modeling",
            "Data structures",
            "Algorithms and complexity",
            "Clean code",
            "Object-oriented design",
            "Functional programming",
            "Relational data modeling",
            "SQL query design",
            "API contracts",
            "Authentication",
            "Authorization",
            "Input validation",
            "Error handling",
            "Concurrency",
            "Caching",
            "Background processing",
            "Testing strategy",
            "Integration testing",
            "Performance profiling",
            "Accessibility",
            "Internationalization",
            "Observability",
            "Logging and privacy",
            "Application security",
            "Deployment automation",
            "Containers",
            "Database migrations",
            "Incident response",
            "Technical documentation"
        ];

        CourseSeedDefinition[] definitions = [
            new("Karel Šimerda's Software Engineering Field Guide: Aviation Trivia, UPCE Lore & Useless Knowledge from an Almost-Retired Prof", "A broad, hands-on tour through the practices used to design, build, test, secure, and operate maintainable software, generously padded with completely useless knowledge from Karel Šimerda. Having taught at UPCE since roughly the invention of the transistor, Karel is old enough to compare legacy spaghetti code to Soviet turboprop engines and insists every architecture review follow a strict pre-flight checklist. Although he has solemnly promised for five straight years that this semester is definitely his last before retirement, he refuses to actually leave, mostly because nobody else knows where the ancient lab cables are buried. Expect unsolicited deep dives into Czechoslovak aviation history, stories about debugging punch cards in the 1970s, why a Cessna 172 has cleaner state management than modern JavaScript frameworks, and sudden lecture pauses whenever an airplane flies over Pardubice.", 2, fieldGuideTopics),
            new("TypeScript: Types for JavaScript Applications", "Build confidence with TypeScript's type system, module boundaries, asynchronous code, and safe handling of external data.", 1, "Type system foundations|Functions and generics|Narrowing and control flow|Modules and project structure|Runtime validation and testing"),
            new("Vue 3 and the Composition API", "Create maintainable Vue interfaces with components, composables, reactivity, routing, and accessible forms.", 1, "Reactive state fundamentals|Components and composables|Routing and application structure|Forms and validation|Testing and performance"),
            new("HTML, CSS, and Responsive Design", "Learn semantic HTML, modern CSS layout, responsive techniques, and accessible interface patterns.", 1, "Semantic document structure|CSS selectors and cascade|Flexbox and Grid layouts|Responsive design systems|Accessibility and browser testing"),
            new("Node.js Service Development", "Design reliable Node.js services with asynchronous I/O, API boundaries, persistence, observability, and automated tests.", 1, "Node.js runtime and modules|HTTP APIs and middleware|Asynchronous workflows|Persistence and transactions|Security and deployment"),
            new("Python Programming and Automation", "Use Python for readable programs, automation, data processing, testing, and maintainable command-line tools.", 2, "Python language essentials|Collections and data modeling|Files and automation|Packages and testing|Reliable command-line tools"),
            new("Go Services and Concurrency", "Build small, reliable Go services using explicit error handling, interfaces, concurrency primitives, and standard tooling.", 2, "Go syntax and tooling|Structs and interfaces|Errors and package design|Goroutines and channels|HTTP services and testing"),
            new("Java and Spring Boot Foundations", "Develop Java applications with object-oriented design, Spring dependency injection, persistence, and integration testing.", 0, "Modern Java language basics|Objects and interfaces|Spring dependency injection|Persistence and transactions|Testing and packaging"),
            new("Cloud Architecture Fundamentals", "Understand cloud deployment building blocks, identity, networking, data services, resilience, and cost-aware operations.", 2, "Cloud service models|Identity and access management|Networking and edge services|Resilient application design|Cost and operational readiness"),
            new("Docker and Container Workflows", "Package and run applications in containers with reproducible builds, least privilege, persistent data, and practical diagnostics.", 0, "Images and container fundamentals|Efficient Dockerfiles|Networks and persistent storage|Compose development workflows|Security and troubleshooting"),
            new("Kubernetes Application Operations", "Learn how Kubernetes workloads, services, configuration, probes, and resource policies support containerized applications.", 0, "Pods and workload controllers|Services and traffic routing|Configuration and secrets|Health probes and scaling|Rollouts and troubleshooting"),
            new("CI/CD and Release Engineering", "Design delivery pipelines that validate changes, produce traceable artifacts, and deploy safely with rollback strategies.", 2, "Pipeline fundamentals|Builds and automated checks|Artifact provenance|Deployment strategies|Rollback and release communication"),
            new("GitHub Actions for Project Automation", "Automate repository checks and release workflows with clear permissions, reusable jobs, secrets, and dependable artifacts.", 1, "Workflow syntax and triggers|Jobs, steps, and dependencies|Permissions and secret handling|Reusable workflows and matrices|Release artifacts and debugging"),
            new("Distributed Systems Concepts", "Explore the tradeoffs of distributed communication, consistency, retries, idempotency, and graceful failure.", 2, "Communication and partial failure|Consistency and ordering|Retries and idempotency|Queues and event processing|Resilience and observability"),
            new("Redis and Application Caching", "Use Redis for caching and coordination while reasoning about expiration, invalidation, serialization, and failure modes.", 0, "Keys, values, and data structures|Cache-aside patterns|Expiration and invalidation|Concurrency and coordination|Monitoring and operational safety"),
            new("MariaDB Data Modeling and Operations", "Design relational schemas and operate MariaDB with transactions, indexes, backups, and measured query optimization.", 0, "Relational schema design|Constraints and transactions|Indexes and query plans|Backups and recovery|Safe production changes"),
            new("Observability with Metrics, Logs, and Traces", "Make services diagnosable through useful metrics, structured logs, distributed traces, and actionable alert design.", 2, "Signals and service health|Structured logging|Metrics and service objectives|Distributed tracing|Alerting and incident workflows"),
            new("UX, UI, and Digital Accessibility", "Design inclusive interfaces through user-centered workflows, semantic controls, keyboard support, and usability evaluation.", 1, "User goals and task flows|Information architecture|Visual hierarchy and interaction|Keyboard and screen reader access|Usability testing and iteration"),
            new("Data Engineering Foundations", "Build dependable data pipelines with validation, incremental processing, lineage, quality checks, and recovery plans.", 2, "Data formats and schemas|Batch ingestion workflows|Transformations and quality|Incremental processing and lineage|Pipeline monitoring and recovery"),
            new("Machine Learning Fundamentals", "Understand machine-learning workflows from problem framing and data preparation through evaluation and responsible deployment.", 2, "Problem framing and datasets|Feature preparation|Training and validation|Evaluation and error analysis|Deployment and model monitoring"),
            new("Computer Networking for Developers", "Learn practical networking concepts behind web applications, DNS, HTTP, TLS, proxies, and connection troubleshooting.", 0, "IP addresses and routing|DNS and service discovery|HTTP and TLS|Proxies and load balancing|Network troubleshooting"),
            new("Operating Systems and Runtime Basics", "Explore processes, memory, filesystems, scheduling, and runtime behavior that affect application reliability.", 0, "Processes and threads|Virtual memory and allocation|Filesystems and permissions|Scheduling and synchronization|Runtime diagnostics")
        ];

        User[][] instructorGroups = [
            [.. new[] { instructor1, instructor2, instructor3 }.OfType<User>()],
            [.. new[] { instructor1, instructor2 }.OfType<User>()],
            [.. new[] { instructor2, instructor3 }.OfType<User>()]
        ];

        return [
            .. definitions.Select((definition, index) => {
                string[] sectionTopics = definition.SectionTopics;
                List<Section> sections = [];
                if (index == 0)
                {
                    Lesson CreateFieldGuideLesson(int topicIndex, ushort order)
                    {
                        string topic = sectionTopics[topicIndex];
                        LessonAttachment[] attachments = topicIndex % 6 == 0
                            ? [CreateAttachment($"field-guide-{topicIndex + 1:D2}-workshop.md", "text/markdown", 3_072 + topicIndex * 64)]
                            : [];

                        return CreateLesson(
                            topic,
                            $"# {topic}\n\nThis lesson explores **{topic}** as part of *{definition.Title}*.\n\n## Learning goals\n- Explain the core ideas and vocabulary.\n- Apply the topic to a practical software engineering scenario.\n- Identify important tradeoffs and failure cases.\n- Describe how to verify the result and communicate remaining risks.\n\n## Workshop\nChoose a small example related to {topic.ToLowerInvariant()}. Sketch an approach, compare it with one alternative, and write down a test or observation that would demonstrate the expected behavior.",
                            order,
                            topicIndex % 5 == 0 ? $"https://example.com/videos/field-guide-{topicIndex + 1:D2}" : null,
                            attachments);
                    }

                    //GENERATOR
                    for (ushort sectionOrder = 1; sectionOrder < 50; sectionOrder++)
                    {
                        List<Lesson> randomLessons = [];
                        for (ushort lessonOrder = 1; lessonOrder < 50; lessonOrder++)
                        {
                            int randomTopicIndex = Random.Shared.Next(0, sectionTopics.Length);
                            randomLessons.Add(CreateFieldGuideLesson(randomTopicIndex, lessonOrder));
                        }

                        sections.Add(CreateSection("Complete software engineering curriculum #" + sectionOrder, sectionOrder, [.. randomLessons]));
                    }
                }
                else
                {
                    for (int sectionIndex = 0; sectionIndex < sectionTopics.Length; sectionIndex++)
                    {
                        string sectionTopic = sectionTopics[sectionIndex];
                        ushort sectionOrder = checked((ushort)(sectionIndex + 1));
                        sections.Add(CreateSection(
                            sectionTopic,
                            sectionOrder,
                            CreateGeneratedLessons(definition.Title, sectionTopic, index + 1, sectionIndex + 1)));
                    }
                }

                return new Course {
                    Title = definition.Title,
                    Description = definition.Description,
                    Instructors = instructorGroups[definition.InstructorGroup],
                    Sections = sections
                };
            })
        ];
    }

    private static Lesson[] CreateGeneratedLessons(string courseTitle, string sectionTopic, int courseIndex, int sectionIndex)
    {
        string prefix = $"seed-course-{courseIndex:D2}-section-{sectionIndex:D2}";
        string videoUrl = $"https://example.com/videos/{prefix}";

        return [
            CreateLesson(
                $"{sectionTopic}: Core concepts",
                $"# {sectionTopic}\n\nThis lesson introduces **{sectionTopic}** in the context of *{courseTitle}*.\n\n## Learning goals\n- Explain the main concepts and vocabulary.\n- Identify the constraints and tradeoffs that shape a solution.\n- Connect the topic to adjacent parts of a production system.\n\n## Study prompt\nWrite down one assumption that should be verified before applying this technique in a real project.",
                1,
                videoUrl),
            CreateLesson(
                $"{sectionTopic}: Guided workshop",
                $"# Practical workshop: {sectionTopic}\n\nApply the ideas from this section to a small scenario related to **{courseTitle}**.\n\n1. Describe the starting conditions and desired outcome.\n2. Sketch a solution and list the alternatives you considered.\n3. Walk through a normal case, an edge case, and a failure case.\n4. Review the result for correctness, maintainability, and accessibility where applicable.\n\n## Deliverable\nSave a short explanation of your approach, its limitations, and how you would verify it.",
                2,
                attachments: [CreateAttachment($"{prefix}-workshop.md", "text/markdown", 4_096 + sectionIndex * 128)]),
            CreateLesson(
                $"{sectionTopic}: Review and knowledge check",
                $"# Review: {sectionTopic}\n\nUse these questions to check your understanding of **{sectionTopic}**:\n\n- What problem does this technique solve, and when is it unnecessary?\n- Which inputs, dependencies, or operational assumptions can cause it to fail?\n- What evidence would demonstrate that the solution works as intended?\n\n## Checklist\n- State the expected behavior before implementation.\n- Include at least one boundary or failure scenario.\n- Prefer observable evidence over assumptions.\n- Record any remaining risks and follow-up work.",
                3)
        ];
    }

    private static Section CreateSection(string title, ushort order, Quiz quiz, params Lesson[] lessons) => new() {
        Title = title,
        Order = order,
        Lessons = lessons,
        Quizzes = [quiz]
    };

    private static Lesson CreateLesson(string title, string content, ushort order, string? videoUrl = null, params LessonAttachment[] attachments) => new() {
        Title = title,
        Content = content,
        Order = order,
        VideoUrl = videoUrl,
        Attachments = attachments
    };

    private static LessonAttachment CreateAttachment(string fileName, string contentType, long sizeBytes) => new() {
        FileName = fileName,
        Url = $"https://example.com/files/{fileName}",
        ContentType = contentType,
        SizeBytes = sizeBytes
    };

    private static Question CreateQuestion(string text, QuestionType type, ushort points, params (string Text, bool IsCorrect)[] options) => new() {
        Text = text,
        Type = type,
        Points = points,
        AnswerOptions = [.. options.Select(option => new AnswerOption { Text = option.Text, IsCorrect = option.IsCorrect })]
    };

    private static Question CreateTrueFalseQuestion(string text, bool isTrue, ushort points = 1) => CreateQuestion(
        text,
        QuestionType.TrueFalse,
        points,
        ("TRUE", isTrue),
        ("FALSE", !isTrue));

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

    private sealed record CourseSeedDefinition(string Title, string Description, int InstructorGroup, string[] SectionTopics) {
        public CourseSeedDefinition(string title, string description, int instructorGroup, string sectionTopics)
            : this(title, description, instructorGroup, sectionTopics.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) {}
    }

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