CREATE TABLE IF NOT EXISTS `__EFMigrationsHistory`
(
    `MigrationId`    varchar(150) CHARACTER SET utf8mb4 NOT NULL,
    `ProductVersion` varchar(32) CHARACTER SET utf8mb4  NOT NULL,
    CONSTRAINT `PK___EFMigrationsHistory` PRIMARY KEY (`MigrationId`)
) CHARACTER SET = utf8mb4;

START TRANSACTION;
ALTER DATABASE CHARACTER SET utf8mb4;

CREATE TABLE `Courses`
(
    `Id`          int unsigned                        NOT NULL AUTO_INCREMENT,
    `Title`       varchar(128) CHARACTER SET utf8mb4  NOT NULL,
    `Description` varchar(1024) CHARACTER SET utf8mb4 NOT NULL,
    `AccessKey`   varchar(128) CHARACTER SET utf8mb4  NULL,
    CONSTRAINT `PK_Courses` PRIMARY KEY (`Id`)
) CHARACTER SET = utf8mb4;

CREATE TABLE `Users`
(
    `Id`           int unsigned                       NOT NULL AUTO_INCREMENT,
    `Username`     varchar(32) CHARACTER SET utf8mb4  NOT NULL,
    `Email`        varchar(128) CHARACTER SET utf8mb4 NOT NULL,
    `PasswordHash` varchar(256) CHARACTER SET utf8mb4 NOT NULL,
    `Role`         int                                NOT NULL,
    CONSTRAINT `PK_Users` PRIMARY KEY (`Id`)
) CHARACTER SET = utf8mb4;

CREATE TABLE `Sections`
(
    `Id`       int unsigned                       NOT NULL AUTO_INCREMENT,
    `Title`    varchar(128) CHARACTER SET utf8mb4 NOT NULL,
    `Order`    smallint unsigned                  NOT NULL,
    `CourseId` int unsigned                       NOT NULL,
    CONSTRAINT `PK_Sections` PRIMARY KEY (`Id`),
    CONSTRAINT `FK_Sections_Courses_CourseId` FOREIGN KEY (`CourseId`) REFERENCES `Courses` (`Id`) ON DELETE CASCADE
) CHARACTER SET = utf8mb4;

CREATE TABLE `CourseInstructors`
(
    `InstructorsId`     int unsigned NOT NULL,
    `TeachingCoursesId` int unsigned NOT NULL,
    CONSTRAINT `PK_CourseInstructors` PRIMARY KEY (`InstructorsId`, `TeachingCoursesId`),
    CONSTRAINT `FK_CourseInstructors_Courses_TeachingCoursesId` FOREIGN KEY (`TeachingCoursesId`) REFERENCES `Courses` (`Id`) ON DELETE CASCADE,
    CONSTRAINT `FK_CourseInstructors_Users_InstructorsId` FOREIGN KEY (`InstructorsId`) REFERENCES `Users` (`Id`) ON DELETE CASCADE
) CHARACTER SET = utf8mb4;

CREATE TABLE `Enrollments`
(
    `Id`            int unsigned NOT NULL AUTO_INCREMENT,
    `StudentId`     int unsigned NOT NULL,
    `CourseId`      int unsigned NOT NULL,
    `EnrolledAtUtc` datetime(6)  NOT NULL,
    CONSTRAINT `PK_Enrollments` PRIMARY KEY (`Id`),
    CONSTRAINT `FK_Enrollments_Courses_CourseId` FOREIGN KEY (`CourseId`) REFERENCES `Courses` (`Id`) ON DELETE CASCADE,
    CONSTRAINT `FK_Enrollments_Users_StudentId` FOREIGN KEY (`StudentId`) REFERENCES `Users` (`Id`) ON DELETE CASCADE
) CHARACTER SET = utf8mb4;

