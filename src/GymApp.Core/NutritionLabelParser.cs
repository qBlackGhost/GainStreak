using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace GymApp.Core;

/// <summary>The four numbers of one label column.</summary>
public record LabelValues(double? Kcal, double? Protein, double? Carbs, double? Fat)
{
    public bool IsEmpty => Kcal is null && Protein is null && Carbs is null && Fat is null;
}

/// <summary>What <see cref="NutritionLabelParser"/> read from a nutrition table. Values are only a suggestion: the user
/// confirms every number before it is saved (text recognition makes mistakes).</summary>
/// <param name="Per100">Per 100 g (100 ml for a liquid), as printed or converted from the serving column.</param>
/// <param name="PerServing">The serving column as printed, when the label has one.</param>
/// <param name="ServingGrams">Grams (or ml) of one serving, when the label says so.</param>
/// <param name="IsLiquid">The label is per 100 ml.</param>
/// <param name="EnergyFromKj">At least one kcal value was converted from kJ (the label showed no kcal).</param>
/// <param name="Per100Converted">Per 100 was calculated from the serving column and its weight, not read.</param>
/// <param name="Notes">Plain sentences for the user: what was assumed, converted or missing.</param>
public record LabelScan(LabelValues Per100, LabelValues? PerServing, double? ServingGrams, bool IsLiquid, bool EnergyFromKj,
    bool Per100Converted, IReadOnlyList<string> Notes)
{
    public bool FoundAnything => !Per100.IsEmpty || PerServing is { IsEmpty: false };
}

/// <summary>
/// Reads the text of a nutrition table (from on-device text recognition) in Romanian or English: energy (kcal and kJ, never
/// mixed up), protein, carbohydrates and fat, per 100 g / 100 ml and per serving. Pure text in, numbers out; no camera code.
/// Sub-lines (saturates, sugars, fibre, salt) are ignored. Anything it cannot read is left null, never guessed.
/// </summary>
public static class NutritionLabelParser
{
    public const string NoPer100 = "No per 100 g values were found on this label. Enter them by hand.";

    private enum Nutrient { Energy, Protein, Carbs, Fat }

    private static readonly (Nutrient Kind, string[] Words)[] Labels =
    [
        (Nutrient.Energy, ["valoare energetica", "valoarea energetica", "energetica", "energie", "energy", "calories", "calorii"]),
        (Nutrient.Protein, ["proteine", "proteina", "protein", "proteins"]),
        (Nutrient.Carbs, ["glucide", "glucid", "carbohidrati", "carbohidrat", "carbohydrate", "carbohydrates", "carbs", "hidrati de carbon"]),
        (Nutrient.Fat, ["grasimi", "grasime", "lipide", "fat", "fats", "total fat"]),
    ];

    /// <summary>Words that start a sub-nutrient on the same line as a main one ("Glucide 56 g din care zaharuri 12 g").</summary>
    private static readonly string[] SubMarkers =
        ["din care", "dintre care", "of which", "which", "saturat", "zahar", "sugar", "fibre", "fiber", "fibra", "sare", "salt", "sodiu", "sodium",
         "mono", "poli", "trans", "colesterol", "cholesterol", "acizi", "polioli", "amidon", "starch"];

    private static readonly Regex Token = new(@"(?<lt><\s*)?(?<n>\d+(?:\.\d+)?)\s*(?<u>kj|kcal|mg|mcg|g|ml|%)?(?![a-z])", RegexOptions.Compiled);
    private static readonly Regex Per100Header = new(@"(?:\b100\s*(g|ml)\b|\b100(g|ml)\b)", RegexOptions.Compiled);
    private static readonly Regex ServingGramsPattern = new(
        @"(?:portie|portion|porcie|serving|portii|servings|per|la|pro)[ ]*(?:size|de)?[ ]*[:=(\-]*[ ]*(?:\d+(?:\.\d+)?[ ]*(?:bar|x|bucat\w*|piece\w*|cup|cana|felie|slice|scoop|biscuit\w*|baton\w*)[ ]*)?[(=\-:]*[ ]*(?<n>\d+(?:\.\d+)?)[ ]*(?<u>g|ml)\b",
        RegexOptions.Compiled);
    private static readonly Regex ServingWord = new(@"portie|portion|porcie|serving|portii", RegexOptions.Compiled);

