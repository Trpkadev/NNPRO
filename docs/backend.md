# Technická dokumentace backendu (NNPRO E-Learning System)

Serverová část e-learningové platformy je implementována jako bezstavové REST API v jazyce **C#** na platformě **.NET
10**. Slouží jako centrální aplikační a datová vrstva pro webového klienta (Vue.js SPA) a zajišťuje správu uživatelů,
kurzů, studijních materiálů, souborového úložiště, kvízového enginu a sledování studijního pokroku.

---

## 1. Technologický stack a závislosti

Backend je navržen pro běh v Linuxových kontejnerech (Alpine) za reverzní proxy **Caddy** a využívá následující
technologie a knihovny:

* **Runtime a webový framework:** .NET 10 (`net10.0`), ASP.NET Core Web API s kontrolery a podporou OpenAPI + Scalar UI
  (ve vývojovém režimu).


* **Relační databáze a ORM:** MariaDB 12.3 (`mariadb:12.3`), Entity Framework Core `10.0.16` a MySQL/MariaDB provider
  `Microting.EntityFrameworkCore.MySql` `10.0.14`.


* **Distribuovaná cache a synchronizace:** Redis 7 (`redis:7-alpine`), `StackExchange.Redis` a
  `Microsoft.Extensions.Caching.StackExchangeRedis` `10.0.16` (ukládání blacklistu JWT tokenů, distribuovaný rate
  limiting a ochrana proti hrubé síle při přihlášení).


* **Kryptografie a autentizace:** `Microsoft.AspNetCore.Authentication.JwtBearer` `10.0.16` (HMAC-SHA256 access tokeny),
  `Konscious.Security.Cryptography.Argon2` `1.3.1` (hashování hesel a přístupových klíčů kurzů pomocí Argon2id), ASP.NET
  Core Data Protection s X.509 PFX certifikátem a HKDF/HMAC-SHA256 pro deterministické míchání kvízů.


* **Konfigurace a lokalizace:** `DotNetEnv` `3.2.0` pro načítání `.env` ve vývoji a
  `Microsoft.CodeAnalysis.ResxSourceGenerator` pro silně typovanou lokalizaci chybových a validačních zpráv (`en`,`cs`).

---

## 2. Architektura aplikace a struktura řešení

Řešení je rozděleno do tří projektů oddělujících produkční kód, jednotkové testy a integrační testy:

```text
├── Backend/                        # Hlavní ASP.NET Core Web API aplikace
│   ├── Configuration/              # Silně typované konfigurační třídy (Options pattern)
│   ├── Controllers/                # Tenká HTTP vrstva (routování, autorizace, HTTP kódy)
│   ├── Data/                       # AppDbContext (EF Core) a DbInitializer (seeding)
│   ├── Exceptions/                 # Doménové výjimky a IExceptionHandler implementace
│   ├── Extensions/                 # Rozšiřující metody (LINQ dotazy, logování, bezpečnostní hlavičky)
│   ├── Logging/                    # Source-generated strukturované logy ([LoggerMessage])
│   ├── Middleware/                 # Registrace DI služeb, Redis rate limiter, obálka odpovědí
│   ├── Migrations/                 # EF Core databázové migrace a skript migrations.sql
│   ├── Models/
│   │   ├── DTOs/                   # Request a Response datové kontrakty včetně Wrapper<T>
│   │   └── Entities/               # Databázové entity a výčtové typy (UserRole, QuestionType)
│   ├── Services/
│   │   ├── Collaborators/          # Doménové a infrastrukturní služby, zámky, BackgroundService
│   │   └── UseCases/               # Aplikační služby (Use Cases) pro jednotlivé domény
│   ├── Program.cs                  # Konfigurace DI kontejneru a HTTP middleware pipeline
│   ├── Dockerfile                  # Multi-stage Alpine build (development / production)
│   └── docker-entrypoint.sh        # Inicializace Data Protection secrets a snížení oprávnění (su-exec)
├── Backend.Tests/                  # Jednotkové testy (xUnit) – kryptografie, kvízy, LINQ, middleware
└── Backend.IntegrationTests/       # Integrační testy proti reálné MariaDB a Redis (Testcontainers)
```

### Vrstvená architektura

Aplikace dodržuje jednosměrný tok závislostí od prezentační vrstvy směrem k datové a infrastrukturní vrstvě:

```mermaid
flowchart TD
    Client["Klient / Caddy Reverse Proxy"] --> Pipeline["Middleware Pipeline<br/>(ForwardedHeaders, SecurityHeaders, CORS, Auth, RateLimiter, ExceptionHandlers)"]
    Pipeline --> Controllers["Controllers (REST API)<br/>Admin, Auth, Course, Enrollment, File, Lesson, Question, Quiz, Section, User"]
    Controllers --> UseCases["Services / UseCases<br/>Aplikační logika a transakce"]
    UseCases --> Collaborators["Services / Collaborators<br/>QuizShuffler, QuizSubmissionEvaluator, AttemptConcurrencyGate,<br/>TokenBlacklistService, LoginThrottleService, CourseAuthorization"]
    UseCases --> DbContext["Data / AppDbContext<br/>EF Core + DataAnnotations validace"]
    Collaborators --> Redis[("Redis 7<br/>Blacklist, Rate Limit, Throttle")]
    DbContext --> MariaDB[("MariaDB 12.3<br/>Relační data + GET_LOCK")]
    UseCases --> FileSystem[("Sdílený svazek /app/uploads<br/>Binární soubory")]
    BgWorkers["BackgroundService (IHostedService)<br/>Úklid pokusů, tokenů a smazaných souborů"] --> DbContext
```

### Pořadí zpracování HTTP požadavku (`Program.cs`)