CREATE TABLE `RefreshTokens`
(
    `Id`                  int unsigned                       NOT NULL AUTO_INCREMENT,
    `TokenHash`           varchar(255) CHARACTER SET utf8mb4 NOT NULL,
    `JwtId`               varchar(255) CHARACTER SET utf8mb4 NOT NULL,
    `UserId`              int unsigned                       NOT NULL,
    `ExpiresAtUtc`        datetime(6)                        NOT NULL,
    `CreatedAtUtc`        datetime(6)                        NOT NULL,
    `CreatedByIp`         longtext CHARACTER SET utf8mb4     NULL,
    `RevokedAtUtc`        datetime(6)                        NULL,
    `RevokedByIp`         longtext CHARACTER SET utf8mb4     NULL,
    `ReasonRevoked`       longtext CHARACTER SET utf8mb4     NULL,
    `ReplacedByTokenHash` longtext CHARACTER SET utf8mb4     NULL,
    CONSTRAINT `PK_RefreshTokens` PRIMARY KEY (`Id`),
    CONSTRAINT `FK_RefreshTokens_Users_UserId` FOREIGN KEY (`UserId`) REFERENCES `Users` (`Id`) ON DELETE CASCADE
) CHARACTER SET = utf8mb4;

CREATE TABLE `Lessons`
(
    `Id`        int unsigned                       NOT NULL AUTO_INCREMENT,
    `Title`     varchar(128) CHARACTER SET utf8mb4 NOT NULL,
    `Content`   longtext CHARACTER SET utf8mb4     NOT NULL,
    `VideoUrl`  varchar(512) CHARACTER SET utf8mb4 NULL,
    `Order`     smallint unsigned                  NOT NULL,
    `SectionId` int unsigned                       NOT NULL,
    CONSTRAINT `PK_Lessons` PRIMARY KEY (`Id`),
    CONSTRAINT `FK_Lessons_Sections_SectionId` FOREIGN KEY (`SectionId`) REFERENCES `Sections` (`Id`) ON DELETE CASCADE
) CHARACTER SET = utf8mb4;

CREATE TABLE `Quizzes`
(
    `Id`                      int unsigned                       NOT NULL AUTO_INCREMENT,
    `Title`                   varchar(128) CHARACTER SET utf8mb4 NOT NULL,
    `SectionId`               int unsigned                       NOT NULL,
    `MaxAttempts`             smallint unsigned                  NULL,
    `TimeLimitSeconds`        int unsigned                       NULL,
    `PassingThresholdPercent` decimal(5, 2)                      NOT NULL,
    `RandomizeQuestions`      tinyint(1)                         NOT NULL,
    `RandomizeAnswers`        tinyint(1)                         NOT NULL,
    CONSTRAINT `PK_Quizzes` PRIMARY KEY (`Id`),
    CONSTRAINT `FK_Quizzes_Sections_SectionId` FOREIGN KEY (`SectionId`) REFERENCES `Sections` (`Id`) ON DELETE CASCADE
) CHARACTER SET = utf8mb4;

CREATE TABLE `LessonAttachments`
(
    `Id`          int unsigned                        NOT NULL AUTO_INCREMENT,
    `FileName`    varchar(256) CHARACTER SET utf8mb4  NOT NULL,
    `Url`         varchar(2048) CHARACTER SET utf8mb4 NOT NULL,
    `ContentType` varchar(100) CHARACTER SET utf8mb4  NULL,
    `SizeBytes`   bigint                              NULL,
    `LessonId`    int unsigned                        NOT NULL,
    CONSTRAINT `PK_LessonAttachments` PRIMARY KEY (`Id`),
    CONSTRAINT `FK_LessonAttachments_Lessons_LessonId` FOREIGN KEY (`LessonId`) REFERENCES `Lessons` (`Id`) ON DELETE CASCADE
) CHARACTER SET = utf8mb4;