    public static LabelScan Parse(string? text)
    {
        var notes = new List<string>();
        if (string.IsNullOrWhiteSpace(text))
            return new LabelScan(new(null, null, null, null), null, null, false, false, false, [NoPer100]);

        var flat = Normalise(text);
        var lines = flat.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var isLiquid = Regex.IsMatch(flat, @"\b100\s*ml\b") && !Regex.IsMatch(flat, @"\b100\s*g\b");
        var has100 = Per100Header.IsMatch(flat);
        var servingGrams = FindServingGrams(flat);
        var hasServingHeader = ServingWord.IsMatch(flat) || servingGrams is not null;
        if (servingGrams is { } sg && FoodRules.CheckServing(sg) is not null) servingGrams = null;

        // Which column comes first: the one named first in the header (the EU order is per 100 g, then per serving)
        var servingFirst = false;
        if (has100 && hasServingHeader)
        {
            var i100 = Per100Header.Match(flat).Index;
            var iServ = ServingWord.Match(flat) is { Success: true } m ? m.Index : int.MaxValue;
            var iNum = ServingGramsPattern.Match(flat) is { Success: true } sm && !IsHundred(sm.Groups["n"].Value) ? sm.Index : int.MaxValue;
            servingFirst = Math.Min(iServ, iNum) < i100;
        }
        var onlyServing = !has100 && hasServingHeader;

        var kcal = new double?[2];   // [per 100, per serving]
        var kj = new double?[2];
        var protein = new double?[2];
        var carbs = new double?[2];
        var fat = new double?[2];

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var found = FindLabel(line);
            if (found is null) continue;
            var (kind, after) = found.Value;

            var tokens = TokensOf(CutAtSubMarker(after, out var cutEarly), kind);
            if (tokens.Count == 0 && cutEarly) continue;   // a sub-line such as "Grasimi saturate"
            // The numbers can sit on the next line when the table was read column by column
            var look = i + 1;
            while (tokens.Count == 0 && look < lines.Length && look <= i + 2 && IsValuesOnly(lines[look]))
                tokens = TokensOf(lines[look++], kind);
            if (tokens.Count == 0) continue;

            if (kind == Nutrient.Energy)
            {
                var kc = tokens.Where(t => t.Unit == "kcal").Select(t => t.Value).ToList();
                var kjs = tokens.Where(t => t.Unit == "kj").Select(t => t.Value).ToList();
                // kJ and kcal describe the same energy: where both are printed they must agree (kcal ≈ kJ ÷ 4.184), otherwise the
                // kcal is a misread or from another row and the kJ is trusted
                if (kc.Count > 0 && kjs.Count > 0)
                    kc = kjs.Select(j => kc.FirstOrDefault(c => Math.Abs(c - j / FoodRules.KjPerKcal) <= 0.12 * (j / FoodRules.KjPerKcal) + 3)).Where(c => c > 0).ToList() is { Count: > 0 } agreed && agreed.Count == kjs.Count ? agreed : [];
                Assign(kcal, kc, servingFirst, onlyServing);
                Assign(kj, kjs, servingFirst, onlyServing);
            }
            else
            {
                var target = kind switch { Nutrient.Protein => protein, Nutrient.Carbs => carbs, _ => fat };
                Assign(target, tokens.Select(t => t.Value).ToList(), servingFirst, onlyServing);
            }
        }

        var fromKj = false;
        for (var c = 0; c < 2; c++)
            if (kcal[c] is null && kj[c] is { } k)
            {
                kcal[c] = Math.Round(FoodRules.KjToKcal(k), MidpointRounding.AwayFromZero);
                fromKj = true;
            }
        if (fromKj) notes.Add("The label showed energy in kJ only, so the calories are converted (kJ ÷ 4.184). Check them.");

        var per100 = new LabelValues(kcal[0], protein[0], carbs[0], fat[0]);
        var perServing = new LabelValues(kcal[1], protein[1], carbs[1], fat[1]);
        var converted = false;

        if (per100.IsEmpty && !perServing.IsEmpty)
        {
            if (servingGrams is { } g)
            {
                per100 = new LabelValues(Conv(perServing.Kcal, g), Conv(perServing.Protein, g), Conv(perServing.Carbs, g), Conv(perServing.Fat, g));
                converted = true;
                notes.Add($"The label only gave values per serving ({Fmt(g)} {(isLiquid ? "ml" : "g")}), so the per 100 values are calculated. Check them.");
            }
            else
                notes.Add("The label only gave values per serving and its weight was not found. Enter the serving weight to get per 100 g.");
        }
        else if (per100.IsEmpty)
            notes.Add(NoPer100);

        if (!per100.IsEmpty)
        {
            var missing = new List<string>();
            if (per100.Kcal is null) missing.Add("calories");
            if (per100.Protein is null) missing.Add("protein");
            if (per100.Carbs is null) missing.Add("carbs");
            if (per100.Fat is null) missing.Add("fat");
            if (missing.Count > 0) notes.Add($"Not found: {string.Join(", ", missing)}. Fill them in.");
            if (!has100 && !converted && !onlyServing) notes.Add("The label did not say per 100 g; the first column was taken as per 100 g.");

            if (per100.Kcal is { } k && per100.Protein is { } p && per100.Carbs is { } cb && per100.Fat is { } f)
            {
                var fromMacros = FoodRules.KcalFromMacros(p, cb, f);
                if (fromMacros > 0 && Math.Abs(fromMacros - k) > Math.Max(40, 0.25 * fromMacros))
                    notes.Add($"The calories ({Fmt(k)}) do not match the protein, carbs and fat (about {fromMacros} kcal). One of them may be misread.");
            }
        }

