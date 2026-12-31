using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using GymApp.Core;

namespace GymApp.Services;

/// <summary>
/// The bundled Open Food Facts starter list (0.29.0): about 12.7k packaged foods sold in Romania, in
/// <c>Resources/foods_off.tsv</c>, built by <c>tools/food-data/build_ro_foods.py</c>. Searched offline after the user's own
/// foods and the generic list, and by barcode. They are <see cref="FoodSource.OpenFoodFacts"/> foods keyed by barcode, the
/// same as the online ones, so the two de-duplicate by (source, key) and logging copies them like any other.
/// REMOVABLE: delete this file, <c>Resources/foods_off.tsv</c>, its csproj line, its calls in <see cref="FoodService"/>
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

    /// <summary>Loads the list off the UI thread, so the first search doesn't wait for it.</summary>
    public static Task WarmAsync() => Enabled ? Task.Run(() => _all.Value.Count) : Task.CompletedTask;

    // Below this many matches, joined words and typos are looked for too
    private const int FewResults = 10;
    private const int MinJoinedLength = 5;
    private const int MinTypoLength = 5;

    private enum Loose { Exact, Joined, Typo, MissingWord }

    /// <summary>Every typed word must start a word of the name or the brand. Best first: the name is the text, starts with
    /// it, its first word starts with the first typed word, all words are in the name (brand only after), then shorter
    /// names, then the file order (A to Z). "7days" and "7 days" are the same.
    /// With few matches, looser ones follow, never before the exact ones: words written together or apart ("cocacola"),
    /// then one wrong, missing, extra or swapped letter in a word of five letters or more ("ciocolta"). When there is still
    /// nothing for three or more typed words, one that isn't a number may be missing ("7days oreo croissant" finds "7 Days OREO").
    /// Near-identical products are listed once.</summary>
    public static IReadOnlyList<FoodInfo> Search(string? text, IReadOnlyList<Entry> entries, int max = MaxResults)
    {
        var plain = GenericFoods.Fold(text);
        if (plain.Length == 0) return [];
        var typed = SplitNumbers(plain);
        var words = typed.Split(' ');
        var found = new List<Entry>();
        var seen = new HashSet<Entry>(ReferenceEqualityComparer.Instance);

        void Add(Loose how)
        {
            foreach (var e in Match(typed, words, entries, how))
            {
                if (found.Count >= max) return;
                if (seen.Add(e) && !found.Any(f => SameProduct(f, e))) found.Add(e);
            }
        }

        Add(Loose.Exact);
        if (found.Count < FewResults && typed.Length >= MinJoinedLength) Add(Loose.Joined);
        if (found.Count < FewResults && words.Any(CanHaveTypo)) Add(Loose.Typo);
        if (found.Count == 0 && plain.Split(' ').Length >= 3) Add(Loose.MissingWord);
        return found.Select(e => e.Info).ToList();
    }

    private static IEnumerable<Entry> Match(string typed, string[] words, IReadOnlyList<Entry> entries, Loose how)
    {
        var compact = how == Loose.Joined ? typed.Replace(" ", "") : "";
        var scored = new List<(int Score, Entry E)>();
        foreach (var e in entries)
        {
            var inName = true;
            var ok = true;
            var spare = how == Loose.MissingWord;
            foreach (var w in words)
            {
                if (Has(e.NameWords, w, how)) continue;
                if (Has(e.BrandWords, w, how)) { inName = false; continue; }
                if (spare && !char.IsDigit(w[0])) { spare = false; continue; }
                ok = false;
                break;
            }
            // "coca cola" typed for a product written "Cocacola"
            if (!ok && how == Loose.Joined && compact.Length >= MinJoinedLength) ok = inName = HasJoined(e.NameWords, compact);
            if (!ok) continue;
            int score;
            if (e.Folded == typed) score = 0;
            else if (e.Folded.StartsWith(typed, StringComparison.Ordinal)) score = 1;
            else if (inName && e.NameWords[0].StartsWith(words[0], StringComparison.Ordinal)) score = 2;
            else score = inName ? 3 : 4;
            scored.Add((score, e));
        }
        return scored.OrderBy(x => x.Score).ThenBy(x => x.E.Folded.Length).ThenBy(x => x.E.Order).Select(x => x.E);
    }

    private static bool Has(string[] words, string w, Loose how)
    {
        foreach (var n in words) if (n.StartsWith(w, StringComparison.Ordinal)) return true;
        if (how == Loose.Joined) return w.Length >= MinJoinedLength && HasJoined(words, w);
        if (how == Loose.Typo && CanHaveTypo(w))
            foreach (var n in words) if (StartsWithTypo(n, w)) return true;
        return false;
    }

    /// <summary>Whether the words written together, from the start of one of them, start with <paramref name="w"/>.</summary>
    private static bool HasJoined(string[] words, string w)
    {
        for (var start = 0; start < words.Length; start++)
        {
            var at = 0;
            for (var i = start; i < words.Length && at < w.Length; i++)
            {
                var n = Math.Min(words[i].Length, w.Length - at);
                if (string.CompareOrdinal(words[i], 0, w, at, n) != 0) break;
                at += n;
            }
            if (at == w.Length) return true;
        }
        return false;
    }

    private static bool CanHaveTypo(string w) => w.Length >= MinTypoLength && char.IsLetter(w[0]);

    /// <summary>Whether <paramref name="word"/> starts with <paramref name="typed"/> but for one wrong, missing, extra or
    /// swapped letter. The first letter must be right: it keeps odd matches out.</summary>
    private static bool StartsWithTypo(string word, string typed)
    {
        if (word.Length < typed.Length - 1 || word[0] != typed[0]) return false;
        var i = 1;
        while (i < typed.Length && i < word.Length && word[i] == typed[i]) i++;
        if (i >= typed.Length - 1 && word.Length >= typed.Length - 1) return true;   // only the last letter differs
        return Rest(word, i + 1, typed, i + 1)                                       // wrong
            || Rest(word, i + 1, typed, i)                                           // missing
            || Rest(word, i, typed, i + 1)                                           // extra
            || (i + 1 < word.Length && word[i] == typed[i + 1] && word[i + 1] == typed[i] && Rest(word, i + 2, typed, i + 2));   // swapped
    }

    private static bool Rest(string word, int from, string typed, int typedFrom)
    {
        var length = typed.Length - typedFrom;
        return from + length <= word.Length && string.CompareOrdinal(word, from, typed, typedFrom, length) == 0;
    }

    /// <summary>The same product entered more than once: same name, brands written differently ("Coca-Cola", "The Coca Cola
    /// Company") and practically the same numbers. Only for the list: a barcode still finds each one.</summary>
    private static bool SameProduct(Entry a, Entry b) =>
        a.Folded == b.Folded && a.Info.IsLiquid == b.Info.IsLiquid && SameBrand(a.BrandWords, b.BrandWords)
        && Math.Abs(a.Info.KcalPer100 - b.Info.KcalPer100) <= Math.Max(2, 0.02 * a.Info.KcalPer100)
        && Near(a.Info.ProteinPer100, b.Info.ProteinPer100) && Near(a.Info.CarbsPer100, b.Info.CarbsPer100) && Near(a.Info.FatPer100, b.Info.FatPer100);

    private static bool SameBrand(string[] a, string[] b)
    {
        if (a.Length == 0 || b.Length == 0) return a.Length == b.Length;
        return HasJoined(a, string.Concat(b)) || HasJoined(b, string.Concat(a));
    }

    private static bool Near(double? a, double? b) => a is { } x && b is { } y ? Math.Abs(x - y) <= 0.5 : a is null && b is null;

    /// <summary>A space between a digit and a letter: "7days" becomes "7 days", as brands are written both ways.</summary>
    private static string SplitNumbers(string folded)
    {
        var sb = new StringBuilder(folded.Length + 4);
        for (var i = 0; i < folded.Length; i++)
        {
            if (i > 0 && ((char.IsDigit(folded[i - 1]) && char.IsLetter(folded[i])) || (char.IsLetter(folded[i - 1]) && char.IsDigit(folded[i])))) sb.Append(' ');
            sb.Append(folded[i]);
        }
        return sb.ToString();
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
            var folded = SplitNumbers(GenericFoods.Fold(name));
            if (folded.Length == 0) continue;
            list.Add(new Entry(list.Count, info, folded, folded.Split(' '), SplitNumbers(GenericFoods.Fold(brand)).Split(' ', StringSplitOptions.RemoveEmptyEntries)));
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
