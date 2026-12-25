using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GymApp.Data.Migrations
{
    /// <inheritdoc />
    public partial class CaptainsChair : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "Exercises",
                columns: new[] { "Id", "MuscleGroup", "Name", "OwnerUserId" },
                values: new object[] { 20001, "Core", "Captain's Chair Leg Raise", null });

            // A user's own exercise of that name becomes the built-in, with its history
            CommonExercises.MergeCustomExercises(migrationBuilder, 20001, 20001);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "Exercises",
                keyColumn: "Id",
                keyValue: 20001);
        }
    }
}