        return new LabelScan(per100, perServing.IsEmpty ? null : perServing, servingGrams, isLiquid, fromKj, converted, notes);
    }

    // ------------------------------------------------------------ helpers

    private static double? Conv(double? perServing, double grams) =>
        perServing is null ? null : Math.Round(FoodRules.To100(perServing.Value, grams), 1, MidpointRounding.AwayFromZero);

    private static string Fmt(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    private static bool IsHundred(string n) => double.TryParse(n, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && Math.Abs(v - 100) < 0.01;

    private static double? FindServingGrams(string flat)
    {
        foreach (Match m in ServingGramsPattern.Matches(flat))
        {
            if (IsHundred(m.Groups["n"].Value)) continue;
            // "per 30 g" and "portie 30 g" count; "la 100 g" is skipped above; a stray "per 5 g" in other text is unlikely on a table
            if (double.TryParse(m.Groups["n"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) return v;
        }
        return null;
    }

    private static void Assign(double?[] slot, List<double> values, bool servingFirst, bool onlyServing)
    {
        if (values.Count == 0) return;
        if (values.Count == 1)
        {
            var idx = onlyServing ? 1 : servingFirst ? 1 : 0;
            slot[idx] ??= values[0];
            return;
        }
        var first = servingFirst ? 1 : 0;
        slot[first] ??= values[0];
        slot[1 - first] ??= values[1];
    }

    private record Tok(double Value, string? Unit);

    private static List<Tok> TokensOf(string text, Nutrient kind)
    {
        var list = new List<Tok>();
        foreach (Match m in Token.Matches(text))
        {
            var unit = m.Groups["u"].Success ? m.Groups["u"].Value : null;
            if (unit is "%" or "mg" or "mcg") continue;
            if (!double.TryParse(m.Groups["n"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) continue;
            if (m.Groups["lt"].Success) v = 0;   // "<0.5 g": less than the smallest figure, taken as 0
            if (kind == Nutrient.Energy) { if (unit is "kj" or "kcal") list.Add(new Tok(v, unit)); }
            else if (unit is null or "g" or "ml") list.Add(new Tok(v, unit));
        }
        return list;
    }

    /// <summary>True for a line that only has numbers and units (the value row of a table read column by column).</summary>
    private static bool IsValuesOnly(string line) =>
        Regex.IsMatch(line, @"\d") && !Regex.IsMatch(Regex.Replace(line, @"kj|kcal|mg|ml|g|<", ""), @"[a-z]");

    /// <summary>The text before the first sub-nutrient marker; <paramref name="cutEarly"/> when the marker came first.</summary>
    private static string CutAtSubMarker(string text, out bool cutEarly)
    {
        cutEarly = false;
        var at = -1;
        foreach (var marker in SubMarkers)
        {
            var i = text.IndexOf(marker, StringComparison.Ordinal);
            if (i >= 0 && (at < 0 || i < at)) at = i;
        }
        if (at < 0) return text;
        var head = text[..at];
        cutEarly = !Regex.IsMatch(head, @"\d");
        return head;
    }

    private static (Nutrient Kind, string After)? FindLabel(string line)
    {
        (Nutrient Kind, int Index, int Length)? best = null;
        foreach (var (kind, words) in Labels)
            foreach (var w in words)
            {
                var m = Regex.Match(line, $@"(?<![a-z]){Regex.Escape(w)}(?![a-z])");
                if (!m.Success) continue;
                if (best is null || m.Index < best.Value.Index || (m.Index == best.Value.Index && w.Length > best.Value.Length))
                    best = (kind, m.Index, w.Length);
            }
        if (best is not { } b) return null;
        var before = line[..b.Index];
        if (Regex.IsMatch(before, @"(din care|dintre care|of which|saturat|acizi|mono|poli)")) return null;   // a sub-line
        return (b.Kind, line[(b.Index + b.Length)..]);
    }

    /// <summary>Lower case, no diacritics, '.' as the decimal point, '\n' between lines.</summary>
    internal static string Normalise(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var ch in text.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch);
        var s = sb.ToString().ToLowerInvariant().Replace("\r", "\n").Replace('\u00a0', ' ').Replace('\t', ' ')
            .Replace("ß", "ss").Replace("ț", "t").Replace("ș", "s");
        s = Regex.Replace(s, @"(?<=\d),(?=\d)", ".");                        // 8,5 -> 8.5
        s = Regex.Replace(s, @"(?<=\d)[ .](?=\d{3}\s*(?:kj|kcal))", "");      // 1 590 kJ, 1.590 kJ -> 1590 kJ
        s = Regex.Replace(s, @"k\s*j\b", "kj");                               // "k J"
        s = Regex.Replace(s, @"kca[l1i]\b", "kcal");                          // common recognition slips: kca1, kcai
        s = Regex.Replace(s, @"(?<=\d)[ ]*\n[ ]*(?=(?:kj|kcal|g|ml)\b)", " ");           // "380" and "kcal" on the next line
        s = Regex.Replace(s, @"[ ]{2,}", " ");
        return s;
    }
}
