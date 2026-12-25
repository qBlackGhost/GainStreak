using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace GymApp.Data.Migrations
{
    /// <inheritdoc />
    public partial class CommonExercises : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "Exercises",
                columns: new[] { "Id", "MuscleGroup", "Name", "OwnerUserId" },
                values: new object[,]
                {
                    { 10001, "Core", "Machine Crunch", null },
                    { 10002, "Core", "Crunch", null },
                    { 10003, "Core", "Side Plank", null },
                    { 10004, "Chest", "Decline Bench Press", null },
                    { 10005, "Chest", "Cable Crossover", null },
                    { 10006, "Back", "Machine Row", null },
                    { 10007, "Back", "Straight-Arm Pulldown", null },
                    { 10008, "Shoulders", "Machine Lateral Raise", null },
                    { 10009, "Shoulders", "Front Raise", null },
                    { 10010, "Shoulders", "Barbell Shrug", null },
                    { 10011, "Shoulders", "Dumbbell Shrug", null },
                    { 10012, "Biceps", "EZ-Bar Curl", null },
                    { 10013, "Biceps", "Machine Preacher Curl", null },
                    { 10014, "Triceps", "Machine Triceps Extension", null },
                    { 10015, "Triceps", "Triceps Dip Machine", null },
                    { 10016, "Quads", "Smith Machine Squat", null },
                    { 10017, "Quads", "Step-Up", null },
                    { 10018, "Glutes", "Machine Hip Thrust", null }
                });

            MergeCustomExercises(migrationBuilder, 10001, 10018);
        }

        /// <summary>A user's own exercise with the name of a new built-in (ignoring case) becomes the built-in: everything
        /// that pointed to it moves over, then it's deleted, so the picker lists the name once and the history stays.
        /// The built-ins are new, so nothing points to them yet and no unique index can clash.</summary>
        internal static void MergeCustomExercises(MigrationBuilder migrationBuilder, int firstId, int lastId)
        {
            // Name is NOCASE, so = ignores case
            migrationBuilder.Sql($"""
                CREATE TEMP TABLE ExerciseMerge AS
                SELECT ROW_NUMBER() OVER (ORDER BY c.Id) AS N, c.Id AS OldId, b.Id AS NewId
                FROM Exercises c JOIN Exercises b ON b.Name = c.Name
                WHERE c.OwnerUserId IS NOT NULL AND b.OwnerUserId IS NULL AND b.Id BETWEEN {firstId} AND {lastId};
                """);

            foreach (var (table, column) in new[]
                     {
                         ("UserDayExercises", "ExerciseId"), ("SetLogs", "ExerciseId"), ("PrAdjustments", "ExerciseId"),
                         ("ExerciseBarSettings", "ExerciseId"), ("LiveSetupMemories", "ExerciseId"),
                         ("LiveSetupMemories", "ReplacesExerciseId"), ("LiveWorkouts", "CurrentExerciseId"),
                     })
                migrationBuilder.Sql($"""
                    UPDATE {table} SET {column} = (SELECT NewId FROM ExerciseMerge WHERE OldId = {column})
                    WHERE {column} IN (SELECT OldId FROM ExerciseMerge);
                    """);

            // Id lists kept as text: "5,9", set choices "9:1:4" (the id follows a comma) and swaps "5:9" (the id can
            // also follow a colon). Each step of the recursion replaces one merged id.
            foreach (var (table, column, afterColon) in new[]
                     {
                         ("WorkoutLogs", "ExerciseIds", false), ("LiveWorkouts", "ExerciseIds", false),
                         ("LiveWorkouts", "SkippedExerciseIds", false), ("LiveWorkouts", "AddedExerciseIds", false),
                         ("LiveWorkouts", "SetupSets", false), ("LiveWorkouts", "SwappedExerciseIds", true),
                     })
            {
                // A swap's planned id is followed by a colon, its replacement by a comma
                var replaced = afterColon
                    ? "replace(replace(l.Text, ',' || m.OldId || ':', ',' || m.NewId || ':'), ':' || m.OldId || ',', ':' || m.NewId || ',')"
                    : column == "SetupSets"
                        ? "replace(l.Text, ',' || m.OldId || ':', ',' || m.NewId || ':')"
                        : "replace(l.Text, ',' || m.OldId || ',', ',' || m.NewId || ',')";
                migrationBuilder.Sql($"""
                    WITH RECURSIVE Lists(Id, N, Text) AS (
                        SELECT Id, 0, ',' || {column} || ',' FROM {table} WHERE {column} <> ''
                        UNION ALL
                        SELECT l.Id, m.N, {replaced} FROM Lists l JOIN ExerciseMerge m ON m.N = l.N + 1
                    ),
                    Done AS (
                        SELECT Id, substr(Text, 2, length(Text) - 2) AS Text FROM Lists
                        WHERE N = (SELECT COUNT(*) FROM ExerciseMerge)
                    )
                    UPDATE {table} SET {column} = (SELECT Text FROM Done WHERE Done.Id = {table}.Id)
                    WHERE Id IN (SELECT Id FROM Done) AND EXISTS (SELECT 1 FROM ExerciseMerge);
                    """);
            }

            migrationBuilder.Sql("DELETE FROM Exercises WHERE Id IN (SELECT OldId FROM ExerciseMerge);");
            migrationBuilder.Sql("DROP TABLE ExerciseMerge;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "Exercises",
                keyColumn: "Id",
                keyValue: 10001);

            migrationBuilder.DeleteData(
                table: "Exercises",
                keyColumn: "Id",
                keyValue: 10002);

            migrationBuilder.DeleteData(
                table: "Exercises",
                keyColumn: "Id",
                keyValue: 10003);

            migrationBuilder.DeleteData(
                table: "Exercises",
                keyColumn: "Id",
                keyValue: 10004);

            migrationBuilder.DeleteData(
                table: "Exercises",
                keyColumn: "Id",
                keyValue: 10005);

            migrationBuilder.DeleteData(
                table: "Exercises",
                keyColumn: "Id",
                keyValue: 10006);

            migrationBuilder.DeleteData(
                table: "Exercises",
                keyColumn: "Id",
                keyValue: 10007);

            migrationBuilder.DeleteData(
                table: "Exercises",
                keyColumn: "Id",
                keyValue: 10008);

            migrationBuilder.DeleteData(
                table: "Exercises",
                keyColumn: "Id",
                keyValue: 10009);

            migrationBuilder.DeleteData(
                table: "Exercises",
                keyColumn: "Id",
                keyValue: 10010);

            migrationBuilder.DeleteData(
                table: "Exercises",
                keyColumn: "Id",
                keyValue: 10011);

            migrationBuilder.DeleteData(
                table: "Exercises",
                keyColumn: "Id",
                keyValue: 10012);

            migrationBuilder.DeleteData(
                table: "Exercises",
                keyColumn: "Id",
                keyValue: 10013);

            migrationBuilder.DeleteData(
                table: "Exercises",
                keyColumn: "Id",
                keyValue: 10014);

            migrationBuilder.DeleteData(
                table: "Exercises",
                keyColumn: "Id",
                keyValue: 10015);

            migrationBuilder.DeleteData(
                table: "Exercises",
                keyColumn: "Id",
                keyValue: 10016);

            migrationBuilder.DeleteData(
                table: "Exercises",
                keyColumn: "Id",
                keyValue: 10017);

            migrationBuilder.DeleteData(
                table: "Exercises",
                keyColumn: "Id",
                keyValue: 10018);
        }
    }
}