Pořadí registrace middleware v `Program.cs` je navrženo s ohledem na bezpečnost a správnou detekci klientských IP adres:

1. **`UseForwardedHeaders()`** – vyhodnotí `X-Forwarded-For` a `X-Forwarded-Proto` od důvěryhodné reverzní proxy
   (`ForwardLimit = 1`), aby další vrstvy pracovaly se skutečnou IP adresou klienta.
2. **`UseHsts()`** – aktivuje hlavičku `Strict-Transport-Security` v ne-vývojovém prostředí.
3. **Bezpečnostní hlavičky (`SecurityHeaders.Apply`)** – na každou odpověď (mimo `/scalar` a `/openapi` ve vývoji)doplní
   `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer` a přísnou
   `Content-Security-Policy` (`default-src 'none'; sandbox` pro `/api/files`, jinak
   `default-src 'none'; frame-ancestors 'none'`). Pro citlivé cesty (`/api/auth`, `/api/users`, `/api/admin`,
   `/api/quizzes`) nastavuje také `Cache-Control: no-store, no-cache`.
4. **`UseRequestLocalization()`** – určí jazyk odpovědi podle hlavičky `Accept-Language` (`en` jako výchozí, `cs` jako
   podporovaný).
5. **`UseExceptionHandler()`** – zachytává neošetřené i doménové výjimky a převádí je na standardizovaný formát **RFC
   7807 `ProblemDetails**`.
6. **`UseCors("Frontend")`** – aplikuje se ještě před rate limiterem a autentizací, aby i zamítnuté požadavky (`401`,
   `429`) nesly hlavičky CORS a prohlížeč je nezablokoval jako síťovou chybu.
7. **Podmíněná komprese odpovědí (`UseResponseCompression`)** – zapíná Brotli a Gzip (`CompressionLevel.Fastest`) pro
   HTTPS odpovědi **s výjimkou cesty `/api/auth**`, čímž eliminuje riziko útoků typu BREACH na odpovědi obsahující JWT
   tokeny.
8. **`UseAuthentication()`** – ověří JWT Bearer token a prostřednictvím události `OnTokenValidated` zkontroluje, zda
   `jti` tokenu není na blacklistu v Redisu.
9. **`UseRateLimiter()`** – vynutí limity požadavků v Redisu (po autentizaci, aby šlo klíčovat podle `sub` přihlášeného
   uživatele).
10. **`UseAuthorization()`** – vyhodnotí atributy `[Authorize]` a role (`Admin`, `Instructor`, `Student`).
11. **Vývojové nástroje (pouze `Development`)** – spustí EF Core migrace (`MigrateAsync`), naplní testovací data
    (`DbInitializer`) a zpřístupní `/openapi/v1.json` a `/scalar`.
12. **Koncové body (`MapControllers`, `MapHealthChecks`)** – namapuje REST kontrolery a zdravotní sondu `/health` (bez
    rate limitingu).

---

## 3. Datový model a databázová vrstva

Databázovou vrstvu zapouzdřuje `AppDbContext`, který spravuje 13 entit, jejich vazby, indexy, kaskádové mazání a
automatickou validaci před uložením.

```mermaid
erDiagram
    User ||--o{ RefreshToken: "má relace"
    User ||--o{ Enrollment: "je zapsán"
    User ||--o{ StudentLessonProgress: "sleduje pokrok"
    User ||--o{ QuizAttempt: "absolvuje pokusy"
    User }o--o{ Course: "vyučuje (CourseInstructors)"
    User |o--o{ StoredFile: "vlastní (SetNull)"
    Course ||--o{ Enrollment: "obsahuje zápisy"
    Course ||--o{ Section: "člení se na"
    Section ||--o{ Lesson: "obsahuje lekce"
    Section ||--o{ Quiz: "obsahuje kvízy"
    Lesson ||--o{ StudentLessonProgress: "má záznamy pokroku"
    Lesson }o--o| StoredFile: "video (VideoId)"
    Lesson }o--o{ StoredFile: "přílohy (LessonAttachments)"
    Quiz ||--o{ Question: "obsahuje otázky"
    Quiz ||--o{ QuizAttempt: "má pokusy"
    Question ||--o{ AnswerOption: "má možnosti"
    Question }o--o| StoredFile: "obrázek (ImageId)"
    Question ||--o{ AttempterAnswer: "odpovězeno (Restrict)"
    AnswerOption }o--o| StoredFile: "obrázek (ImageId)"
    QuizAttempt ||--o{ AttempterAnswer: "obsahuje odpovědi"
```

### Přehled databázových entit a omezení