CREATE TABLE `StudentLessonProgresses`
(
    `Id`             int unsigned NOT NULL AUTO_INCREMENT,
    `StudentId`      int unsigned NOT NULL,
    `LessonId`       int unsigned NOT NULL,
    `IsCompleted`    tinyint(1)   NOT NULL,
    `CompletedAtUtc` datetime(6)  NULL,
    CONSTRAINT `PK_StudentLessonProgresses` PRIMARY KEY (`Id`),
    CONSTRAINT `FK_StudentLessonProgresses_Lessons_LessonId` FOREIGN KEY (`LessonId`) REFERENCES `Lessons` (`Id`) ON DELETE CASCADE,
    CONSTRAINT `FK_StudentLessonProgresses_Users_StudentId` FOREIGN KEY (`StudentId`) REFERENCES `Users` (`Id`) ON DELETE CASCADE
) CHARACTER SET = utf8mb4;

CREATE TABLE `Questions`
(
    `Id`       int unsigned                        NOT NULL AUTO_INCREMENT,
    `Text`     varchar(2048) CHARACTER SET utf8mb4 NOT NULL,
    `ImageUrl` varchar(2048) CHARACTER SET utf8mb4 NULL,
    `Type`     int                                 NOT NULL,
    `Points`   smallint unsigned                   NOT NULL,
    `QuizId`   int unsigned                        NOT NULL,
    CONSTRAINT `PK_Questions` PRIMARY KEY (`Id`),
    CONSTRAINT `FK_Questions_Quizzes_QuizId` FOREIGN KEY (`QuizId`) REFERENCES `Quizzes` (`Id`) ON DELETE CASCADE
) CHARACTER SET = utf8mb4;

CREATE TABLE `QuizAttempts`
(
    `Id`             int unsigned  NOT NULL AUTO_INCREMENT,
    `QuizId`         int unsigned  NOT NULL,
    `StudentId`      int unsigned  NOT NULL,
    `StartedAtUtc`   datetime(6)   NOT NULL,
    `SubmittedAtUtc` datetime(6)   NULL,
    `ScorePercent`   decimal(5, 2) NOT NULL,
    `IsPassed`       tinyint(1)    NOT NULL,
    CONSTRAINT `PK_QuizAttempts` PRIMARY KEY (`Id`),
    CONSTRAINT `FK_QuizAttempts_Quizzes_QuizId` FOREIGN KEY (`QuizId`) REFERENCES `Quizzes` (`Id`) ON DELETE CASCADE,
    CONSTRAINT `FK_QuizAttempts_Users_StudentId` FOREIGN KEY (`StudentId`) REFERENCES `Users` (`Id`) ON DELETE CASCADE
) CHARACTER SET = utf8mb4;

CREATE TABLE `AnswerOptions`
(
    `Id`         int unsigned                        NOT NULL AUTO_INCREMENT,
    `Text`       varchar(1024) CHARACTER SET utf8mb4 NOT NULL,
    `ImageUrl`   varchar(2048) CHARACTER SET utf8mb4 NULL,
    `IsCorrect`  tinyint(1)                          NOT NULL,
    `QuestionId` int unsigned                        NOT NULL,
    CONSTRAINT `PK_AnswerOptions` PRIMARY KEY (`Id`),
    CONSTRAINT `FK_AnswerOptions_Questions_QuestionId` FOREIGN KEY (`QuestionId`) REFERENCES `Questions` (`Id`) ON DELETE CASCADE
) CHARACTER SET = utf8mb4;

CREATE TABLE `StudentAnswers`
(
    `Id`                    int unsigned                        NOT NULL AUTO_INCREMENT,
    `QuizAttemptId`         int unsigned                        NOT NULL,
    `QuestionId`            int unsigned                        NOT NULL,
    `SelectedOptionIdsJson` varchar(1024) CHARACTER SET utf8mb4 NOT NULL,
    `IsFullyCorrect`        tinyint(1)                          NOT NULL,
    `AwardedPoints`         smallint unsigned                   NOT NULL,
    CONSTRAINT `PK_StudentAnswers` PRIMARY KEY (`Id`),
    CONSTRAINT `FK_StudentAnswers_Questions_QuestionId` FOREIGN KEY (`QuestionId`) REFERENCES `Questions` (`Id`) ON DELETE RESTRICT,
    CONSTRAINT `FK_StudentAnswers_QuizAttempts_QuizAttemptId` FOREIGN KEY (`QuizAttemptId`) REFERENCES `QuizAttempts` (`Id`) ON DELETE CASCADE
) CHARACTER SET = utf8mb4;

