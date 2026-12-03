using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GymApp.Data.Migrations
{
    /// <inheritdoc />
    public partial class RepRange : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "BuilderRepMax",
                table: "Users",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "BuilderRepMin",
                table: "Users",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RepRangeMax",
                table: "ExerciseBarSettings",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RepRangeMin",
                table: "ExerciseBarSettings",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "WeightStepKg",
                table: "ExerciseBarSettings",
                type: "REAL",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BuilderRepMax",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "BuilderRepMin",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "RepRangeMax",
                table: "ExerciseBarSettings");

            migrationBuilder.DropColumn(
                name: "RepRangeMin",
                table: "ExerciseBarSettings");

            migrationBuilder.DropColumn(
                name: "WeightStepKg",
                table: "ExerciseBarSettings");
        }
    }
}