| Entita                      | Účel                                                           | Klíčové indexy, vazby a pravidla integrity                                                                                                                                                       |
|-----------------------------|----------------------------------------------------------------|--------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| **`User`**                  | Uživatelský účet (`Student`, `Instructor`, `Admin`)            | Unikátní index na `Username` a `Email`.                                                                                                                                                          |
| **`RefreshToken`**          | Aktivní i zrotované obnovovací tokeny                          | Unikátní index na `TokenHash`, indexy na `JwtId`, `TokenFamilyId` a `UserId`. Kaskádové mazání při smazání uživatele.                                                                            |
| **`StoredFile`**            | Metadata nahraných souborů                                     | Unikátní index na `StoragePath`, indexy na `OwnerId` a `DeletedAtUtc`. Globální query filtr `DeletedAtUtc == null` skrývá smazané soubory; při smazání vlastníka se `OwnerId` nastaví na `NULL`. |
| **`Course`**                | Kurz                                                           | Vazba M:N na lektory přes spojovací tabulku `CourseInstructors`.                                                                                                                                 |
| **`Enrollment`**            | Zápis studenta do kurzu                                        | Unikátní kompozitní index `(StudentId, CourseId)`. Kaskádové mazání při smazání studenta nebo kurzu.                                                                                             |
| **`Section`**               | Tematická sekce kurzu                                          | Kompozitní index `(CourseId, Order)`. Kaskádové mazání s kurzem.                                                                                                                                 |
| **`Lesson`**                | Výuková lekce                                                  | Kompozitní index `(SectionId, Order)`. Volitelné video (`VideoId`, `SetNull`) a přílohy M:N (`LessonAttachments`).                                                                               |
| **`StudentLessonProgress`** | Stav dokončení lekce studentem                                 | Unikátní kompozitní index `(StudentId, LessonId)`. Kaskádové mazání se studentem i lekcí.                                                                                                        |
| **`Quiz`**                  | Test v rámci sekce                                             | Sloupec `PassingThresholdPercent` má přesnost `DECIMAL(5, 2)`. Kaskádové mazání se sekcí.                                                                                                        |
| **`Question`**              | Otázka v kvízu (`SingleChoice`, `MultipleChoice`, `TrueFalse`) | Volitelný obrázek (`ImageId`, `SetNull`). Kaskádové mazání s kvízem.                                                                                                                             |
| **`AnswerOption`**          | Varianta odpovědi k otázce                                     | Volitelný obrázek (`ImageId`, `SetNull`). Kaskádové mazání s otázkou.                                                                                                                            |
| **`QuizAttempt`**           | Pokus uživatele o splnění kvízu                                | `ScorePercent` jako `DECIMAL(5, 2)`, kompozitní indexy `(SubmittedAtUtc, QuizId)` a `(AttempterId, QuizId)`.                                                                                     |
| **`AttempterAnswer`**       | Zaznamenaná odpověď na otázku v rámci pokusu                   | Unikátní kompozitní index `(QuizAttemptId, QuestionId)`. Vazba na `Question` má `DeleteBehavior.Restrict` (zabraňuje vícenásobným kaskádovým cestám v MariaDB).                                  |

### Chování `AppDbContext` při ukládání změn

Metody `SaveChanges` a `SaveChangesAsync` v `AppDbContext` automaticky vykonávají dva kroky před odesláním dotazů do
databáze:

1. **Auditní časová razítka (`ApplyAuditTimestamps`):** Nově přidaným entitám `StoredFile`, které nemají nastavené
   `CreatedAtUtc`, doplní aktuální UTC čas z injektovaného `TimeProvider`.
2. **Validace entit (`ValidateEntities`):** Nad všemi entitami ve stavu `Added` nebo `Modified` spustí
   `Validator.TryValidateObject` (vyhodnocení DataAnnotations atributů), přičemž inteligentně ignoruje dočasně
   nevyplněné cizí klíče směřující na hlavní entity přidávané ve stejné transakci. Při porušení pravidel vyhodí
   `ServiceException.BadRequest` (`400 Bad Request`).

---

## 4. Autentizace, autorizace a bezpečnost

### Životní cyklus tokenů a rotace relací

* **Access token (JWT):** Podepsaný algoritmem HMAC-SHA256 (`JwtOptions:SecretKey`, minimální délka 32 bajtů) s výchozí
  platností **10 minut** a nulovou tolerancí časového posunu (`ClockSkew = TimeSpan.Zero`). Obsahuje mimo jiné claimy
  `sub` (ID uživatele), `name`, `role` a unikátní identifikátor `jti`. Klient jej drží pouze v paměti a posílá v
  hlavičce `Authorization: Bearer <token>`.
* **Refresh token (Cookie):** Dlouhodobý náhodný token s výchozí platností **1 den**. V databázi je uložen pouze jeho
  kryptografický hash (`IRefreshTokenHasher`) spolu s identifikátorem tokenové rodiny (`TokenFamilyId`). Klientovi je
  předáván výhradně jako `HttpOnly; Secure` cookie s cestou `/api/auth`.
* Atribut `SameSite` se volí dynamicky: `Strict`, pokud je pole `CorsSettings:AllowedOrigins` prázdné (produkční
  nasazení za Caddy na stejné doméně), nebo `None`, pokud jsou povoleny cross-origin domény (lokální vývoj s Vite).
* Endpointy `/api/auth/login`, `/api/auth/register`, `/api/auth/refresh` a `/api/auth/logout` ověřují hlavičku `Origin`
  (`ValidateBrowserOrigin`) jako ochranu proti CSRF.


* **Rotace a ochrana proti souběhu:** Při každém volání `POST /api/auth/refresh` se vydá nový refresh token a původní se
  označí jako použitý. Pokud dorazí souběžný požadavek se starým tokenem v ochranné lhůtě **5 sekund**
  (`RefreshTokenStatus.ConcurrentRotation`), backend vrátí `401 Unauthorized` bez smazání cookie a bez zrušení relace.
  Pokus o znovupoužití tokenu po uplynutí 5 sekund je vyhodnocen jako kompromitace a okamžitě zneplatní celou tokenovou
  rodinu.
* **Okamžitá revokace JWT (`TokenBlacklistService`):** Při odhlášení, změně uživatelského profilu, změně role nebo
  administrátorském ukončení relace se `jti` platného access tokenu uloží do Redisu pod klíč
  `Elearning_jwt:blacklist:{jti}` s TTL rovným zbývající platnosti tokenu.

### Ochrana proti hrubé síle a Rate Limiting

* **Atomický throttling přihlášení (`LoginThrottleService`):** Neúspěšné pokusy o přihlášení se zaznamenávají v Redisu
  pomocí atomického Lua skriptu (`INCR` + `PEXPIRE` pod prefixem `Elearning_auth:fail:`) současně pro uživatelské jméno,
  e-mail, ID uživatele i IP adresu. Úspěšné přihlášení čítače účtu vynuluje.
