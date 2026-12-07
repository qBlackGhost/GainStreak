using System.Text;
using GymApp.App.ViewModels;
using GymApp.Core;
using GymApp.Data.Models;
using GymApp.Services;

namespace GymApp.Tests;

/// <summary>The spreadsheet export (0.28.0): the CSV text, the service that reads an account, and the sheet's section.</summary>
public class CsvExportTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"gymapp-csv-{Guid.NewGuid():N}");
    private readonly int _alex;
    private readonly int _bea;
    private static readonly DateOnly Today = new(2026, 12, 7);

    public CsvExportTests()
    {
        _alex = _db.AddUser("alex");
        _bea = _db.AddUser("bea");
    }

    public void Dispose()
    {
        _db.Dispose();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private CsvExportService Service() => new(_db);

    private static string Text(byte[] file) => Encoding.UTF8.GetString(file, 3, file.Length - 3);

    private static string[] Lines(byte[] file) => Text(file).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

    private int ExerciseId(string name)
    {
        using var db = _db.CreateDbContext();
        return db.Exercises.First(e => e.Name == name).Id;
    }

    private void Set(int userId, DateOnly date, int exerciseId, int number, SetKind kind, int reps, double kg, int? left = null, int? right = null)
    {
        using var db = _db.CreateDbContext();
        db.SetLogs.Add(new SetLog { UserId = userId, ExerciseId = exerciseId, Date = date, SetNumber = number, Kind = kind,
            Reps = reps, WeightKg = kg, RepsLeft = left, RepsRight = right });
        db.SaveChanges();
    }

    private void Workout(int userId, DateOnly date, string? name = null, Action<WorkoutLog>? more = null)
    {
        using var db = _db.CreateDbContext();
        var log = new WorkoutLog { UserId = userId, Date = date, Name = name };
        more?.Invoke(log);
        db.WorkoutLogs.Add(log);
        db.SaveChanges();
    }

    private void Imperial(int userId)
    {
        using var db = _db.CreateDbContext();
        db.UserProfiles.Add(new UserProfile { UserId = userId, Units = UnitSystem.Imperial });
        db.SaveChanges();
    }

    private int Custom(int userId, string name)
    {
        using var db = _db.CreateDbContext();
        var e = new Exercise { Name = name, MuscleGroup = MuscleGroup.Chest, OwnerUserId = userId };
        db.Exercises.Add(e);
        db.SaveChanges();
        return e.Id;
    }

    // ----- the CSV text

    [Theory]
    [InlineData("Bench press", "Bench press")]
    [InlineData("Curl, EZ bar", "\"Curl, EZ bar\"")]
    [InlineData("The \"big\" one", "\"The \"\"big\"\" one\"")]
    [InlineData("Line one\nLine two", "\"Line one\nLine two\"")]
    [InlineData("Line one\r\nLine two", "\"Line one\r\nLine two\"")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Text_QuotesWhatNeedsIt(string? value, string expected) => Assert.Equal(expected, CsvExport.Text(value));

    [Theory]
    [InlineData("=SUM(A1)", "'=SUM(A1)")]
    [InlineData("+1", "'+1")]
    [InlineData("-2", "'-2")]
    [InlineData("@home", "'@home")]
    [InlineData("=HYPERLINK(\"x\",\"y\")", "\"'=HYPERLINK(\"\"x\"\",\"\"y\"\")\"")]
    [InlineData("A=B", "A=B")]
    public void Text_DefusesFormulas(string value, string expected) => Assert.Equal(expected, CsvExport.Text(value));

    [Fact] public void Encode_StartsWithTheBom_AndRowsEndWithCrLf()
    {
        var bytes = CsvExport.Encode(CsvExport.SetsText([], imperial: false));
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        var text = Text(bytes);
        Assert.Equal("Date,Workout,Exercise,Muscle,Kind,Set,Weight (kg),Reps,Left reps,Right reps\r\n", text);
    }

    [Fact] public void Encode_KeepsNonAsciiNames()
    {
        var row = new CsvSetRow(Today, "Ziua Ș", "Fluturări ×", "Chest", SetKind.Working, 1, 10, 8, null, null);
        Assert.Contains("Ziua Ș,Fluturări ×", Text(CsvExport.Encode(CsvExport.SetsText([row], false))));
    }

    [Fact] public void Numbers_UseAPoint_AndNoThousandsSeparator()
    {
        var old = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("ro-RO");
        try
        {
            var row = new CsvSetRow(Today, null, "Squat", "Quads", SetKind.Working, 1, 1234.5, 5, null, null);
            Assert.Equal("2026-12-07,,Squat,Quads,Working,1,1234.5,5,,", CsvExport.SetsText([row], false).Split("\r\n")[1]);
        }
        finally { Thread.CurrentThread.CurrentCulture = old; }
    }

    [Fact] public void SetsText_AddsALbColumn_OnlyForImperial()
    {
        var row = new CsvSetRow(Today, null, "Bench", "Chest", SetKind.Drop, 2, 100, 5, 4, 5);
        var metric = CsvExport.SetsText([row], false).Split("\r\n");
        var imperial = CsvExport.SetsText([row], true).Split("\r\n");
        Assert.DoesNotContain("Weight (lb)", metric[0]);
        Assert.Equal("Date,Workout,Exercise,Muscle,Kind,Set,Weight (kg),Weight (lb),Reps,Left reps,Right reps", imperial[0]);
        Assert.Equal("2026-12-07,,Bench,Chest,Drop,2,100,220.5,5,4,5", imperial[1]);
    }

    [Fact] public void WorkoutsText_AddsAVolumeLbColumn_OnlyForImperial()
    {
        var row = new CsvWorkoutRow(Today, "Push", 3, 4, true, 20, false, 9, 1000);
        var metric = CsvExport.WorkoutsText([row], false).Split("\r\n");
        var imperial = CsvExport.WorkoutsText([row], true).Split("\r\n");
        Assert.Equal("Date,Workout,Exercises done,Exercises planned,Verified at gym,Cardio minutes,Cardio only,Sets,Volume (kg)", metric[0]);
        Assert.EndsWith(",Volume (kg),Volume (lb)", imperial[0]);
        Assert.Equal("2026-12-07,Push,3,4,Yes,20,No,9,1000", metric[1]);
        Assert.Equal("2026-12-07,Push,3,4,Yes,20,No,9,1000,2204.6", imperial[1]);
    }

    [Fact] public void WorkoutsText_LeavesUnknownsEmpty()
    {
        var row = new CsvWorkoutRow(Today, null, null, null, null, null, true, 0, 0);
        Assert.Equal("2026-12-07,,,,,,Yes,0,0", CsvExport.WorkoutsText([row], false).Split("\r\n")[1]);
    }

    [Fact] public void FileName_UsesTheDay() =>
        Assert.Equal("GainStreak-sets-2026-12-07.csv", CsvExport.FileName("sets", Today));

    // ----- the service

    [Fact] public async Task Build_NamesTheTwoFiles_AndJoinsWorkoutNamesToSets()
    {
        var bench = ExerciseId("Bench Press");
        Workout(_alex, new DateOnly(2026, 11, 2), "Push day");
        Set(_alex, new DateOnly(2026, 11, 2), bench, 1, SetKind.Working, 8, 60);
        Set(_alex, new DateOnly(2026, 11, 3), bench, 1, SetKind.Working, 8, 62.5);   // no workout log that day

        var result = await Service().BuildAsync(_alex, Today);

        Assert.Equal(["GainStreak-sets-2026-12-07.csv", "GainStreak-workouts-2026-12-07.csv"], result.Files.Select(f => f.FileName));
        Assert.All(result.Files, f => Assert.Equal("text/csv", f.MimeType));
        var sets = Lines(result.Files[0].Content);
        Assert.Equal("2026-11-02,Push day,Bench Press,Chest,Working,1,60,8,,", sets[1]);
        Assert.Equal("2026-11-03,,Bench Press,Chest,Working,1,62.5,8,,", sets[2]);
        foreach (var line in sets.Take(3)) Console.WriteLine("sets.csv: " + line);
        foreach (var line in Lines(result.Files[1].Content).Take(3)) Console.WriteLine("workouts.csv: " + line);
    }

    [Fact] public async Task Build_OrdersByDate_ThenExerciseOrderInTheDay_ThenSetNumber()
    {
        var bench = ExerciseId("Bench Press");
        var squat = ExerciseId("Squat");
        var d1 = new DateOnly(2026, 11, 1);
        var d2 = new DateOnly(2026, 11, 2);
        // Logged out of order: the later day first, and squat before bench on the day
        Set(_alex, d2, bench, 1, SetKind.Working, 5, 50);
        Set(_alex, d1, squat, 1, SetKind.Working, 5, 80);
        Set(_alex, d1, squat, 2, SetKind.Working, 5, 80);
        Set(_alex, d1, bench, 1, SetKind.Warmup, 10, 20);

        var lines = Lines((await Service().BuildAsync(_alex, Today)).Files[0].Content);
        var order = lines.Skip(1).Select(l => string.Join('|', l.Split(',')[0], l.Split(',')[2], l.Split(',')[5])).ToList();
        Assert.Equal(["2026-11-01|Squat|1", "2026-11-01|Squat|2", "2026-11-01|Bench Press|1", "2026-11-02|Bench Press|1"], order);
    }

    [Fact] public async Task Build_WritesTheKindsAndTheSides()
    {
        var curl = ExerciseId("Dumbbell Curl");
        var d = new DateOnly(2026, 11, 1);
        Set(_alex, d, curl, 1, SetKind.Warmup, 10, 5);
        Set(_alex, d, curl, 2, SetKind.Working, 9, 10, 4, 5);
        Set(_alex, d, curl, 3, SetKind.Drop, 6, 7.5);

        var lines = Lines((await Service().BuildAsync(_alex, Today)).Files[0].Content);
        Assert.Contains(",Warm-up,1,5,10,,", lines[1]);
        Assert.Contains(",Working,2,10,9,4,5", lines[2]);
        Assert.Contains(",Drop,3,7.5,6,,", lines[3]);
    }

    [Fact] public async Task Build_VolumeIgnoresWarmups_AndCountsEverySet()
    {
        var bench = ExerciseId("Bench Press");
        var d = new DateOnly(2026, 11, 1);
        Workout(_alex, d, "Push", w => { w.FilledExercises = 2; w.TotalExercises = 3; w.Verified = false; w.CardioMinutes = 15; });
        Set(_alex, d, bench, 1, SetKind.Warmup, 10, 20);   // not counted in the volume
        Set(_alex, d, bench, 2, SetKind.Working, 5, 100);  // 500
        Set(_alex, d, bench, 3, SetKind.Drop, 10, 50);     // 500

        var lines = Lines((await Service().BuildAsync(_alex, Today)).Files[1].Content);
        Assert.Equal(2, lines.Length);
        Assert.Equal("2026-11-01,Push,2,3,No,15,No,3,1000", lines[1]);
    }

    [Fact] public async Task Build_AWorkoutWithoutSets_StillGetsARow()
    {
        Workout(_alex, new DateOnly(2026, 11, 1), "Run", w => w.CardioOnly = true);
        Workout(_alex, new DateOnly(2026, 10, 30));
        var lines = Lines((await Service().BuildAsync(_alex, Today)).Files[1].Content);
        Assert.Equal("2026-10-30,,,,,,No,0,0", lines[1]);
        Assert.Equal("2026-11-01,Run,,,,,Yes,0,0", lines[2]);
    }

    [Fact] public async Task Build_AddsLbColumns_OnlyForAnImperialAccount()
    {
        var bench = ExerciseId("Bench Press");
        var d = new DateOnly(2026, 11, 1);
        foreach (var user in new[] { _alex, _bea })
        {
            Workout(user, d);
            Set(user, d, bench, 1, SetKind.Working, 5, 100);
        }
        Imperial(_bea);

        var alex = await Service().BuildAsync(_alex, Today);
        var bea = await Service().BuildAsync(_bea, Today);
        Assert.DoesNotContain("(lb)", Text(alex.Files[0].Content));
        Assert.DoesNotContain("(lb)", Text(alex.Files[1].Content));
        Assert.Contains("Weight (lb)", Lines(bea.Files[0].Content)[0]);
        Assert.Contains("Volume (lb)", Lines(bea.Files[1].Content)[0]);
        Assert.Contains(",100,220.5,5,", Lines(bea.Files[0].Content)[1]);
    }

    [Fact] public async Task Build_ExportsOnlyTheSignedInAccount()
    {
        var bench = ExerciseId("Bench Press");
        var mine = Custom(_alex, "Alex's =cable fly");
        var d = new DateOnly(2026, 11, 1);
        Workout(_alex, d, "Mine");
        Set(_alex, d, mine, 1, SetKind.Working, 5, 10);
        Workout(_bea, d, "Bea's");
        Set(_bea, d, bench, 1, SetKind.Working, 5, 99);

        var result = await Service().BuildAsync(_alex, Today);
        var all = Text(result.Files[0].Content) + Text(result.Files[1].Content);
        Assert.DoesNotContain("Bea", all);
        Assert.DoesNotContain("99", all);
        Assert.Equal(new CsvExportCounts(1, 1), result.Counts);
        Assert.Contains("Alex's =cable fly", all);   // the "=" is mid-text: no apostrophe
    }

    [Fact] public async Task Build_DefusesUserTypedNames()
    {
        var evil = Custom(_alex, "=1+1");
        var d = new DateOnly(2026, 11, 1);
        Workout(_alex, d, "@boss, \"hard\"");
        Set(_alex, d, evil, 1, SetKind.Working, 5, 10);

        var sets = Lines((await Service().BuildAsync(_alex, Today)).Files[0].Content);
        Assert.StartsWith("2026-11-01,\"'@boss, \"\"hard\"\"\",'=1+1,Chest,", sets[1]);
    }

    [Fact] public async Task Build_WithNothing_GivesHeadersOnly()
    {
        var result = await Service().BuildAsync(_alex, Today);
        Assert.Equal(new CsvExportCounts(0, 0), result.Counts);
        Assert.Single(Lines(result.Files[0].Content));
        Assert.Single(Lines(result.Files[1].Content));
    }

    // ----- the sheet

    private BackupSheetViewModel Sheet(FakePlatform? platform, int? userId = null) =>
        new(new BackupService(_db, "0.28.0"), new BackupHistory(_dir), new NoFiles(), userId ?? _alex, "iCloud", () => { },
            _ => Task.CompletedTask, Service(), platform);

    [Fact] public async Task Sheet_ShowsTheCounts_AndExportsBothFilesTogether()
    {
        var bench = ExerciseId("Bench Press");
        Workout(_alex, new DateOnly(2026, 11, 1));
        Workout(_alex, new DateOnly(2026, 11, 2));
        Set(_alex, new DateOnly(2026, 11, 1), bench, 1, SetKind.Working, 5, 50);
        Set(_bea, new DateOnly(2026, 11, 1), bench, 1, SetKind.Working, 5, 50);
        var platform = new FakePlatform { CanShareFiles = true };
        var vm = Sheet(platform);
        await vm.LoadExportCountsAsync();

        Assert.True(vm.ShowExport);
        Assert.Equal("1 set · 2 workouts", vm.ExportCountText);
        Assert.True(vm.ExportCsvCommand.CanExecute(null));
        Assert.Equal("Export CSV files", vm.ExportLabel);

        await vm.ExportCsvCommand.ExecuteAsync(null);
        var shared = Assert.Single(platform.SharedFiles);
        Assert.Equal(2, shared.Count);
        Assert.Matches(@"^GainStreak-sets-\d{4}-\d{2}-\d{2}\.csv$", shared[0].FileName);
        Assert.Null(vm.SaveError);
        Assert.False(vm.IsBusy);
        Assert.False(vm.IsExporting);
    }

    [Fact] public async Task Sheet_WithNothingToExport_DisablesTheButton()
    {
        var vm = Sheet(new FakePlatform { CanShareFiles = true });
        await vm.LoadExportCountsAsync();
        Assert.Equal("No workouts or sets to export yet.", vm.ExportCountText);
        Assert.False(vm.ExportCsvCommand.CanExecute(null));
    }

    [Fact] public async Task Sheet_AFailedShare_ShowsTheError()
    {
        Workout(_alex, new DateOnly(2026, 11, 1));
        var vm = Sheet(new FakePlatform { CanShareFiles = true, FailToShareFiles = true });
        await vm.LoadExportCountsAsync();
        await vm.ExportCsvCommand.ExecuteAsync(null);
        Assert.Equal("Could not export your data.", vm.SaveError);
        Assert.False(vm.IsBusy);
        Assert.True(vm.ExportCsvCommand.CanExecute(null));
    }

    [Fact] public void Sheet_HidesTheSection_WhereFilesCantBeShared()
    {
        Assert.False(Sheet(new FakePlatform { CanShareFiles = false }).ShowExport);
        Assert.False(Sheet(null).ShowExport);
    }

    private sealed class NoFiles : IBackupFiles
    {
        public Task<Stream?> CreateAsync(string suggestedName) => Task.FromResult<Stream?>(null);
        public Task<Stream?> OpenAsync() => Task.FromResult<Stream?>(null);
    }
}