CREATE INDEX `IX_AnswerOptions_QuestionId` ON `AnswerOptions` (`QuestionId`);

CREATE INDEX `IX_CourseInstructors_TeachingCoursesId` ON `CourseInstructors` (`TeachingCoursesId`);

CREATE INDEX `IX_Enrollments_CourseId` ON `Enrollments` (`CourseId`);

CREATE UNIQUE INDEX `IX_Enrollments_StudentId_CourseId` ON `Enrollments` (`StudentId`, `CourseId`);

CREATE INDEX `IX_LessonAttachments_LessonId` ON `LessonAttachments` (`LessonId`);

CREATE INDEX `IX_Lessons_SectionId_Order` ON `Lessons` (`SectionId`, `Order`);

CREATE INDEX `IX_Questions_QuizId` ON `Questions` (`QuizId`);

CREATE INDEX `IX_QuizAttempts_QuizId` ON `QuizAttempts` (`QuizId`);

CREATE INDEX `IX_QuizAttempts_StudentId_QuizId` ON `QuizAttempts` (`StudentId`, `QuizId`);

CREATE INDEX `IX_Quizzes_SectionId` ON `Quizzes` (`SectionId`);

CREATE INDEX `IX_RefreshTokens_JwtId` ON `RefreshTokens` (`JwtId`);

CREATE UNIQUE INDEX `IX_RefreshTokens_TokenHash` ON `RefreshTokens` (`TokenHash`);

CREATE INDEX `IX_RefreshTokens_UserId` ON `RefreshTokens` (`UserId`);

CREATE INDEX `IX_Sections_CourseId_Order` ON `Sections` (`CourseId`, `Order`);

CREATE INDEX `IX_StudentAnswers_QuestionId` ON `StudentAnswers` (`QuestionId`);

CREATE UNIQUE INDEX `IX_StudentAnswers_QuizAttemptId_QuestionId` ON `StudentAnswers` (`QuizAttemptId`, `QuestionId`);

CREATE INDEX `IX_StudentLessonProgresses_LessonId` ON `StudentLessonProgresses` (`LessonId`);

CREATE UNIQUE INDEX `IX_StudentLessonProgresses_StudentId_LessonId` ON `StudentLessonProgresses` (`StudentId`, `LessonId`);

CREATE UNIQUE INDEX `IX_Users_Email` ON `Users` (`Email`);

CREATE UNIQUE INDEX `IX_Users_Username` ON `Users` (`Username`);

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261108224026_Init', '10.0.15');

COMMIT;

START TRANSACTION;
ALTER TABLE `Users`
    MODIFY COLUMN `Role` tinyint unsigned NOT NULL;

ALTER TABLE `RefreshTokens`
    MODIFY COLUMN `TokenHash` varchar(64) CHARACTER SET utf8mb4 NOT NULL;

ALTER TABLE `RefreshTokens`
    MODIFY COLUMN `RevokedByIp` varchar(45) CHARACTER SET utf8mb4 NULL;

ALTER TABLE `RefreshTokens`
    MODIFY COLUMN `ReplacedByTokenHash` varchar(64) CHARACTER SET utf8mb4 NULL;

ALTER TABLE `RefreshTokens`
    MODIFY COLUMN `ReasonRevoked` varchar(128) CHARACTER SET utf8mb4 NULL;

ALTER TABLE `RefreshTokens`
    MODIFY COLUMN `JwtId` varchar(32) CHARACTER SET utf8mb4 NOT NULL;

ALTER TABLE `RefreshTokens`
    MODIFY COLUMN `CreatedByIp` varchar(45) CHARACTER SET utf8mb4 NULL;

ALTER TABLE `RefreshTokens`
    ADD `DeviceName` varchar(100) CHARACTER SET utf8mb4 NULL;

ALTER TABLE `RefreshTokens`
    ADD `TokenFamilyId` char(36) COLLATE ascii_general_ci NOT NULL DEFAULT '00000000-0000-0000-0000-000000000000';