* **Distribuovaný Rate Limiting (`RedisFixedWindowRateLimiter`):** Vlastní implementace `RateLimiter` využívající
  atomický Lua skript (`INCRBY` + `PTTL` + `PEXPIRE`) nad klíči `Elearning_rl:{partitionKey}` s automatickým nouzovým
  přepnutím (fallback) na lokální `FixedWindowRateLimiter` při výpadku Redisu. IPv6 adresy klientů se normalizují na
  podsíť `/64`, aby útočník nemohl limit obcházet rotací adres v rámci jednoho přiděleného bloku:
* `AuthPolicy` (`/api/auth/*`): **10 požadavků / minutu** na endpoint a IP adresu.
* `EnrollmentKeyPolicy` (`POST /api/enrollments`): **5 požadavků / minutu** na uživatele/IP (ochrana proti hádání
  přístupových klíčů soukromých kurzů).
* `PublicGetPolicy` (výchozí politika na `ApiControllerBase`): **100 požadavků / minutu** pro čtení (`GET`, `HEAD`) a
  **30 požadavků / minutu** pro zápis na uživatele (`sub`) nebo IP adresu (pro neidentifikované požadavky 20 čtení / 5
  zápisů).

### Šifrování Data Protection klíčů a spuštění kontejneru

* Backend šifruje své ASP.NET Core Data Protection klíče pomocí X.509 certifikátu ve formátu PKCS#12 (`.pfx`) a ukládá
  je na sdílený svazek `/home/app/dp_keys`. Při startu aplikace (`InitializeDataProtectionKeyRing`) synchronizuje
  přístup k adresáři klíčů exkluzivním souborovým zámkem `.keyring-init.lock`, aby dvě současně startující repliky
  nevytvořily duplicitní klíče.
* Startovací skript kontejneru (`docker-entrypoint.sh`) běží nejprve jako `root`, v režimu `Development` případně
  vygeneruje chybějící PFX certifikát a heslo, zkopíruje je do `/home/app/dppfx` s právy `400` pro uživatele `app`
  (`UID 1654`) a poté předá řízení aplikaci prostřednictvím `su-exec 1654:1654` (proces ASP.NET Core tak nikdy neběží
  pod uživatelem `root`).

---

## 5. Klíčové aplikační moduly

### 5.1 Kvízový engine

Zpracování kvízů zajišťuje čtveřice specializovaných komponent:

* **Řízení souběhu (`AttemptConcurrencyGate`):** Spuštění i odevzdání pokusu je chráněno dvouúrovňovým zámkem na dvojici
  `(UserId, QuizId)` – nejprve lokálním `SemaphoreSlim` v rámci instance a následně distribuovaným databázovým zámkem
  MariaDB `SELECT GET_LOCK('Elearning_attempt_{userId}_{quizId}', 15)`. Zámek se při uvolnění explicitně odemyká přes
  `RELEASE_LOCK`, a pokud by uvolnění selhalo, spojení se uzavře (`CloseConnectionAsync`), aby zámek neunikl do
  connection poolu.
* **Kryptograficky deterministické míchání (`QuizShuffler`):** Pokud má kvíz zapnuté náhodné pořadí otázek nebo
  odpovědí, `QuizShuffler` odvodí z `JwtOptions:SecretKey` klíč pomocí **HKDF-SHA256** (kontext `"quiz-shuffler-v1"`) a
  inicializuje generátor **HMAC-SHA256** v čítačovém režimu s odmítacím vzorkováním (eliminace modulo bias) pro
  algoritmus Fisher-Yates. Pořadí je deterministicky určené parametrem `shuffleKey` (ID pokusu), takže zůstává stejné i
  při stránkování otázek nebo obsluze požadavku jinou replikou backendu.
* **Časová politika (`QuizAttemptPolicy`):** Pokud má kvíz nastavený `TimeLimitSeconds`, vyhodnocuje se expirace pokusu
  vůči `StartedAtUtc + TimeLimitSeconds + NetworkDelayToleranceSeconds` (výchozí tolerance síťového zpoždění je **5
  sekund**).
* **Vyhodnocení odpovědí (`QuizSubmissionEvaluator`):** Ověří validitu JSON struktury `AnswersJson`, zkontroluje, že
  otázky patří do daného kvízu, u typů `SingleChoice` a `TrueFalse` povolí maximálně 1 vybranou možnost a zabrání
  duplicitním či cizím ID odpovědí. Každá otázka je hodnocena **binárně** (plný počet bodů pouze při přesné shodě
  množiny vybraných a správných odpovědí) a celkové skóre se zaokrouhluje na dvě desetinná místa
  (`ScorePercent >= PassingThresholdPercent`).

### 5.2 Úložiště a validace souborů (`FileService`)

Nahrávání a stahování souborů (`POST /api/files`, `GET /api/files/{fileId}/download`) prochází vícestupňovou validací a
kontrolou oprávnění:

| MIME typ          | Povolené přípony | Kontrola obsahu / magických bajtů                                                                                   |
|-------------------|------------------|---------------------------------------------------------------------------------------------------------------------|
| `image/jpeg`      | `.jpg`, `.jpeg`  | Hlavička `FF D8 FF`                                                                                                 |
| `image/png`       | `.png`           | Hlavička `89 50 4E 47 0D 0A 1A 0A`                                                                                  |
| `image/gif`       | `.gif`           | Prefix `GIF87a` nebo `GIF89a`                                                                                       |
| `image/webp`      | `.webp`          | Kontejner `RIFF....WEBP`                                                                                            |
| `application/pdf` | `.pdf`           | Prefix `%PDF-`                                                                                                      |
| `video/mp4`       | `.mp4`           | Signatura `ftyp` na offsetu 4                                                                                       |
| `video/webm`      | `.webm`          | EBML hlavička `1A 45 DF A3`                                                                                         |
| `application/zip` | `.zip`           | Lokální hlavička `PK\x03\x04` nebo prázdný archiv `PK\x05\x06`                                                      |
| `text/plain`      | `.txt`           | Kontrola BOM (UTF-8 / UTF-16 LE/BE), validní dekódování celého souboru a zákaz řídicích znaků mimo `\r`, `\n`, `\t` |

