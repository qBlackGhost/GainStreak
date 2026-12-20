using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GymApp.Core;

namespace GymApp.Services;

/// <summary>
/// The bundled Open Food Facts starter list (0.29.0): about 12.7k packaged foods sold in Romania, in
/// <c>Resources/foods_off.tsv</c>, built by <c>tools/food-data/build_ro_foods.py</c>. Searched offline after the user's own
/// foods and the generic list, and by barcode. They are <see cref="FoodSource.OpenFoodFacts"/> foods keyed by barcode, the
/// same as the online ones, so the two de-duplicate by (source, key) and logging copies them like any other.
/// REMOVABLE: delete this file, <c>Resources/foods_off.tsv</c>, its csproj line, its two calls in <see cref="FoodService"/>
/// and its tests (the list is in docs/FUTURE_29_FOOD_DATA.md). Data (c) Open Food Facts contributors, ODbL 1.0.
/// </summary>
public static class OffStarterFoods
{
    public const string ResourceName = "GymApp.Services.foods_off.tsv";
    public const int MaxResults = 20;

    /// <summary>Switch for the whole list: false and search and barcode lookup behave as before it existed.</summary>
    public static bool Enabled { get; set; } = true;

    public sealed record Entry(int Order, FoodInfo Info, string Folded, string[] NameWords, string[] BrandWords);

    private static readonly Lazy<IReadOnlyList<Entry>> _all = new(() => Parse(ReadResource()));
    private static readonly Lazy<Dictionary<string, Entry>> _byBarcode =
        new(() => _all.Value.GroupBy(e => e.Info.SourceKey!).ToDictionary(g => g.Key, g => g.First()));

    public static IReadOnlyList<Entry> All => _all.Value;

    /// <summary>The bundled product with this barcode, or null (also when the list is off).</summary>
    public static FoodInfo? Find(string? barcode) =>
        Enabled && barcode is { Length: > 0 } && _byBarcode.Value.TryGetValue(barcode.Trim(), out var e) ? e.Info : null;

    public static IReadOnlyList<FoodInfo> Search(string? text, int max = MaxResults) => Enabled ? Search(text, All, max) : [];

    /// <summary>Every typed word must start a word of the name or the brand. Best first: the name is the text, starts with
    /// it, its first word starts with the first typed word, all words are in the name (brand only after), then shorter
    /// names, then the file order (A to Z).</summary>
    public static IReadOnlyList<FoodInfo> Search(string? text, IReadOnlyList<Entry> entries, int max = MaxResults)
    {
        var typed = GenericFoods.Fold(text);
        if (typed.Length == 0) return [];
        var words = typed.Split(' ');
        var scored = new List<(int Score, Entry E)>();
        foreach (var e in entries)
        {
            var inName = true;
            var ok = true;
            foreach (var w in words)
            {
                if (e.NameWords.Any(n => n.StartsWith(w, StringComparison.Ordinal))) continue;
                if (e.BrandWords.Any(b => b.StartsWith(w, StringComparison.Ordinal))) { inName = false; continue; }
                ok = false;
                break;
            }
            if (!ok) continue;
            int score;
            if (e.Folded == typed) score = 0;
            else if (e.Folded.StartsWith(typed, StringComparison.Ordinal)) score = 1;
            else if (inName && e.NameWords[0].StartsWith(words[0], StringComparison.Ordinal)) score = 2;
            else score = inName ? 3 : 4;
            scored.Add((score, e));
        }
        return scored.OrderBy(x => x.Score).ThenBy(x => x.E.Folded.Length).ThenBy(x => x.E.Order)
            .Take(max).Select(x => x.E.Info).ToList();
    }

    /// <summary>The file: lines starting with "#" are comments, then tab separated
    /// <c>barcode, name, brand, kcal, protein, carbs, fat, serving_g, serving_text, liquid</c>. Lines that don't parse are skipped.</summary>
    public static IReadOnlyList<Entry> Parse(string text)
    {
        var list = new List<Entry>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length == 0 || line[0] == '#') continue;
            var c = line.Split('\t');
            if (c.Length != 10 || !OpenFoodFactsClient.IsBarcode(c[0])) continue;
            if (!Num(c[3], out var kcal) || !Num(c[4], out var p) || !Num(c[5], out var carbs) || !Num(c[6], out var fat)) continue;
            var name = c[1].Trim();
            if (name.Length == 0) continue;
            var brand = c[2].Trim() is { Length: > 0 } b ? b : null;
            double? grams = Num(c[7], out var g) && g > 0 && FoodRules.CheckServing(g) is null ? g : null;
            var serving = c[8].Trim();
            var servingName = grams is null ? null : serving.Length > 0 && serving.Any(char.IsLetter) ? serving : "1 serving";
            var info = new FoodInfo(null, FoodSource.OpenFoodFacts, c[0], name, brand, c[9].Trim() == "1", kcal, p, carbs, fat,
                servingName, grams, Problem: FoodRules.CheckPer100(kcal, p, carbs, fat) ?? FoodRules.CheckHasMacros(kcal, p, carbs, fat));
            var folded = GenericFoods.Fold(name);
            if (folded.Length == 0) continue;
            list.Add(new Entry(list.Count, info, folded, folded.Split(' '), GenericFoods.Fold(brand).Split(' ', StringSplitOptions.RemoveEmptyEntries)));
        }
        return list;
    }

    private static bool Num(string s, out double v) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);

    private static string ReadResource()
    {
        using var stream = typeof(OffStarterFoods).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null) return "";
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