ALTER TABLE `RefreshTokens`
    ADD `UserAgent` varchar(512) CHARACTER SET utf8mb4 NULL;

ALTER TABLE `Questions`
    MODIFY COLUMN `Type` tinyint unsigned NOT NULL;

CREATE INDEX `IX_RefreshTokens_TokenFamilyId` ON `RefreshTokens` (`TokenFamilyId`);

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261110182434_Auth', '10.0.15');

COMMIT;

START TRANSACTION;
ALTER TABLE `RefreshTokens`
    ADD `AccessTokenExpiresAtUtc` datetime(6) NULL;

UPDATE `RefreshTokens`
SET `AccessTokenExpiresAtUtc` = `ExpiresAtUtc`
WHERE `AccessTokenExpiresAtUtc` IS NULL;

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261110223549_StoreAccessTokenExpiration', '10.0.15');

COMMIT;

START TRANSACTION;
ALTER TABLE `StudentAnswers`
    ADD `SelectedOptionIds` longtext CHARACTER SET utf8mb4 NULL;

UPDATE `StudentAnswers`
SET `SelectedOptionIds` = `SelectedOptionIdsJson`
WHERE `SelectedOptionIdsJson` <> '';

ALTER TABLE `StudentAnswers`
    DROP COLUMN `SelectedOptionIdsJson`;

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261122172914_RemoveJsonFromAnswers', '10.0.15');

COMMIT;

START TRANSACTION;
ALTER TABLE `QuizAttempts`
    DROP FOREIGN KEY `FK_QuizAttempts_Users_StudentId`;

ALTER TABLE `StudentAnswers`
    DROP FOREIGN KEY `FK_StudentAnswers_Questions_QuestionId`;

ALTER TABLE `StudentAnswers`
    DROP FOREIGN KEY `FK_StudentAnswers_QuizAttempts_QuizAttemptId`;

ALTER TABLE `QuizAttempts` RENAME COLUMN `StudentId` TO `AttempterId`;

ALTER TABLE `QuizAttempts` RENAME INDEX `IX_QuizAttempts_StudentId_QuizId` TO `IX_QuizAttempts_AttempterId_QuizId`;

ALTER TABLE `StudentAnswers` RENAME `AttempterAnswers`;

ALTER TABLE `AttempterAnswers` RENAME INDEX `IX_StudentAnswers_QuestionId` TO `IX_AttempterAnswers_QuestionId`;

ALTER TABLE `AttempterAnswers` RENAME INDEX `IX_StudentAnswers_QuizAttemptId_QuestionId` TO `IX_AttempterAnswers_QuizAttemptId_QuestionId`;

ALTER TABLE `QuizAttempts`
    ADD CONSTRAINT `FK_QuizAttempts_Users_AttempterId` FOREIGN KEY (`AttempterId`) REFERENCES `Users` (`Id`) ON DELETE CASCADE;

ALTER TABLE `AttempterAnswers`
    ADD CONSTRAINT `FK_AttempterAnswers_Questions_QuestionId` FOREIGN KEY (`QuestionId`) REFERENCES `Questions` (`Id`) ON DELETE RESTRICT;

ALTER TABLE `AttempterAnswers`
    ADD CONSTRAINT `FK_AttempterAnswers_QuizAttempts_QuizAttemptId` FOREIGN KEY (`QuizAttemptId`) REFERENCES `QuizAttempts` (`Id`) ON DELETE CASCADE;

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261128150859_AllowInstructorAndAdminToStartQuizAttempt', '10.0.15');

COMMIT;

START TRANSACTION;
CREATE INDEX `IX_QuizAttempts_SubmittedAtUtc_QuizId` ON `QuizAttempts` (`SubmittedAtUtc`, `QuizId`);

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261202204801_IndexOpenQuizAttempts', '10.0.15');

COMMIT;