Další vlastnosti souborového modulu:

* **Limity velikosti a kvóty:** Globální limit těla požadavku v Kestrelu je `2 MB`, pro upload souborů je navýšen
  atributem `[FileUploadSizeLimit]` na `MaxFileSizeBytes + 1 MB` (výchozí limit souboru je **100 MB**). Dále se hlídá
  kvóta na uživatele (`MaxUserStorageBytes`, v `.env.example` 256 MB) a celková kvóta systému (`MaxTotalStorageBytes`, 1
  GB). Zápis metadat do DB je synchronizován globálním zámkem MariaDB `GET_LOCK("Elearning_file_storage_quota", 10)`.


* **Autorizace a streamování:** K souboru má přístup jeho vlastník, `Admin`, lektor kurzu nebo zapsaný student kurzu, ve
  kterém je soubor použit jako video lekce, příloha lekce či obrázek v kvízu. Stahování podporuje HTTP Range požadavky
  (`enableRangeProcessing: true`) pro plynulé přehrávání videí.


* **Dvoufázové mazání:** `DELETE /api/files/{fileId}` v transakci úrovně `Serializable` se zámkem `FOR UPDATE` ověří, že
  soubor není připojen k žádné lekci, otázce ani odpovědi, a nastaví příznak `DeletedAtUtc`. Fyzické smazání z disku
  provede až služba na pozadí po uplynutí retenční doby (`DeletedFileRetentionSeconds`, výchozí 3600 s).

### 5.3 Dynamické stránkování, filtrování a řazení (`QueryableExtensions`)

Kolekční endpointy podporují jednotné parametry dotazu `RequestQuery` (`Page`, `PageSize`, `SortBy`, `Descending`,
`Filters`):

* **Ochrana proti neomezeným dotazům:** Endpointy označené atributem `[RequiresPaging]` (případně metody
  `ToPagedResultAsync` / `ToShuffledPagedResultAsync`) vyžadují stránkování, jakmile počet záznamů překročí
  `DatabaseLimitsOptions:MaxItemsLoadedWithoutPagination` (výchozí **250** položek); jinak vyhodí
  `PaginationNeededException` (`400 Bad Request`).
