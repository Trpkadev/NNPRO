using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Backend.Migrations
{
    /// <inheritdoc />
    public partial class ValidationsAndFiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "Id",
                table: "LessonAttachments",
                newName: "AttachmentsId");

            migrationBuilder.AlterColumn<uint>(
                name: "AttachmentsId",
                table: "LessonAttachments",
                type: "int unsigned",
                nullable: false,
                oldClrType: typeof(uint),
                oldType: "int unsigned")
                .OldAnnotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn);

            migrationBuilder.DropPrimaryKey(
                name: "PK_LessonAttachments",
                table: "LessonAttachments");

            migrationBuilder.DropColumn(
                name: "ImageUrl",
                table: "Questions");

            migrationBuilder.DropColumn(
                name: "VideoUrl",
                table: "Lessons");

            migrationBuilder.DropColumn(
                name: "ContentType",
                table: "LessonAttachments");

            migrationBuilder.DropColumn(
                name: "FileName",
                table: "LessonAttachments");

            migrationBuilder.DropColumn(
                name: "SizeBytes",
                table: "LessonAttachments");

            migrationBuilder.DropColumn(
                name: "Url",
                table: "LessonAttachments");

            migrationBuilder.DropColumn(
                name: "ImageUrl",
                table: "AnswerOptions");

            migrationBuilder.AddColumn<uint>(
                name: "ImageId",
                table: "Questions",
                type: "int unsigned",
                nullable: true);

            migrationBuilder.AddColumn<uint>(
                name: "VideoId",
                table: "Lessons",
                type: "int unsigned",
                nullable: true);

            migrationBuilder.AddColumn<uint>(
                name: "ImageId",
                table: "AnswerOptions",
                type: "int unsigned",
                nullable: true);

            migrationBuilder.Sql("DELETE FROM LessonAttachments;");

            migrationBuilder.AddPrimaryKey(
                name: "PK_LessonAttachments",
                table: "LessonAttachments",
                columns: new[] { "AttachmentsId", "LessonId" });

            migrationBuilder.CreateTable(
                name: "StoredFiles",
                columns: table => new
                {
                    Id = table.Column<uint>(type: "int unsigned", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    StoragePath = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    FileName = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ContentType = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    DeletedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    OwnerId = table.Column<uint>(type: "int unsigned", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoredFiles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StoredFiles_Users_OwnerId",
                        column: x => x.OwnerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_Questions_ImageId",
                table: "Questions",
                column: "ImageId");

            migrationBuilder.CreateIndex(
                name: "IX_Lessons_VideoId",
                table: "Lessons",
                column: "VideoId");

            migrationBuilder.CreateIndex(
                name: "IX_AnswerOptions_ImageId",
                table: "AnswerOptions",
                column: "ImageId");

            migrationBuilder.CreateIndex(
                name: "IX_StoredFiles_DeletedAtUtc",
                table: "StoredFiles",
                column: "DeletedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_StoredFiles_OwnerId",
                table: "StoredFiles",
                column: "OwnerId");

            migrationBuilder.CreateIndex(
                name: "IX_StoredFiles_StoragePath",
                table: "StoredFiles",
                column: "StoragePath",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_AnswerOptions_StoredFiles_ImageId",
                table: "AnswerOptions",
                column: "ImageId",
                principalTable: "StoredFiles",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_LessonAttachments_StoredFiles_AttachmentsId",
                table: "LessonAttachments",
                column: "AttachmentsId",
                principalTable: "StoredFiles",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Lessons_StoredFiles_VideoId",
                table: "Lessons",
                column: "VideoId",
                principalTable: "StoredFiles",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Questions_StoredFiles_ImageId",
                table: "Questions",
                column: "ImageId",
                principalTable: "StoredFiles",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AnswerOptions_StoredFiles_ImageId",
                table: "AnswerOptions");

            migrationBuilder.DropForeignKey(
                name: "FK_LessonAttachments_StoredFiles_AttachmentsId",
                table: "LessonAttachments");

            migrationBuilder.DropForeignKey(
                name: "FK_Lessons_StoredFiles_VideoId",
                table: "Lessons");

            migrationBuilder.DropForeignKey(
                name: "FK_Questions_StoredFiles_ImageId",
                table: "Questions");

            migrationBuilder.DropTable(
                name: "StoredFiles");

            migrationBuilder.DropIndex(
                name: "IX_Questions_ImageId",
                table: "Questions");

            migrationBuilder.DropIndex(
                name: "IX_Lessons_VideoId",
                table: "Lessons");

            migrationBuilder.DropPrimaryKey(
                name: "PK_LessonAttachments",
                table: "LessonAttachments");

            migrationBuilder.DropIndex(
                name: "IX_AnswerOptions_ImageId",
                table: "AnswerOptions");

            migrationBuilder.DropColumn(
                name: "ImageId",
                table: "Questions");

            migrationBuilder.DropColumn(
                name: "VideoId",
                table: "Lessons");

            migrationBuilder.DropColumn(
                name: "ImageId",
                table: "AnswerOptions");

            migrationBuilder.RenameColumn(
                name: "AttachmentsId",
                table: "LessonAttachments",
                newName: "Id");

            migrationBuilder.AddPrimaryKey(
                name: "PK_LessonAttachments",
                table: "LessonAttachments",
                column: "Id");

            migrationBuilder.AlterColumn<uint>(
                name: "Id",
                table: "LessonAttachments",
                type: "int unsigned",
                nullable: false,
                oldClrType: typeof(uint),
                oldType: "int unsigned")
                .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn);

            migrationBuilder.AddColumn<string>(
                name: "ImageUrl",
                table: "Questions",
                type: "varchar(2048)",
                maxLength: 2048,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "VideoUrl",
                table: "Lessons",
                type: "varchar(512)",
                maxLength: 512,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "ContentType",
                table: "LessonAttachments",
                type: "varchar(100)",
                maxLength: 100,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "FileName",
                table: "LessonAttachments",
                type: "varchar(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<long>(
                name: "SizeBytes",
                table: "LessonAttachments",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Url",
                table: "LessonAttachments",
                type: "varchar(2048)",
                maxLength: 2048,
                nullable: false,
                defaultValue: "")
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "ImageUrl",
                table: "AnswerOptions",
                type: "varchar(2048)",
                maxLength: 2048,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");
        }
    }
}