START TRANSACTION;
DROP PROCEDURE IF EXISTS `POMELO_BEFORE_DROP_PRIMARY_KEY`;
DELIMITER //
CREATE PROCEDURE `POMELO_BEFORE_DROP_PRIMARY_KEY`(IN `SCHEMA_NAME_ARGUMENT` VARCHAR(255),
                                                  IN `TABLE_NAME_ARGUMENT` VARCHAR(255))
BEGIN
    DECLARE HAS_AUTO_INCREMENT_ID TINYINT(1);
    DECLARE PRIMARY_KEY_COLUMN_NAME VARCHAR(255);
    DECLARE PRIMARY_KEY_TYPE VARCHAR(255);
    DECLARE SQL_EXP VARCHAR(1000);
    SELECT COUNT(*)
    INTO HAS_AUTO_INCREMENT_ID
    FROM `information_schema`.`COLUMNS`
    WHERE `TABLE_SCHEMA` = (SELECT IFNULL(SCHEMA_NAME_ARGUMENT, SCHEMA()))
      AND `TABLE_NAME` = TABLE_NAME_ARGUMENT
      AND `Extra` = 'auto_increment'
      AND `COLUMN_KEY` = 'PRI'
    LIMIT 1;
    IF HAS_AUTO_INCREMENT_ID THEN
        SELECT `COLUMN_TYPE`
        INTO PRIMARY_KEY_TYPE
        FROM `information_schema`.`COLUMNS`
        WHERE `TABLE_SCHEMA` = (SELECT IFNULL(SCHEMA_NAME_ARGUMENT, SCHEMA()))
          AND `TABLE_NAME` = TABLE_NAME_ARGUMENT
          AND `COLUMN_KEY` = 'PRI'
        LIMIT 1;
        SELECT `COLUMN_NAME`
        INTO PRIMARY_KEY_COLUMN_NAME
        FROM `information_schema`.`COLUMNS`
        WHERE `TABLE_SCHEMA` = (SELECT IFNULL(SCHEMA_NAME_ARGUMENT, SCHEMA()))
          AND `TABLE_NAME` = TABLE_NAME_ARGUMENT
          AND `COLUMN_KEY` = 'PRI'
        LIMIT 1;
        SET SQL_EXP =
                CONCAT('ALTER TABLE `', (SELECT IFNULL(SCHEMA_NAME_ARGUMENT, SCHEMA())), '`.`', TABLE_NAME_ARGUMENT,
                       '` MODIFY COLUMN `', PRIMARY_KEY_COLUMN_NAME, '` ', PRIMARY_KEY_TYPE, ' NOT NULL;');
        SET @SQL_EXP = SQL_EXP;
        PREPARE SQL_EXP_EXECUTE FROM @SQL_EXP;
        EXECUTE SQL_EXP_EXECUTE;
        DEALLOCATE PREPARE SQL_EXP_EXECUTE;
    END IF;
END //
DELIMITER ;

DROP PROCEDURE IF EXISTS `POMELO_AFTER_ADD_PRIMARY_KEY`;
DELIMITER //
CREATE PROCEDURE `POMELO_AFTER_ADD_PRIMARY_KEY`(IN `SCHEMA_NAME_ARGUMENT` VARCHAR(255),
                                                IN `TABLE_NAME_ARGUMENT` VARCHAR(255),
                                                IN `COLUMN_NAME_ARGUMENT` VARCHAR(255))
