using System.Globalization;

namespace GymApp.Core;

/// <summary>Conversions for display. The database always holds kg and cm.</summary>
public static class Units
{
    public const double KgPerLb = 0.45359237;
    public const double CmPerInch = 2.54;

    public static double KgToLb(double kg) => kg / KgPerLb;
    public static double LbToKg(double lb) => lb * KgPerLb;

    /// <summary>Food amounts (Phase 26): imperial users may enter ounces; entries still store grams (or ml).</summary>
    public const double GramsPerOz = 28.349523125;
    public const double MlPerFlOz = 29.5735295625;

    public static double OzToGrams(double oz) => oz * GramsPerOz;
    public static double GramsToOz(double grams) => grams / GramsPerOz;
    public static double FlOzToMl(double flOz) => flOz * MlPerFlOz;
    public static double MlToFlOz(double ml) => ml / MlPerFlOz;

    public static double FeetInchesToCm(int feet, double inches) => (feet * 12 + inches) * CmPerInch;

    /// <summary>Rounded to whole inches, so 5 ft 11.6 in shows as 6 ft 0 in rather than 5 ft 12 in.</summary>
    public static (int Feet, int Inches) CmToFeetInches(double cm)
    {
        var totalInches = (int)Math.Round(cm / CmPerInch, MidpointRounding.AwayFromZero);
        return (totalInches / 12, totalInches % 12);
    }

    public static string FormatWeight(double kg, UnitSystem units) =>
        units == UnitSystem.Metric
            ? $"{NumberParsing.FormatKg(Math.Round(kg, 1))} kg"
            : $"{KgToLb(kg).ToString("0.#", CultureInfo.InvariantCulture)} lb";

    public static string FormatHeight(double cm, UnitSystem units)
    {
        if (units == UnitSystem.Metric) return $"{Math.Round(cm).ToString("0", CultureInfo.InvariantCulture)} cm";
        var (ft, inch) = CmToFeetInches(cm);
        return $"{ft} ft {inch} in";
    }

    /// <summary>The number shown in a weight input box, in the user's unit.</summary>
    public static string WeightInputText(double kg, UnitSystem units) =>
        units == UnitSystem.Metric
            ? NumberParsing.FormatKg(Math.Round(kg, 1))
            : KgToLb(kg).ToString("0.#", CultureInfo.InvariantCulture);

    // ===== Lifting weights (0.28.0, backlog 11): the workout screens show and take the user's unit; storage stays kg =====

    /// <summary>"kg" or "lb".</summary>
    public static string WeightUnit(UnitSystem units) => units == UnitSystem.Metric ? "kg" : "lb";

    /// <summary>A lifted weight as a number in the user's unit: metric keeps up to two decimals (81.25), imperial one (132.3),
    /// so what was typed reads back unchanged.</summary>
    public static string LiftNumber(double kg, UnitSystem units) =>
        units == UnitSystem.Metric
            ? NumberParsing.FormatKg(kg)
            : Math.Round(KgToLb(kg), 1, MidpointRounding.AwayFromZero).ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>"60 kg" or "132.3 lb".</summary>
    public static string LiftText(double kg, UnitSystem units) => $"{LiftNumber(kg, units)} {WeightUnit(units)}";

    /// <summary>A weight typed in the user's unit, as kg (two decimals, so a lb value reads back unchanged).</summary>
    public static bool TryParseLift(string? text, UnitSystem units, out double kg)
    {
        if (!NumberParsing.TryParseKg(text, out var v)) { kg = 0; return false; }
        kg = units == UnitSystem.Metric ? v : Math.Round(LbToKg(v), 2);
        return true;
    }

    /// <summary>A stored bar in the user's unit. A round kg bar (20, 15, 10) shows as the nearest 2.5 lb (45, 32.5, 22.5)
    /// instead of 44.1; a bar typed in lb is never a round kg value, so it reads back as typed.</summary>
    public static string BarNumber(double kg, UnitSystem units)
    {
        if (units == UnitSystem.Metric || Math.Abs(kg * 2 - Math.Round(kg * 2)) > 1e-9) return LiftNumber(kg, units);
        return (Math.Round(KgToLb(kg) / 2.5, MidpointRounding.AwayFromZero) * 2.5).ToString("0.#", CultureInfo.InvariantCulture);
    }

    /// <summary>A message that names weights in kg ("Weight must be 0 to 1000 kg."), in the user's unit.</summary>
    public static string? AsUnit(string? message, UnitSystem units) =>
        message is null || units == UnitSystem.Metric ? message
            : System.Text.RegularExpressions.Regex.Replace(message, @"(\d+(?:\.\d+)?) kg\b",
                m => $"{Math.Round(KgToLb(double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)), MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture)} lb");

    /// <summary>A heavier-than-a-set total, whole: "26,680 kg" or "58,820 lb".</summary>
    public static string LiftVolume(double kg, UnitSystem units) =>
        $"{Math.Round(units == UnitSystem.Metric ? kg : KgToLb(kg), MidpointRounding.AwayFromZero).ToString("N0", CultureInfo.InvariantCulture)} {WeightUnit(units)}";

    /// <summary>A positive decimal, with a point or a comma (same rules as weights).</summary>
    public static bool TryParseNumber(string? text, out double value) =>
        NumberParsing.TryParseKg(text, out value);

    /// <summary>A whole number, e.g. kcal. Same rules as <see cref="NumberParsing.TryParseWhole"/>.</summary>
    public static bool TryParseWholeNumber(string? text, out int value) => NumberParsing.TryParseWhole(text, out value);
}
