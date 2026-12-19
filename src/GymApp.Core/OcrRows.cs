using System.Text.RegularExpressions;

namespace GymApp.Core;

/// <summary>One piece of recognised text with where it sits on the photo: <paramref name="MidY"/> grows downwards (the caller flips
/// Vision's bottom-left origin), all in the same unit as <paramref name="Height"/>.</summary>
public record OcrBox(string Text, double Left, double MidY, double Height, double Width = 0);

/// <summary>
/// Text recognition returns a table cell by cell ("Proteine" and "8,5 g" as two pieces). This joins the pieces that sit on the same
/// row (left to right) and returns the rows top to bottom, one per line, so <see cref="NutritionLabelParser"/> sees "Proteine  8,5 g  2,6 g".
/// </summary>
public static class OcrRows
{
    private static readonly string[] Units = ["kcal", "kj", "g", "ml", "g)", "ml)"];

    /// <summary>A table cell that wraps ("1590 kJ / 380" then "kcal" under it) comes back as two pieces: a piece that is only a unit,
    /// sitting right under the end of another piece, is put back on that piece's line, and the pair counts as one piece in the row
    /// between the two lines.</summary>
    internal static List<OcrBox> MergeWrappedUnits(IReadOnlyList<OcrBox> boxes)
    {
        var merged = boxes.ToList();
        foreach (var unit in boxes.Where(b => Array.IndexOf(Units, b.Text.Trim().ToLowerInvariant()) >= 0).ToList())
        {
            var host = merged.Where(c => c != unit && c.Width > 0 && !Array.Exists(Units, u => u == c.Text.Trim().ToLowerInvariant())
                                         && c.MidY < unit.MidY && unit.MidY - c.MidY <= 1.8 * Math.Max(c.Height, unit.Height)
                                         && unit.Left >= c.Left - Math.Max(c.Height, unit.Height) && unit.Left <= c.Left + c.Width + 1.2 * Math.Max(c.Height, unit.Height)
                                         && Regex.IsMatch(c.Text.Trim(), @"[\d(/]$"))
                .OrderBy(c => unit.MidY - c.MidY).FirstOrDefault();
            if (host is null) continue;
            var i = merged.IndexOf(host);
            merged[i] = host with { Text = host.Text.TrimEnd() + " " + unit.Text.Trim(), MidY = (host.MidY + unit.MidY) / 2, Width = host.Width + unit.Width };
            merged.Remove(unit);
        }
        return merged;
    }

    public static string ToText(IEnumerable<OcrBox> boxes)
    {
        var all = MergeWrappedUnits(boxes.ToList()).Where(b => !string.IsNullOrWhiteSpace(b.Text)).ToList();
        if (all.Count == 0) return "";
        // A piece that spans two lines (a header read as one block) must not pull the lines around it into its row: its height counts
        // as at most a little more than the usual line
        var typical = all.Select(b => b.Height).OrderBy(h => h).ElementAt(all.Count / 2);
        double Line(OcrBox b) => Math.Min(b.Height, 1.3 * typical);

        var rows = new List<(double Mid, double Height, List<OcrBox> Items)>();
        foreach (var box in all.OrderBy(b => b.MidY))
        {
            var last = rows.Count - 1;
            if (last >= 0 && Math.Abs(box.MidY - rows[last].Mid) <= 0.6 * Math.Max(Line(box), rows[last].Height))
            {
                var (mid, height, items) = rows[last];
                items.Add(box);
                rows[last] = (items.Average(i => i.MidY), Math.Max(height, Line(box)), items);
            }
            else rows.Add((box.MidY, Line(box), [box]));
        }
        return string.Join("\n", rows.Select(r => string.Join("  ", r.Items.OrderBy(i => i.Left).Select(i => i.Text.Trim()))));
    }
}
