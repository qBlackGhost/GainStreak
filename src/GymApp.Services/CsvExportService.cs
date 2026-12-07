using GymApp.Core;
using GymApp.Data;
using GymApp.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Services;

/// <summary>What the export would hold: the Backup and restore sheet's "412 sets · 38 workouts".</summary>
public sealed record CsvExportCounts(int Sets, int Workouts);

/// <summary>The two files, named and ready for the share sheet.</summary>
public sealed record CsvExportFiles(CsvExportCounts Counts, IReadOnlyList<(string FileName, byte[] Content, string MimeType)> Files);

/// <summary>The spreadsheet export (0.28.0): one account's sets and workouts as sets.csv and workouts.csv
/// (<see cref="CsvExport"/> writes the text). Read-only.</summary>
public sealed class CsvExportService(IDbContextFactory<AppDbContext> dbFactory)
{
    public const string MimeType = "text/csv";

    public async Task<CsvExportCounts> CountsAsync(int userId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return new(await db.SetLogs.CountAsync(s => s.UserId == userId), await db.WorkoutLogs.CountAsync(w => w.UserId == userId));
    }

    /// <summary>Both files for the account, named for <paramref name="today"/>.</summary>
    public async Task<CsvExportFiles> BuildAsync(int userId, DateOnly today)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var imperial = await db.UserProfiles.AsNoTracking().Where(p => p.UserId == userId)
            .Select(p => p.Units == UnitSystem.Imperial).FirstOrDefaultAsync();
        var logs = await db.WorkoutLogs.AsNoTracking().Where(w => w.UserId == userId).ToListAsync();
        var sets = await db.SetLogs.AsNoTracking().Where(s => s.UserId == userId)
            .Select(s => new { s.Id, s.Date, s.ExerciseId, ExerciseName = s.Exercise.Name, s.Exercise.MuscleGroup, s.SetNumber, s.Kind,
                               s.Reps, s.WeightKg, s.RepsLeft, s.RepsRight })
            .ToListAsync();

        var names = logs.GroupBy(w => w.Date).ToDictionary(g => g.Key, g => g.First().Name);
        // An exercise's place in its day is where its first set was logged
        var order = sets.GroupBy(s => (s.Date, s.ExerciseId)).ToDictionary(g => g.Key, g => g.Min(s => s.Id));
        var setRows = sets
            .OrderBy(s => s.Date).ThenBy(s => order[(s.Date, s.ExerciseId)]).ThenBy(s => s.SetNumber)
            .Select(s => new CsvSetRow(s.Date, names.GetValueOrDefault(s.Date), s.ExerciseName, s.MuscleGroup.ToString(), s.Kind,
                s.SetNumber, s.WeightKg, s.Reps, s.RepsLeft, s.RepsRight))
            .ToList();

        var byDay = sets.ToLookup(s => s.Date);
        var workoutRows = logs.OrderBy(w => w.Date).ThenBy(w => w.Id).Select(w =>
        {
            var day = byDay[w.Date].ToList();
            var (volume, _) = WeeklyRecap.Volume(day.Select(s => new SetEntry(s.Date, s.SetNumber, s.Kind, s.Reps, s.WeightKg)));
            return new CsvWorkoutRow(w.Date, w.Name, w.FilledExercises, w.TotalExercises, w.Verified, w.CardioMinutes, w.CardioOnly,
                day.Count, volume);
        }).ToList();

        return new(new(setRows.Count, workoutRows.Count),
        [
            (CsvExport.FileName("sets", today), CsvExport.Encode(CsvExport.SetsText(setRows, imperial)), MimeType),
            (CsvExport.FileName("workouts", today), CsvExport.Encode(CsvExport.WorkoutsText(workoutRows, imperial)), MimeType),
        ]);
    }
}
