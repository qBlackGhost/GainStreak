using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GymApp.Data.Migrations
{
    /// <summary>0.28.0, the weekly recap: a workout keeps the name it was logged under (the split day's), and Home remembers
    /// the week whose "last week" card was closed. Old split-day logs take their split day's current name.</summary>
    public partial class RecapWorkoutName : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Name",
                table: "WorkoutLogs",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "RecapCardClosedWeek",
                table: "Users",
                type: "TEXT",
                nullable: true);

            // Logs made before 0.28.0: the name their split day has now, where the day still exists
            migrationBuilder.Sql(
                "UPDATE \"WorkoutLogs\" SET \"Name\" = (SELECT \"Name\" FROM \"SplitDays\" WHERE \"SplitDays\".\"Id\" = \"WorkoutLogs\".\"SplitDayId\") " +
                "WHERE \"SplitDayId\" IS NOT NULL AND \"Name\" IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Name",
                table: "WorkoutLogs");

            migrationBuilder.DropColumn(
                name: "RecapCardClosedWeek",
                table: "Users");
        }
    }
}
