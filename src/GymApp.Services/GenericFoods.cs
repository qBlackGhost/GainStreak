using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using GymApp.Core;

namespace GymApp.Services;

/// <summary>
/// The hand-made generic Romanian foods (0.29.0): <c>Resources/foods_ro.csv</c>, bundled with the app, searched before
/// Open Food Facts. Nothing in it comes from USDA or Open Food Facts. A food is copied into the user's own table the
/// first time it is logged (<see cref="FoodSource.Generic"/>, key = the CSV id), so a later change to the file never
/// changes what was logged. Search ignores case and diacritics, matches the name and its aliases word by word.
/// </summary>
public static class GenericFoods
{
    public const string ResourceName = "GymApp.Services.foods_ro.csv";
    public const int MaxResults = 20;

    /// <summary>One CSV line. <see cref="Words"/>, <see cref="Aliases"/> and <see cref="Folded"/> are the folded search forms.</summary>
    public sealed record Entry(int Order, FoodInfo Info, string Folded, IReadOnlyList<string> Aliases);

    private static readonly Lazy<IReadOnlyList<Entry>> _all = new(() => Parse(ReadResource()));

    public static IReadOnlyList<Entry> All => _all.Value;

    /// <summary>Search text without case, diacritics and punctuation, words separated by one space.</summary>
    public static string Fold(string? text)
    {
        var sb = new StringBuilder();
        foreach (var c in (text ?? "").Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsLetterOrDigit(c) || c == '%' ? char.ToLowerInvariant(c) : ' ');
        }
        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    public static IReadOnlyList<FoodInfo> Search(string? text, int max = MaxResults) => Search(text, All, max);

    /// <summary>Every typed word must start a word of the name or of an alias. Best first: the name is the text, an alias
    /// is it, the name starts with it, an alias starts with it, then the rest; then the file order.</summary>
    public static IReadOnlyList<FoodInfo> Search(string? text, IReadOnlyList<Entry> entries, int max = MaxResults)
    {
        var typed = Fold(text);
        if (typed.Length == 0) return [];
        var words = typed.Split(' ');
        var scored = new List<(int Score, Entry E)>();
        foreach (var e in entries)
        {
            var nameWords = e.Folded.Split(' ');
            var nameOk = words.All(w => nameWords.Any(n => n.StartsWith(w, StringComparison.Ordinal)));
            var aliasOk = e.Aliases.Any(a => { var aw = a.Split(' '); return words.All(w => aw.Any(n => n.StartsWith(w, StringComparison.Ordinal))); });
            if (!nameOk && !aliasOk) continue;
            int score;
            if (e.Folded == typed) score = 0;
            else if (e.Aliases.Contains(typed)) score = 1;
            else if (e.Folded.StartsWith(typed, StringComparison.Ordinal)) score = 2;
            else if (e.Aliases.Any(a => a.StartsWith(typed, StringComparison.Ordinal))) score = 3;
            else if (nameOk && nameWords[0].StartsWith(words[0], StringComparison.Ordinal)) score = 4;
            else score = nameOk ? 5 : 6;
            scored.Add((score, e));
        }
        return scored.OrderBy(x => x.Score).ThenBy(x => x.E.Order).Take(max).Select(x => x.E.Info).ToList();
    }

    /// <summary>The file: a header line, then <c>id,name,aliases,kcal,protein,carbs,fat,serving,serving_g,liquid</c>. Lines
    /// starting with "#" are comments. Lines that don't parse are skipped (a test fails on them).</summary>
    public static IReadOnlyList<Entry> Parse(string text)
    {
        var list = new List<Entry>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim('\r', ' ', '\uFEFF');
            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith("id,", StringComparison.Ordinal)) continue;
            var c = line.Split(',');
            if (c.Length != 10) continue;
            if (!Num(c[3], out var kcal) || !Num(c[4], out var p) || !Num(c[5], out var carbs) || !Num(c[6], out var fat) || !Num(c[8], out var grams)) continue;
            var id = c[0].Trim();
            var name = c[1].Trim();
            if (id.Length == 0 || name.Length == 0) continue;
            var aliases = c[2].Split('|').Select(Fold).Where(a => a.Length > 0).Distinct().ToList();
            var info = new FoodInfo(null, FoodSource.Generic, id, name, null, c[9].Trim() == "1", kcal, p, carbs, fat,
                c[7].Trim(), grams,
                Problem: FoodRules.CheckPer100(kcal, p, carbs, fat) ?? FoodRules.CheckServing(grams));
            list.Add(new Entry(list.Count, info, Fold(name), aliases));
        }
        return list;
    }

    private static bool Num(string s, out double v) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);

    private static string ReadResource()
    {
        using var stream = typeof(GenericFoods).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null) return "";
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
