using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Backend.Migrations
{
    /// <inheritdoc />
    public partial class IndexesAndUniqueConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                ALTER TABLE `Sections`
                    DROP INDEX `IX_Sections_CourseId_Order`,
                    ADD UNIQUE INDEX `IX_Sections_CourseId_Order` (`CourseId`, `Order`);
                """);

            migrationBuilder.Sql(
                """
                ALTER TABLE `Lessons`
                    DROP INDEX `IX_Lessons_SectionId_Order`,
                    ADD UNIQUE INDEX `IX_Lessons_SectionId_Order` (`SectionId`, `Order`);
                """);

            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokens_ExpiresAtUtc",
                table: "RefreshTokens",
                column: "ExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_QuizAttempts_SubmittedAtUtc_StartedAtUtc",
                table: "QuizAttempts",
                columns: new[] { "SubmittedAtUtc", "StartedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RefreshTokens_ExpiresAtUtc",
                table: "RefreshTokens");

            migrationBuilder.DropIndex(
                name: "IX_QuizAttempts_SubmittedAtUtc_StartedAtUtc",
                table: "QuizAttempts");

            migrationBuilder.Sql(
                """
                ALTER TABLE `Sections`
                    DROP INDEX `IX_Sections_CourseId_Order`,
                    ADD INDEX `IX_Sections_CourseId_Order` (`CourseId`, `Order`);
                """);

            migrationBuilder.Sql(
                """
                ALTER TABLE `Lessons`
                    DROP INDEX `IX_Lessons_SectionId_Order`,
                    ADD INDEX `IX_Lessons_SectionId_Order` (`SectionId`, `Order`);
                """);
        }
    }
}