BEGIN
    DECLARE HAS_AUTO_INCREMENT_ID INT(11);
    DECLARE PRIMARY_KEY_COLUMN_NAME VARCHAR(255);
    DECLARE PRIMARY_KEY_TYPE VARCHAR(255);
    DECLARE SQL_EXP VARCHAR(1000);
    SELECT COUNT(*)
    INTO HAS_AUTO_INCREMENT_ID
    FROM `information_schema`.`COLUMNS`
    WHERE `TABLE_SCHEMA` = (SELECT IFNULL(SCHEMA_NAME_ARGUMENT, SCHEMA()))
      AND `TABLE_NAME` = TABLE_NAME_ARGUMENT
      AND `COLUMN_NAME` = COLUMN_NAME_ARGUMENT
      AND `COLUMN_TYPE` LIKE '%int%'
      AND `COLUMN_KEY` = 'PRI';
    IF HAS_AUTO_INCREMENT_ID THEN
        SELECT `COLUMN_TYPE`
        INTO PRIMARY_KEY_TYPE
        FROM `information_schema`.`COLUMNS`
        WHERE `TABLE_SCHEMA` = (SELECT IFNULL(SCHEMA_NAME_ARGUMENT, SCHEMA()))
          AND `TABLE_NAME` = TABLE_NAME_ARGUMENT
          AND `COLUMN_NAME` = COLUMN_NAME_ARGUMENT
          AND `COLUMN_TYPE` LIKE '%int%'
          AND `COLUMN_KEY` = 'PRI';
        SELECT `COLUMN_NAME`
        INTO PRIMARY_KEY_COLUMN_NAME
        FROM `information_schema`.`COLUMNS`
        WHERE `TABLE_SCHEMA` = (SELECT IFNULL(SCHEMA_NAME_ARGUMENT, SCHEMA()))
          AND `TABLE_NAME` = TABLE_NAME_ARGUMENT
          AND `COLUMN_NAME` = COLUMN_NAME_ARGUMENT
          AND `COLUMN_TYPE` LIKE '%int%'
          AND `COLUMN_KEY` = 'PRI';
        SET SQL_EXP =
                CONCAT('ALTER TABLE `', (SELECT IFNULL(SCHEMA_NAME_ARGUMENT, SCHEMA())), '`.`', TABLE_NAME_ARGUMENT,
                       '` MODIFY COLUMN `', PRIMARY_KEY_COLUMN_NAME, '` ', PRIMARY_KEY_TYPE,
                       ' NOT NULL AUTO_INCREMENT;');
        SET @SQL_EXP = SQL_EXP;
        PREPARE SQL_EXP_EXECUTE FROM @SQL_EXP;
        EXECUTE SQL_EXP_EXECUTE;
        DEALLOCATE PREPARE SQL_EXP_EXECUTE;
    END IF;
END //
DELIMITER ;

ALTER TABLE `LessonAttachments` RENAME COLUMN `Id` TO `AttachmentsId`;

ALTER TABLE `LessonAttachments`
    MODIFY COLUMN `AttachmentsId` int unsigned NOT NULL;

CALL POMELO_BEFORE_DROP_PRIMARY_KEY(NULL, 'LessonAttachments');
ALTER TABLE `LessonAttachments`
    DROP PRIMARY KEY;

ALTER TABLE `Questions`
    DROP COLUMN `ImageUrl`;

ALTER TABLE `Lessons`
    DROP COLUMN `VideoUrl`;

ALTER TABLE `LessonAttachments`
    DROP COLUMN `ContentType`;

ALTER TABLE `LessonAttachments`
    DROP COLUMN `FileName`;

ALTER TABLE `LessonAttachments`
    DROP COLUMN `SizeBytes`;

ALTER TABLE `LessonAttachments`
    DROP COLUMN `Url`;

ALTER TABLE `AnswerOptions`
    DROP COLUMN `ImageUrl`;

ALTER TABLE `Questions`
    ADD `ImageId` int unsigned NULL;

ALTER TABLE `Lessons`
    ADD `VideoId` int unsigned NULL;

ALTER TABLE `AnswerOptions`
    ADD `ImageId` int unsigned NULL;

DELETE
FROM LessonAttachments;

ALTER TABLE `LessonAttachments`
    ADD CONSTRAINT `PK_LessonAttachments` PRIMARY KEY (`AttachmentsId`, `LessonId`);