* **Whitelist vlastností:** Dynamické filtrování (`Filter<T>`) i řazení (`OrderByProperty<T>`) je povoleno výhradně nad
  vlastnostmi označenými atributy `[Filterable]` a `[Sortable]` (cachováno v `QueryPolicyCache<T>`). Textové filtry
  automaticky escapují zástupné znaky `\`, `%`, `_` a překládají se na SQL `LIKE '%hodnota%'`, zatímco hodnotové typy
  (čísla, datumy, GUID, enumy) používají přesnou shodu. Každé řazení je doplněno sekundárním řazením podle `Id`
  (`ThenBy`), aby bylo stránkování deterministické.

### 5.4 Jednotný formát odpovědí a lokalizace

* **Obálka úspěšných odpovědí (`ApiResponseWrapperFilter`):** Všechny úspěšné JSON odpovědi (`2xx`) jsou automaticky
  zabaleny do struktury `Wrapper<T>`:

```json
{
  "data": {
    ...
  },
  "metadata": {
    "pagination": {
      "page": 1,
      "pageSize": 20,
      "totalItems": 42,
      "totalPages": 3
    },
    "serverInfo": {
      "timestamp": "2026-12-13T16:00:00Z",
      "executionTimeMs": 14
    }
  }
}
```

Položka `executionTimeMs` se vrací pouze v režimu `Development`.

* **Chybové odpovědi a lokalizace:** Výjimky jsou mapovány na `ProblemDetails` včetně `traceId`. Chybové hlášky a
  validační zprávy model bindingu jsou lokalizovány v `Resources.resx` (angličtina) a `Resources.cs.resx` (čeština)podle
  hlavičky `Accept-Language`.

---

## 6. Služby na pozadí a strukturované logování

### Úlohy na pozadí (`BackgroundService`)

Aplikace spouští tři periodické pracovní služby řízené pomocí `PeriodicTimer`:

* **`ExpiredQuizAttemptCleanupService`:** Každých `30 s` (dávka 500 záznamů) vyhledá neodevzdané kvízové pokusy, kterým
  vypršel časový limit včetně síťové tolerance, a hromadným příkazem `ExecuteUpdateAsync` je uzavře se skóre `0 %`
  (`IsPassed = false`).
* **`ExpiredRefreshTokenCleanupService`:** Jednou za `24 hodin` odstraní z databáze refresh tokeny, jejichž platnost
  vypršela před více než 1 dnem (`ExecuteDeleteAsync`).
* **`FileCleanupService`:** Každou `1 hodinu` (dávka 20 souborů) fyzicky smaže z disku i databáze soubory označené
  příznakem `DeletedAtUtc`, u kterých již uplynula retenční doba `DeletedFileRetentionSeconds` (výchozí 3600 s).

### Strukturované logování (`ELearningLoggerProvider`)

Vlastní poskytovatel logování zapisuje zprávy neblokujícím způsobem přes ohraničený kanál (`Channel` s kapacitou 10 000
zpráv a režimem `DropOldest`) současně na standardní výstup (`stdout`) a do souborů v adresáři `LOG_DIR` (`/app/logs`):

* Soubory jsou pojmenovány podle data, identifikátoru repliky a pořadového segmentu:`app-YYYY-MM-DD-{replicaId}[.N].log`
  (retence 14 dní).
* Denní kvóta pro běžné provozní logy (`Information` a nižší) je **45 MB** na repliku; po jejím dosažení se nižší úrovně
  potlačí, ale **auditní události** (ID `9000–9999` a `11000–11999`) a logy úrovně **`Warning` a vyšší** zapisují dál až
  do stropu **50 MB** na segment (maximálně 10 segmentů denně).

---

## 7. Přehled REST API

Kompletní interaktivní specifikace API je ve vývojovém režimu dostupná na `/scalar` a `/openapi/v1.json`. Všechny
koncové body (mimo veřejných akcí v `AuthController` a `/health`) vyžadují platný JWT Bearer token.

| Doména          | Metoda                            | Cesta                                                               | Oprávnění                                | Popis                                                                         |
|-----------------|-----------------------------------|---------------------------------------------------------------------|------------------------------------------|-------------------------------------------------------------------------------|
| **System**      | `GET`                             | `/health`                                                           | Veřejné                                  | Zdravotní kontrola aplikace (bez rate limitingu)                              |
| **Auth**        | `POST`                            | `/api/auth/register`                                                | Veřejné + `Origin`                       | Registrace nového uživatele, vydání JWT a `refreshToken` cookie               |
| **Auth**        | `POST`                            | `/api/auth/login`                                                   | Veřejné + `Origin`                       | Přihlášení jménem/e-mailem a heslem, vydání JWT a cookie                      |
| **Auth**        | `POST`                            | `/api/auth/refresh`                                                 | Cookie + `Origin`                        | Obnova access tokenu a rotace refresh cookie                                  |
| **Auth**        | `POST`                            | `/api/auth/logout`                                                  | Cookie / Bearer                          | Odhlášení relace, revokace refresh tokenu a blacklist JWT                     |
| **Users**       | `GET`                             | `/api/users/me/courses`                                             | Přihlášený                               | Stránkovaný seznam kurzů přihlášeného uživatele                               |
| **Users**       | `GET`                             | `/api/users/me/files`                                               | Přihlášený                               | Stránkovaný seznam nahraných souborů uživatele                                |
| **Users**       | `GET`                             | `/api/users/me/progress/{courseId}`                                 | Přihlášený                               | Stav dokončení jednotlivých lekcí uživatele v kurzu                           |
| **Users**       | `GET`                             | `/api/users`                                                        | `Admin`, `Instructor`                    | Stránkovaný a filtrovatelný seznam uživatelů                                  |
| **Users**       | `PUT` / `DELETE`                  | `/api/users`                                                        | Přihlášený                               | Úprava vlastního profilu (revokuje JWT) nebo smazání účtu                     |
| **Admin**       | `GET` / `PUT` / `DELETE`          | `/api/admin/users/{userId}`                                         | `Admin`                                  | Detail, úprava nebo smazání libovolného uživatele                             |
| **Admin**       | `PUT`                             | `/api/admin/users/{userId}/role`                                    | `Admin`                                  | Změna role uživatele a okamžité ukončení všech jeho relací                    |
| **Admin**       | `GET` / `DELETE`                  | `/api/admin/users/{userId}/sessions[/{sessionId}]`                  | `Admin`                                  | Výpis aktivních relací uživatele a ukončení jedné nebo všech relací           |
| **Courses**     | `GET`                             | `/api/courses/thumbnails`                                           | Přihlášený                               | Katalog náhledů kurzů (stránkování, vyhledávání, řazení)                      |
| **Courses**     | `GET`                             | `/api/courses/manageable`                                           | Přihlášený                               | Kurzy, které může aktuální uživatel spravovat                                 |
| **Courses**     | `GET`                             | `/api/courses`                                                      | `Admin`                                  | Kompletní administrátorský přehled všech kurzů                                |
| **Courses**     | `GET`                             | `/api/courses/{id}`                                                 | Přihlášený                               | Detail kurzu                                                                  |
| **Courses**     | `GET`                             | `/api/courses/{courseId}/instructors`                               | Přihlášený                               | Seznam lektorů přiřazených ke kurzu                                           |
| **Courses**     | `GET`                             | `/api/courses/{courseId}/sections`                                  | Přihlášený                               | Seznam tematických sekcí kurzu                                                |
| **Courses**     | `POST` / `PUT` / `DELETE`         | `/api/courses[/{id}]`                                               | `Admin`, `Instructor`                    | Vytvoření, úprava a smazání kurzu                                             |
| **Courses**     | `PUT`                             | `/api/courses/{id}/instructors`                                     | `Admin`, `Instructor`                    | Úprava seznamu lektorů kurzu                                                  |
| **Enrollments** | `GET`                             | `/api/enrollments/{courseId}`                                       | `Admin`, `Instructor`                    | Seznam studentů zapsaných v kurzu                                             |
| **Enrollments** | `POST` / `DELETE`                 | `/api/enrollments[/{courseId}]`                                     | `Student`                                | Zápis studenta do kurzu (s přístupovým klíčem u uzavřených kurzů) a odhlášení |
| **Enrollments** | `POST` / `DELETE`                 | `/api/enrollments/forceenroll`                                      | `/{courseId}/{studentId}`                | `Admin`, `Instructor`                                                         | Manuální zapsání nebo odebrání studenta lektorem či správcem |
| **Sections**    | `GET`                             | `/api/sections/{sectionId}`                                         | `Admin`, `Instructor`                    | Detail sekce pro úpravy                                                       |
| **Sections**    | `GET`                             | `/api/sections/{sectionId}/lessons`                                 | `/quizzes`                               | Přihlášený                                                                    | Výpis lekcí a kvízů v rámci sekce |
| **Sections**    | `POST` / `PUT` / `DELETE`         | `/api/sections[/{sectionId}]`                                       | `Admin`, `Instructor`                    | Vytvoření, úprava a smazání sekce                                             |
| **Lessons**     | `GET`                             | `/api/lessons/{id}`                                                 | `/{lessonId}/attachments`                | Přihlášený                                                                    | Detail lekce a seznam jejích příloh |
| **Lessons**     | `POST` / `PUT` / `DELETE`         | `/api/lessons[/{lessonId}]`                                         | `Admin`, `Instructor`                    | Vytvoření, úprava a smazání lekce                                             |
| **Lessons**     | `POST` / `DELETE`                 | `/api/lessons/attachments`                                          | `/{lessonId}/attachments/{attachmentId}` | `Admin`, `Instructor`                                                         | Připojení a odebrání souborové přílohy lekce |
| **Lessons**     | `PUT`                             | `/api/lessons/{lessonId}/progress`                                  | `Student`                                | Označení lekce jako dokončené / nedokončené                                   |
| **Quizzes**     | `GET`                             | `/api/quizzes/{quizId}`                                             | `/{quizId}/questions`                    | Přihlášený                                                                    | Metadata kvízu a seznam otázek bez správných odpovědí |
| **Quizzes**     | `GET`                             | `/api/quizzes/{quizId}/editor`                                      | `Admin`, `Instructor`                    | Kompletní data kvízu pro editor včetně správných odpovědí                     |
| **Quizzes**     | `POST` / `PUT` / `DELETE`         | `/api/quizzes[/{quizId}]`                                           | `Admin`, `Instructor`                    | Vytvoření, úprava a smazání kvízu                                             |
| **Quizzes**     | `GET`                             | `/api/quizzes/{quizId}/my-attempts`                                 | `/attempts`                              | Přihlášený / `Instructor`                                                     | Historie vlastních pokusů nebo přehled pokusů všech studentů |
| **Quizzes**     | `POST`                            | `/api/quizzes/attempt/start`                                        | `/attempt/end`                           | Přihlášený                                                                    | Zahájení a odevzdání (automatické vyhodnocení) kvízového pokusu |
| **Quizzes**     | `GET`                             | `/api/quizzes/attempt/{attemptId}`                                  | Přihlášený                               | Detail konkrétního pokusu včetně vyhodnocení odpovědí                         |
| **Questions**   | `GET` / `POST` / `PUT` / `DELETE` | `/api/questions[/{questionId}]`                                     | `Admin`, `Instructor`                    | Správa otázek v kvízu                                                         |
| **Questions**   | `GET` / `POST` / `PUT` / `DELETE` | `/api/questions/{questionId}/options[/editor       \| /{optionId}]` | Přihlášený / `Instructor`                | Zobrazení možností odpovědí a jejich správa v editoru                         |
| **Files**       | `POST` / `DELETE`                 | `/api/files[/{fileId}]`                                             | `Admin`, `Instructor`                    | Nahrání souboru (`multipart/form-data`) a jeho označení ke smazání            |
| **Files**       | `GET`                             | `/api/files/{fileId}`                                               | `/{fileId}/download`                     | Přihlášený                                                                    | Získání metadat a stažení / streamování obsahu souboru

---

## 8. Konfigurace, nasazení a horizontální škálování

### Konfigurační proměnné (`appsettings.json` a prostředí)

Konfigurace se načítá ze souboru `appsettings.json` a přepisuje proměnnými prostředí (v režimu `Development` také ze
souboru `.env` přes `DotNetEnv`). Všechny konfigurační sekce jsou při startu ověřovány pomocí
`ValidateDataAnnotations().ValidateOnStart()`:

| Klíč / Proměnná prostředí                                | Výchozí hodnota (`appsettings.json`)  | Popis                                                                                        |
|----------------------------------------------------------|---------------------------------------|----------------------------------------------------------------------------------------------|
| `ConnectionStrings__DefaultConnection`                   | *(povinné)*                           | Připojovací řetězec k databázi MariaDB 12.3.                                                 |
| `ConnectionStrings__Redis`                               | *(povinné)*                           | Adresa a port instance Redis 7.                                                              |
| `JwtOptions__SecretKey`                                  | *(povinné, min. 32 B)*                | Podpisový klíč JWT a kořenový klíč pro `QuizShuffler` (v produkci doporučeno min. 64 znaků). |
| `JwtOptions__Issuer` / `Audience`                        | *(povinné)*                           | Vydavatel a cílové publikum JWT tokenů.                                                      |
| `JwtOptions__AccessTokenExpirationMinutes`               | `10`                                  | Platnost JWT access tokenu v minutách.                                                       |
| `JwtOptions__RefreshTokenExpirationDays`                 | `1`                                   | Platnost refresh tokenu ve dnech.                                                            |
| `DataProtection__KeyDirectory`                           | *(povinné)*                           | Adresář pro XML klíče Data Protection (v Dockeru `/home/app/dp_keys`).                       |
| `DataProtection__CertificatePath`                        | *(povinné)*                           | Cesta k PKCS#12 (`.pfx`) certifikátu s privátním klíčem pro šifrování klíčů.                 |
| `DataProtection__CertificatePasswordFile`                | *(povinné)*                           | Cesta k souboru s heslem k PFX certifikátu.                                                  |
| `FileStorageOptions__RootPath`                           | `uploads` (`/app/uploads`)            | Kořenový adresář souborového úložiště.                                                       |
| `FileStorageOptions__MaxFileSizeBytes`                   | `104857600` (100 MB)                  | Maximální velikost jednoho nahraného souboru.                                                |
| `FileStorageOptions__MaxUserStorageBytes`                | `268435456` (256 MB v `.env.example`) | Maximální celkový objem souborů na jednoho uživatele.                                        |
| `FileStorageOptions__MaxTotalStorageBytes`               | `1073741824` (1 GB v `.env.example`)  | Globální kvóta úložiště pro celou aplikaci.                                                  |
| `FileStorageOptions__DeletedFileRetentionSeconds`        | `3600`                                | Doba v sekundách od smazání souboru do jeho fyzického odstranění z disku.                    |
| `DatabaseLimitsOptions__MaxItemsLoadedWithoutPagination` | `250`                                 | Maximální počet položek vrácených bez stránkování.                                           |
| `Config__NetworkDelayToleranceSeconds`                   | `5`                                   | Časová rezerva přičítaná k časovému limitu kvízu při odevzdání.                              |
| `ForwardedHeaders__KnownProxies__0`                      | `172.28.0.2` (v Dockeru)              | Důvěryhodná IP adresa reverzní proxy Caddy v síti `app_net`.                                 |
| `CorsSettings__AllowedOrigins`                           | `[]`                                  | Povolené originy pro cross-origin požadavky (prázdné za Caddy na jedné doméně).              |

### Profily nasazení (Docker Compose)

Společný základ služeb definuje `docker-compose.base.yaml`, na který navazují čtyři spustitelné konfigurace:

| Konfigurační soubor                | Scénář nasazení                    | Architektura a síťové vystavení                                                                                                                                   |
|------------------------------------|------------------------------------|-------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| `docker-compose.dev.backend.yaml`  | Lokální vývoj backendu v IDE       | Spouští pouze `db` (`127.0.0.1:3306`) a `redis` (`127.0.0.1:6379`); backend běží přímo na hostiteli.                                                              |
| `docker-compose.dev.frontend.yaml` | Lokální vývoj frontendu (Vite)     | Spouští `db`, `redis` a `backend`(`Development`,`127.0.0.1:8080`) s povoleným CORS pro `localhost:5173`.                                                          |
| `docker-compose.yaml`              | Kompletní vývojový stack v Dockeru | Spouští `caddy` (`80`, `443` s interní CA pro`localhost`), `frontend`, `backend` (`Development`), `db` a `redis`.                                                 |
| `docker-compose.prod.yaml`         | Produkční nasazení                 | Spouští `caddy` (Let's Encrypt TLS + round-robin load balancer na`/api/*`), `frontend`, **2 repliky `backend**` (`Production`), `db` a `redis` s AOF persistencí. |

### Běh ve více replikách (Stateless Horizontal Scaling)

V produkčním nasazení (`docker-compose.prod.yaml`) běží backend ve **2 paralelních replikách** za reverzní proxy Caddy
(`dynamic a backend 8080`, `lb_policy round_robin`). Replikační konzistence je zajištěna sdílením veškerého stavu mimo
paměť procesu:

* **Relační data a distribuované zámky:** Sdílená databáze MariaDB 12.3 včetně pojmenovaných advisory zámků `GET_LOCK`
  pro kvízové pokusy a kvóty souborů.


* **Cache, rate limiting a blacklist:** Sdílená instance Redis 7 s jedním sdíleným `IConnectionMultiplexer` na repliku.


* **Data Protection a soubory:** Obě repliky sdílejí stejný PFX certifikát připojený jako Docker secret
  (`/run/secrets/data_protection_*`) a sdílené svazky `dp_keys` (`/home/app/dp_keys`), `filestorage` (`/app/uploads`) a
  `logs` (`/app/logs`, kde každá replika zapisuje do vlastních souborů podle `REPLICA_ID` / názvu kontejneru).

---

## 9. Testování

Kvalita kódu a bezpečnostní invarianty jsou ověřovány na dvou úrovních automatizovaných testů:

* **Jednotkové testy (`Backend.Tests`):** Testují izolované doménové a infrastrukturní komponenty bez externích
  závislostí – hashování hesel (`Argon2PasswordHasherTests`) a refresh tokenů (`RefreshTokenHasherTests`), generování
  JWT (`JwtTokenGeneratorTests`), Redis blacklist (`TokenBlacklistTests`), vyhodnocování a časovou politiku kvízů
  (`QuizSubmissionEvaluatorTests`, `QuizAttemptPolicyTests`), determinističnost a rovnoměrnost míchání
  (`QuizShufflerTests`), dynamické LINQ filtry a řazení (`QueryableExtensionsTests`, `PaginationPolicyTests`), validaci
  DTO a entit (`RequestDtoValidationTests`, `EntityValidationTests`), validaci konfigurace (`OptionsValidationTests`) i
  middleware a logování (`MiddlewareAndExceptionHandlerTests`, `ELearningLoggerTests`).


* **Integrační testy (`Backend.IntegrationTests`):** Využívají knihovnu **Testcontainers** ke spuštění reálných
  kontejnerů `mariadb:12.3` a `redis:7-alpine` a hostují celou aplikaci v paměti přes `BackendWebApplicationFactory`
  (`WebApplicationFactory<Program>`). Před startem testovací sady se aplikují EF Core migrace a vygeneruje dočasný
  testovací PFX certifikát pro Data Protection. Mezi jednotlivými testy `IntegrationTestFixture.ResetStateAsync`obnovuje
  čistý stav pomocí `TRUNCATE TABLE` (s dočasným vypnutím `FOREIGN_KEY_CHECKS` na stejném spojení), vyprázdnění Redisu
  (`FLUSHDB`) a promazání dočasného adresáře nahraných souborů. Testy ověřují kompletní HTTP tok autentizace a rotace
  cookie (`AuthHttpIntegrationTests`, `AuthIntegrationTests`), zápisy do kurzů (`CourseEnrollmentIntegrationTests`),
  průchod studiem (`LearningPathIntegrationTests`) a autorizaci podle rolí (`RoleAuthorizationIntegrationTests`).