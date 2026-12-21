using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GymApp.Data.Migrations
{
    /// <inheritdoc />
    public partial class LiveSetupSets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SetupSets",
                table: "LiveWorkouts",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "LiveSetupMemories",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UserId = table.Column<int>(type: "INTEGER", nullable: false),
                    ExerciseId = table.Column<int>(type: "INTEGER", nullable: false),
                    ReplacesExerciseId = table.Column<int>(type: "INTEGER", nullable: true),
                    WarmupSets = table.Column<int>(type: "INTEGER", nullable: false),
                    WorkingSets = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LiveSetupMemories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LiveSetupMemories_Exercises_ExerciseId",
                        column: x => x.ExerciseId,
                        principalTable: "Exercises",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_LiveSetupMemories_Exercises_ReplacesExerciseId",
                        column: x => x.ReplacesExerciseId,
                        principalTable: "Exercises",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_LiveSetupMemories_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LiveSetupMemories_ExerciseId",
                table: "LiveSetupMemories",
                column: "ExerciseId");

            migrationBuilder.CreateIndex(
                name: "IX_LiveSetupMemories_ReplacesExerciseId",
                table: "LiveSetupMemories",
                column: "ReplacesExerciseId");

            migrationBuilder.CreateIndex(
                name: "IX_LiveSetupMemories_UserId_ExerciseId_ReplacesExerciseId",
                table: "LiveSetupMemories",
                columns: new[] { "UserId", "ExerciseId", "ReplacesExerciseId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LiveSetupMemories");

            migrationBuilder.DropColumn(
                name: "SetupSets",
                table: "LiveWorkouts");
        }
    }
}
