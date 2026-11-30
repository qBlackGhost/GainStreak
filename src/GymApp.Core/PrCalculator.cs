namespace GymApp.Core;

/// <summary>A set's kind. <see cref="Drop"/> (0.28.0) is a lighter set right after a working set (or another drop) with
/// no rest: it counts for volume like a working set, never toward PRs or an exercise's planned sets. Stored as an int;
/// a drop belongs to the working set before it in the day's order (<c>SetNumber</c>).</summary>
public enum SetKind { Warmup, Working, Drop }

/// <summary>A logged set. <paramref name="Reps"/> is what counts (a one-sided set's better side); <paramref name="Left"/>
/// and <paramref name="Right"/> are its sides (0.28.0), both null for a normal set.</summary>
public record SetEntry(DateOnly Date, int SetNumber, SetKind Kind, int Reps, double WeightKg, int? Left = null, int? Right = null);

/// <summary>A manual correction. From Date on, this becomes the current best (it can go down).
/// OneRepMaxKg null = estimate with Epley.</summary>
public record PrAdjustment(DateOnly Date, double WeightKg, int Reps, double? OneRepMaxKg = null);

public enum PrEntryKind { Baseline, Pr, Manual }

public record PrEntry(DateOnly Date, double WeightKg, int Reps, double OneRepMaxKg, PrEntryKind Kind);

/// <summary>Entries are in date order; Current is the last one (the best right now).</summary>
public record PrHistory(PrEntry? Current, IReadOnlyList<PrEntry> Entries);

public static class PrCalculator
{
    private record Step(DateOnly Date, int Order, int Num, double WeightKg, int Reps, double? Manual1Rm, bool IsManual);

    /// <summary>The PR rule: a heavier weight always wins; at the same weight, more reps wins.
    /// Ties are not PRs. With no PR yet, anything is a (baseline) PR.</summary>
    public static bool Beats(double weightKg, int reps, PrEntry? best) =>
        best is null
        || weightKg > best.WeightKg
        || (weightKg == best.WeightKg && reps > best.Reps);

    /// <summary>
    /// Replays the working sets in date order. The first set is the baseline; after that, a set is a PR
    /// if it is heavier than the best, or equally heavy with more reps. Warmups never count.
    /// On the same day, adjustments are applied before sets, so a PR you edit first is what that day's sets
    /// are compared against.
    /// </summary>
    public static PrHistory Compute(IEnumerable<SetEntry> sets, IEnumerable<PrAdjustment>? adjustments = null)
    {
        var steps = sets.Where(s => s.Kind == SetKind.Working)
            .Select(s => new Step(s.Date, 1, s.SetNumber, s.WeightKg, s.Reps, null, false))
            .Concat((adjustments ?? []).Select(a => new Step(a.Date, 0, 0, a.WeightKg, a.Reps, a.OneRepMaxKg, true)))
            .OrderBy(s => s.Date).ThenBy(s => s.Order).ThenBy(s => s.Num);

        var entries = new List<PrEntry>();
        PrEntry? best = null;

        foreach (var s in steps)
        {
            var oneRm = s.Manual1Rm ?? OneRepMax.Epley(s.WeightKg, s.Reps);

            PrEntryKind kind;
            if (s.IsManual) kind = PrEntryKind.Manual;
            else if (best is null) kind = PrEntryKind.Baseline;
            else if (Beats(s.WeightKg, s.Reps, best)) kind = PrEntryKind.Pr;
            else continue;

            best = new PrEntry(s.Date, s.WeightKg, s.Reps, oneRm, kind);
            entries.Add(best);
        }

        return new PrHistory(best, entries);
    }

    /// <summary>Sets (warmups included) from the most recent day before <paramref name="before"/>,
    /// for prefilling the next session.</summary>
    public static IReadOnlyList<SetEntry> LastSession(IEnumerable<SetEntry> sets, DateOnly before) =>
        LastSession(sets, before, null);

    /// <summary>The same, preferring the split day's own sessions (0.28.0): the most recent day before
    /// <paramref name="before"/> that is in <paramref name="sameDay"/> (the dates this split day was logged), and any day
    /// when the split day has never done the exercise. Push's Chest Press isn't Upper's.</summary>
    public static IReadOnlyList<SetEntry> LastSession(IEnumerable<SetEntry> sets, DateOnly before, IReadOnlySet<DateOnly>? sameDay)
    {
        var earlier = sets.Where(s => s.Date < before).ToList();
        if (earlier.Count == 0) return [];
        var mine = sameDay is null ? [] : earlier.Where(s => sameDay.Contains(s.Date)).ToList();
        var pool = mine.Count > 0 ? mine : earlier;
        var day = pool.Max(s => s.Date);
        return pool.Where(s => s.Date == day).OrderBy(s => s.SetNumber).ToList();
    }
}