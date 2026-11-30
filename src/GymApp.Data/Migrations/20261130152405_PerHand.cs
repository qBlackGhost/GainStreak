using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GymApp.Data.Migrations
{
    /// <inheritdoc />
    public partial class PerHand : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "RepsLeft",
                table: "SetLogs",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RepsRight",
                table: "SetLogs",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "OneSided",
                table: "ExerciseBarSettings",
                type: "INTEGER",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RepsLeft",
                table: "SetLogs");

            migrationBuilder.DropColumn(
                name: "RepsRight",
                table: "SetLogs");

            migrationBuilder.DropColumn(
                name: "OneSided",
                table: "ExerciseBarSettings");
        }
    }
}
