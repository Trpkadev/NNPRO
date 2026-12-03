using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Backend.Migrations
{
    /// <inheritdoc />
    public partial class AllowInstructorAndAdminToStartQuizAttempt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_QuizAttempts_Users_StudentId",
                table: "QuizAttempts");

            migrationBuilder.DropForeignKey(
                name: "FK_StudentAnswers_Questions_QuestionId",
                table: "StudentAnswers");

            migrationBuilder.DropForeignKey(
                name: "FK_StudentAnswers_QuizAttempts_QuizAttemptId",
                table: "StudentAnswers");

            migrationBuilder.RenameColumn(
                name: "StudentId",
                table: "QuizAttempts",
                newName: "AttempterId");

            migrationBuilder.RenameIndex(
                name: "IX_QuizAttempts_StudentId_QuizId",
                table: "QuizAttempts",
                newName: "IX_QuizAttempts_AttempterId_QuizId");

            migrationBuilder.RenameTable(
                name: "StudentAnswers",
                newName: "AttempterAnswers");

            migrationBuilder.RenameIndex(
                name: "IX_StudentAnswers_QuestionId",
                table: "AttempterAnswers",
                newName: "IX_AttempterAnswers_QuestionId");

            migrationBuilder.RenameIndex(
                name: "IX_StudentAnswers_QuizAttemptId_QuestionId",
                table: "AttempterAnswers",
                newName: "IX_AttempterAnswers_QuizAttemptId_QuestionId");

            migrationBuilder.AddForeignKey(
                name: "FK_QuizAttempts_Users_AttempterId",
                table: "QuizAttempts",
                column: "AttempterId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_AttempterAnswers_Questions_QuestionId",
                table: "AttempterAnswers",
                column: "QuestionId",
                principalTable: "Questions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_AttempterAnswers_QuizAttempts_QuizAttemptId",
                table: "AttempterAnswers",
                column: "QuizAttemptId",
                principalTable: "QuizAttempts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_QuizAttempts_Users_AttempterId",
                table: "QuizAttempts");

            migrationBuilder.DropForeignKey(
                name: "FK_AttempterAnswers_Questions_QuestionId",
                table: "AttempterAnswers");

            migrationBuilder.DropForeignKey(
                name: "FK_AttempterAnswers_QuizAttempts_QuizAttemptId",
                table: "AttempterAnswers");

            migrationBuilder.RenameColumn(
                name: "AttempterId",
                table: "QuizAttempts",
                newName: "StudentId");

            migrationBuilder.RenameIndex(
                name: "IX_QuizAttempts_AttempterId_QuizId",
                table: "QuizAttempts",
                newName: "IX_QuizAttempts_StudentId_QuizId");

            migrationBuilder.RenameTable(
                name: "AttempterAnswers",
                newName: "StudentAnswers");

            migrationBuilder.RenameIndex(
                name: "IX_AttempterAnswers_QuestionId",
                table: "StudentAnswers",
                newName: "IX_StudentAnswers_QuestionId");

            migrationBuilder.RenameIndex(
                name: "IX_AttempterAnswers_QuizAttemptId_QuestionId",
                table: "StudentAnswers",
                newName: "IX_StudentAnswers_QuizAttemptId_QuestionId");

            migrationBuilder.AddForeignKey(
                name: "FK_QuizAttempts_Users_StudentId",
                table: "QuizAttempts",
                column: "StudentId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_StudentAnswers_Questions_QuestionId",
                table: "StudentAnswers",
                column: "QuestionId",
                principalTable: "Questions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_StudentAnswers_QuizAttempts_QuizAttemptId",
                table: "StudentAnswers",
                column: "QuizAttemptId",
                principalTable: "QuizAttempts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}