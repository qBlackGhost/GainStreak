using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GymApp.Core;
using GymApp.Data;
using GymApp.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Services;

/// <summary>What the Helper needs for one day: the built-ins it may pick, what was done in the last 7 days, the user's
/// pace, the day's list, the range used last, the profile's default range (null: off), the exercises with a range of their
/// own and whether "Start today only" applies (today is a rest day).</summary>
public record HelperData(IReadOnlyList<BuilderExercise> Candidates, IReadOnlySet<int> Recent, double MinutesPerSet,
    IReadOnlyList<DayItem> Day, RepRange? LastRange, RepRange? DefaultRange, IReadOnlyDictionary<int, RepRange> OwnRanges,
    bool CanStartToday);

/// <summary>
/// The Helper's data and saving (0.28.0, backlog 5d). The rules are <see cref="WorkoutBuilder"/>'s; this gathers the
/// built-ins, recent history and pace, and saves a list to the day through <see cref="DayExerciseService"/> (3 working
/// sets each). Saving or starting sets the picked rep range on listed exercises that have none, never overwriting one, and
/// nothing where it's what the profile's default gives anyway.
/// </summary>
public class WorkoutBuilderService(IDbContextFactory<AppDbContext> dbFactory, DayExerciseService days, SetService sets,
    LiveWorkoutService live, WorkoutService workouts)
{
    public async Task<HelperData> LoadAsync(int userId, int splitDayId, DateOnly? today = null)
    {
        var date = today ?? AppClock.Today;
        await using var db = await dbFactory.CreateDbContextAsync();
        var builtIns = await db.Exercises.AsNoTracking().Where(e => e.OwnerUserId == null).ToListAsync();
        var candidates = builtIns
            .Select(e => ExerciseGuide.For(e.Id, true) is { } g
                ? new BuilderExercise(e.Id, e.Name, (Muscle)(int)e.MuscleGroup, g.Compound, g.Tier, g.Movement)
                : null)
            .OfType<BuilderExercise>()
            .ToList();
        var since = date.AddDays(-WorkoutBuilder.RecentDays);
        var recent = (await db.SetLogs.AsNoTracking()
                .Where(s => s.UserId == userId && s.Date > since && s.Date <= date && s.Reps >= 1)
                .Select(s => s.ExerciseId).Distinct().ToListAsync())
            .ToHashSet();
        var user = await db.Users.AsNoTracking().Where(u => u.Id == userId)
            .Select(u => new { u.BuilderRepMin, u.BuilderRepMax }).FirstOrDefaultAsync();
        RepRange? last = user is { BuilderRepMin: { } min, BuilderRepMax: { } max } && RepRanges.IsValid(min, max) ? new(min, max) : null;

        var own = (await db.ExerciseBarSettings.AsNoTracking()
                .Where(x => x.UserId == userId && x.RepRangeMin != null && x.RepRangeMax != null)
                .Select(x => new { x.ExerciseId, x.RepRangeMin, x.RepRangeMax }).ToListAsync())
            .ToDictionary(x => x.ExerciseId, x => new RepRange(x.RepRangeMin!.Value, x.RepRangeMax!.Value));

        return new HelperData(candidates, recent, await live.MinutesPerSetAsync(userId, date), await GetDayAsync(userId, splitDayId),
            last, await sets.GetDefaultRepRangeAsync(userId), own, await CanStartTodayAsync(userId, date));
    }

    /// <summary>The day's exercises for the suggestions, in order.</summary>
    public async Task<IReadOnlyList<DayItem>> GetDayAsync(int userId, int splitDayId) =>
        (await days.GetListAsync(userId, splitDayId)).Select(x =>
        {
            var info = ExerciseGuide.For(x.ExerciseId, x.Exercise.OwnerUserId is null);
            return new DayItem(x.ExerciseId, (Muscle)(int)x.Exercise.MuscleGroup, info?.Compound, info?.Movement, x.WorkingSets);
        }).ToList();

    /// <summary>Today is a rest day with nothing logged and no live workout open: the one-off workout can start.</summary>
    public async Task<bool> CanStartTodayAsync(int userId, DateOnly? today = null)
    {
        var date = today ?? AppClock.Today;
        var checkIn = await workouts.GetCheckInAsync(userId, null, date);
        return checkIn is { HasSplit: true, PlannedDay: null, Logged: false } && !await live.IsOpenAsync(userId);
    }

    /// <summary>A suggestion's "+ Add": at the end of the day, 3 working sets; nothing removed or reordered.</summary>
    public Task<DayListResult> AddAsync(int userId, int splitDayId, int exerciseId) =>
        days.AddAsync(userId, splitDayId, exerciseId, 0, WorkoutBuilder.SetsPerExercise);

    /// <summary>The range step 3 starts on next time.</summary>
    public async Task RememberAsync(int userId, RepRange range)
    {
        if (!RepRanges.IsValid(range.Min, range.Max)) return;
        await using var db = await dbFactory.CreateDbContextAsync();
        await db.Users.Where(u => u.Id == userId)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.BuilderRepMin, range.Min).SetProperty(x => x.BuilderRepMax, range.Max));
    }

    /// <summary>"Save to / Add to &lt;day&gt;": the list with 3 working sets each, then the rep ranges.</summary>
    public async Task<CopyResult> SaveAsync(int userId, int splitDayId, IReadOnlyList<int> exerciseIds, CopyMode mode, BuilderReps reps)
    {
        var result = await days.SaveListAsync(userId, splitDayId, exerciseIds, mode, WorkoutBuilder.SetsPerExercise);
        if (result.Success) await SetRangesAsync(userId, exerciseIds, reps);
        return result;
    }

    /// <summary>Before "Start today only" (the rest day's one-off workout, started as Home starts one): checks it can
    /// start, then sets the rep ranges. Null when it can; otherwise why not.</summary>
    public async Task<string?> PrepareStartTodayAsync(int userId, IReadOnlyList<int> exerciseIds, BuilderReps reps)
    {
        var ids = exerciseIds.Distinct().ToList();
        if (ids.Count == 0) return "Pick at least one exercise.";
        if (ids.Count > WorkoutService.MaxPickedExercises) return $"Pick up to {WorkoutService.MaxPickedExercises} exercises.";
        if (!await CanStartTodayAsync(userId)) return "Today isn't a rest day any more.";
        await SetRangesAsync(userId, ids, reps);
        return null;
    }

    /// <summary>Sets the range on the exercises with no range of their own and not on "No rep range"; one already set is
    /// never overwritten. Where it's what the exercise gets from the default anyway, nothing is saved, so it keeps
    /// following the default.</summary>
    public async Task SetRangesAsync(int userId, IReadOnlyList<int> exerciseIds, BuilderReps reps)
    {
        var ids = exerciseIds.Distinct().ToList();
        var current = await sets.GetRepSettingsAsync(userId, ids);
        await using var db = await dbFactory.CreateDbContextAsync();
        var builtIn = await db.Exercises.AsNoTracking().Where(e => ids.Contains(e.Id))
            .ToDictionaryAsync(e => e.Id, e => e.OwnerUserId is null);
        foreach (var id in ids)
        {
            var setting = current.GetValueOrDefault(id, RepSetting.None);
            if (setting.Range is not null || setting.Off || !builtIn.TryGetValue(id, out var isBuiltIn)) continue;
            var range = reps.For(ExerciseGuide.For(id, isBuiltIn)?.Compound);
            if (range != setting.Default) await sets.SaveRepSettingAsync(userId, id, setting with { Range = range });
        }
    }
}
