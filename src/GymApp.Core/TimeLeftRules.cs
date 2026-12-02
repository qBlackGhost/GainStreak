using System;
using System.Collections.Generic;
using System.Linq;

namespace GymApp.Core;

/// <summary>
/// "About how long is left" in a live workout (0.28.0, backlog 2l): the sets still to do times the user's own minutes per
/// set, taken from their latest live workouts (length ÷ sets logged). Sets left are those of
/// <see cref="LiveWorkoutRules.SetProgress"/>: planned warm-ups count, drops don't, skipped exercises still do.
/// </summary>
public static class TimeLeftRules
{
    /// <summary>Minutes per set until there is enough history.</summary>
    public const double DefaultMinutesPerSet = 3;
    public const int WorkoutsNeeded = 3;
    public const int WorkoutsUsed = 10;
    /// <summary>A shorter session isn't a pace: sets typed in afterwards, or a workout finished at once.</summary>
    public static readonly TimeSpan ShortestWorkout = TimeSpan.FromMinutes(10);

    /// <summary>The user's pace from past workouts, newest first: each its length and the sets logged that day.</summary>
    public static double MinutesPerSet(IEnumerable<(TimeSpan Length, int Sets)> latest)
    {
        var used = latest.Where(w => w.Length >= ShortestWorkout && w.Sets > 0).Take(WorkoutsUsed).ToList();
        return used.Count < WorkoutsNeeded
            ? DefaultMinutesPerSet
            : used.Sum(w => w.Length.TotalMinutes) / used.Sum(w => w.Sets);
    }

    /// <summary>"≈ 20 min left", to the nearest 5 minutes; "Almost done" under 5; null with no set left.</summary>
    public static string? Text(int setsLeft, double minutesPerSet)
    {
        if (setsLeft <= 0) return null;
        var minutes = setsLeft * minutesPerSet;
        return minutes < 5 ? "Almost done" : $"≈ {(int)Math.Round(minutes / 5, MidpointRounding.AwayFromZero) * 5} min left";
    }
}