CREATE TABLE `StoredFiles`
(
    `Id`           int unsigned                       NOT NULL AUTO_INCREMENT,
    `StoragePath`  varchar(255) CHARACTER SET utf8mb4 NOT NULL,
    `FileName`     varchar(255) CHARACTER SET utf8mb4 NOT NULL,
    `ContentType`  varchar(128) CHARACTER SET utf8mb4 NOT NULL,
    `SizeBytes`    bigint                             NOT NULL,
    `CreatedAtUtc` datetime(6)                        NOT NULL,
    `DeletedAtUtc` datetime(6)                        NULL,
    `OwnerId`      int unsigned                       NOT NULL,
    CONSTRAINT `PK_StoredFiles` PRIMARY KEY (`Id`),
    CONSTRAINT `FK_StoredFiles_Users_OwnerId` FOREIGN KEY (`OwnerId`) REFERENCES `Users` (`Id`) ON DELETE RESTRICT
) CHARACTER SET = utf8mb4;

CREATE INDEX `IX_Questions_ImageId` ON `Questions` (`ImageId`);

CREATE INDEX `IX_Lessons_VideoId` ON `Lessons` (`VideoId`);

CREATE INDEX `IX_AnswerOptions_ImageId` ON `AnswerOptions` (`ImageId`);

CREATE INDEX `IX_StoredFiles_DeletedAtUtc` ON `StoredFiles` (`DeletedAtUtc`);

CREATE INDEX `IX_StoredFiles_OwnerId` ON `StoredFiles` (`OwnerId`);

CREATE UNIQUE INDEX `IX_StoredFiles_StoragePath` ON `StoredFiles` (`StoragePath`);

ALTER TABLE `AnswerOptions`
    ADD CONSTRAINT `FK_AnswerOptions_StoredFiles_ImageId` FOREIGN KEY (`ImageId`) REFERENCES `StoredFiles` (`Id`) ON DELETE SET NULL;

ALTER TABLE `LessonAttachments`
    ADD CONSTRAINT `FK_LessonAttachments_StoredFiles_AttachmentsId` FOREIGN KEY (`AttachmentsId`) REFERENCES `StoredFiles` (`Id`) ON DELETE CASCADE;

ALTER TABLE `Lessons`
    ADD CONSTRAINT `FK_Lessons_StoredFiles_VideoId` FOREIGN KEY (`VideoId`) REFERENCES `StoredFiles` (`Id`) ON DELETE SET NULL;

ALTER TABLE `Questions`
    ADD CONSTRAINT `FK_Questions_StoredFiles_ImageId` FOREIGN KEY (`ImageId`) REFERENCES `StoredFiles` (`Id`) ON DELETE SET NULL;

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261207184806_ValidationsAndFiles', '10.0.15');

DROP PROCEDURE `POMELO_BEFORE_DROP_PRIMARY_KEY`;

DROP PROCEDURE `POMELO_AFTER_ADD_PRIMARY_KEY`;

COMMIT;

START TRANSACTION;
ALTER TABLE `StoredFiles`
    DROP FOREIGN KEY `FK_StoredFiles_Users_OwnerId`;

ALTER TABLE `StoredFiles`
    MODIFY COLUMN `OwnerId` int unsigned NULL;

ALTER TABLE `StoredFiles`
    ADD CONSTRAINT `FK_StoredFiles_Users_OwnerId` FOREIGN KEY (`OwnerId`) REFERENCES `Users` (`Id`) ON DELETE SET NULL;

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261208190711_MakeStoredFileOwnerNullable', '10.0.15');

COMMIT;

START TRANSACTION;
ALTER TABLE `Sections`
    DROP INDEX `IX_Sections_CourseId_Order`,
    ADD UNIQUE INDEX `IX_Sections_CourseId_Order` (`CourseId`, `Order`);

ALTER TABLE `Lessons`
    DROP INDEX `IX_Lessons_SectionId_Order`,
    ADD UNIQUE INDEX `IX_Lessons_SectionId_Order` (`SectionId`, `Order`);

CREATE INDEX `IX_RefreshTokens_ExpiresAtUtc` ON `RefreshTokens` (`ExpiresAtUtc`);

CREATE INDEX `IX_QuizAttempts_SubmittedAtUtc_StartedAtUtc` ON `QuizAttempts` (`SubmittedAtUtc`, `StartedAtUtc`);

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261213222247_IndexesAndUniqueConstraints', '10.0.16');

COMMIT;

