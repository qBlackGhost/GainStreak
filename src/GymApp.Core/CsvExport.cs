using System.Globalization;
using System.Text;

namespace GymApp.Core;

/// <summary>One set in sets.csv. <see cref="Workout"/> is the day's workout name, if any.</summary>
public sealed record CsvSetRow(DateOnly Date, string? Workout, string Exercise, string Muscle, SetKind Kind, int Set,
    double WeightKg, int Reps, int? Left, int? Right);

/// <summary>One workout day in workouts.csv: <see cref="Sets"/> counts every set of the day, <see cref="VolumeKg"/> only
/// working and drop sets (<see cref="WeeklyRecap.Volume"/>).</summary>
public sealed record CsvWorkoutRow(DateOnly Date, string? Name, int? Done, int? Planned, bool? Verified, int? CardioMinutes,
    bool CardioOnly, int Sets, double VolumeKg);

/// <summary>
/// The spreadsheet export (0.28.0, Backup and restore sheet): rows to CSV text. RFC 4180 (comma, CRLF, quotes doubled),
/// a point for decimals whatever the phone's language, UTF-8 with a byte order mark so Excel reads "Ș" and "×", and a
/// leading apostrophe on a text cell that starts with =, +, - or @ so a spreadsheet doesn't run it as a formula.
/// Weights are stored in kg: that column is always written, and imperial users get a lb column after it.
/// </summary>
public static class CsvExport
{
    /// <summary>"GainStreak-sets-2026-12-07.csv".</summary>
    public static string FileName(string kind, DateOnly today) =>
        $"GainStreak-{kind}-{today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.csv";

    /// <summary>One text cell: formula-defused, then quoted when it holds a comma, quote, CR or LF.</summary>
    public static string Text(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if (value[0] is '=' or '+' or '-' or '@') value = "'" + value;
        return value.IndexOfAny([',', '"', '\r', '\n']) < 0 ? value : "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    /// <summary>A kilogram figure: no thousands separator, up to 2 decimals.</summary>
    public static string Kg(double kg) => Math.Round(kg, 2).ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>The same weight in pounds: up to 1 decimal.</summary>
    public static string Lb(double kg) => Units.KgToLb(kg).ToString("0.#", CultureInfo.InvariantCulture);

    private static string Whole(int? n) => n?.ToString(CultureInfo.InvariantCulture) ?? "";
    private static string Day(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static string YesNo(bool? b) => b is null ? "" : b.Value ? "Yes" : "No";

    public static string KindName(SetKind kind) => kind switch
    {
        SetKind.Warmup => "Warm-up",
        SetKind.Drop => "Drop",
        _ => "Working",
    };

    /// <summary>sets.csv as text, header first, ordered as given.</summary>
    public static string SetsText(IEnumerable<CsvSetRow> rows, bool imperial)
    {
        var sb = new StringBuilder();
        var head = new List<string> { "Date", "Workout", "Exercise", "Muscle", "Kind", "Set", "Weight (kg)" };
        if (imperial) head.Add("Weight (lb)");
        head.AddRange(["Reps", "Left reps", "Right reps"]);
        Line(sb, head);
        foreach (var r in rows)
        {
            var cells = new List<string>
            {
                Day(r.Date), Text(r.Workout), Text(r.Exercise), Text(r.Muscle), KindName(r.Kind),
                r.Set.ToString(CultureInfo.InvariantCulture), Kg(r.WeightKg),
            };
            if (imperial) cells.Add(Lb(r.WeightKg));
            cells.AddRange([Whole(r.Reps), Whole(r.Left), Whole(r.Right)]);
            Line(sb, cells);
        }
        return sb.ToString();
    }

    /// <summary>workouts.csv as text, header first, ordered as given.</summary>
    public static string WorkoutsText(IEnumerable<CsvWorkoutRow> rows, bool imperial)
    {
        var sb = new StringBuilder();
        var head = new List<string>
        {
            "Date", "Workout", "Exercises done", "Exercises planned", "Verified at gym", "Cardio minutes", "Cardio only", "Sets", "Volume (kg)",
        };
        if (imperial) head.Add("Volume (lb)");
        Line(sb, head);
        foreach (var r in rows)
        {
            var cells = new List<string>
            {
                Day(r.Date), Text(r.Name), Whole(r.Done), Whole(r.Planned), YesNo(r.Verified), Whole(r.CardioMinutes),
                YesNo(r.CardioOnly), r.Sets.ToString(CultureInfo.InvariantCulture), Kg(r.VolumeKg),
            };
            if (imperial) cells.Add(Lb(r.VolumeKg));
            Line(sb, cells);
        }
        return sb.ToString();
    }

    /// <summary>The file's bytes: UTF-8 with a byte order mark.</summary>
    public static byte[] Encode(string text) => [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text)];

    private static void Line(StringBuilder sb, List<string> cells) => sb.Append(string.Join(',', cells)).Append("\r\n");
}
