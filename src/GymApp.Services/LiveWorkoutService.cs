using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GymApp.Core;
using GymApp.Data;
using GymApp.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Services;

/// <summary>
/// An open live workout, as the card shows it: the day being done, its exercises in plan order with today's sets,
/// the exercise the user picked and the ones skipped, the <see cref="CheckInRule"/> status and whether today's log
/// already exists (it's written silently at half, so the card must never show this).
/// </summary>
/// <param name="SplitDayId">The split day being done; null for a rest day's workout of hand-picked exercises
/// (<paramref name="PickedExerciseIds"/>, 0.18.1).</param>
public record LiveWorkoutInfo(int Id, DateOnly Date, int? SplitDayId, string DayName, DateTime StartedAt, DateTime LastActiveAt,
    int? CurrentExerciseId, IReadOnlyList<int> SkippedExerciseIds, IReadOnlyList<CheckInExerciseInfo> Exercises,
    CheckInStatus Status, bool Logged, int? VerifiedGymId = null, string? VerifiedGymName = null,
    IReadOnlyList<int>? PickedExerciseIds = null, double MinutesPerSet = TimeLeftRules.DefaultMinutesPerSet)
{
    /// <summary>"≈ 20 min left" (0.28.0); null once every set is done.</summary>
    public string? TimeLeft
    {
        get
        {
            var (done, planned) = LiveWorkoutRules.SetProgress(Plan);
            return TimeLeftRules.Text(planned - done, MinutesPerSet);
        }
    }

    /// <summary>The phone was found at one of the user's gyms during this workout (18c).</summary>
    public bool IsVerified => VerifiedGymId is not null;

    /// <summary>The exercises as <see cref="LiveWorkoutRules"/> sees them, in plan order.</summary>
    public IReadOnlyList<LiveExercise> Plan => Exercises
        .Select(e => new LiveExercise(e.ExerciseId, e.WarmupSets, e.WorkingSets, e.TodaySets)).ToList();
}

/// <summary>Start: the open session, or why there's none. <see cref="NeedsDay"/>: a rest day, so the user picks one of
/// <see cref="PickableDays"/> first (like the check-in's day picker).</summary>
public record LiveStartResult(bool Success, string? Error = null, LiveWorkoutInfo? Workout = null, bool NeedsDay = false,
    IReadOnlyList<CheckInDay>? PickableDays = null);

/// <summary>0.29.0: the sets the pop-up offers for an exercise added or swapped in. <see cref="Remembered"/>: they are what the
/// user chose last time for this exercise (an add) or this replaced → replacement pair (a swap).</summary>
public record LiveSetupSuggestion(int WarmupSets, int WorkingSets, bool Remembered);

/// <summary>0.29.0: the sets chosen in the pop-up for one exercise; <see cref="ReplacesExerciseId"/> is set for a swap.</summary>
public record LiveSetupChoice(int ExerciseId, int WarmupSets, int WorkingSets, int? ReplacesExerciseId = null);

/// <summary>A session that stopped by itself (4 hours; midnight until 0.28.0), for Home's one-time note: how much was done and,
/// when it counted, the points the workout earned.</summary>
public record LiveStopNote(int Id, bool AtMidnight, int Filled, int Total, bool Counted, int WorkoutPoints);

public record LiveSaveResult(bool Success, string? Error = null, LiveWorkoutInfo? Workout = null);

/// <summary>How a session ended. <see cref="WorkoutPoints"/> and <see cref="CardioPoints"/> are what today's log earns
/// (0 when it didn't count); <see cref="Log"/> carries the streak and points sync for Home.</summary>
public record LiveEndResult(bool Success, string? Error, LiveOutcome Outcome, int Filled, int Total, int WorkoutPoints,
    int CardioPoints, LogResult? Log);

/// <summary>
/// Phase 18's live workout on phones: start, one set at a time through <see cref="SetService"/> (so limits and PRs behave
/// as everywhere else), skip, pick another exercise, finish or end. As soon as half the exercises are filled it logs
/// today's workout through <see cref="WorkoutService.LogTodayAsync"/>, without telling the card; from then on every saved
/// set updates the log's completion (<see cref="SetService"/> does that). Today only, like all logging.
/// </summary>
/// <param name="clock">For tests; the app uses <see cref="AppClock"/>, so the TestBench can move it.</param>
public class LiveWorkoutService(IDbContextFactory<AppDbContext> dbFactory, WorkoutService workouts, SetService sets,
    StreakService streaks, TimeProvider? clock = null, WorkoutSessionSignal? signal = null)
{
    private DateTime Now => clock is null ? AppClock.Now : clock.GetLocalNow().DateTime;
    private DateOnly Today => DateOnly.FromDateTime(Now);

    /// <summary>The open session, or null. A session past <see cref="LiveWorkoutRules.MustStop"/> (4 hours) is ended here first.</summary>
    public async Task<LiveWorkoutInfo?> GetOpenAsync(int userId)
    {
        LiveWorkout? open;
        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            open = await db.LiveWorkouts.FirstOrDefaultAsync(l => l.UserId == userId && l.EndedAt == null);
            if (open is null) return null;
            if (LiveWorkoutRules.MustStop(open.StartedAt, open.Date, Now))
            {
                open.EndedAt = LiveWorkoutRules.StopAt(open.StartedAt, open.Date);
                open.AutoStop = LiveWorkout.FourHours;
                await db.SaveChangesAsync();
                signal?.Raise();
                return null;
            }
        }
        return await InfoAsync(open);
    }

    /// <summary>Whether a session is open and still running, without loading it.</summary>
    public async Task<bool> IsOpenAsync(int userId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var open = await db.LiveWorkouts.AsNoTracking().Where(l => l.UserId == userId && l.EndedAt == null)
            .Select(l => new { l.StartedAt, l.Date }).FirstOrDefaultAsync();
        return open is not null && !LiveWorkoutRules.MustStop(open.StartedAt, open.Date, Now);
    }

    /// <summary>Ends an open session that's past 4 hours. True when it did (Home then shows the note).
    /// Checked on coming back to the front and once a minute while the app is open.</summary>
    public async Task<bool> StopIfDueAsync(int userId)
    {
        await using (var db = await dbFactory.CreateDbContextAsync())
            if (!await db.LiveWorkouts.AnyAsync(l => l.UserId == userId && l.EndedAt == null)) return false;
        return await GetOpenAsync(userId) is null;
    }

    /// <summary>The user is here: the 12 minutes away start again. Also when the app goes to the background, so
    /// "away" counts from then.</summary>
    public Task TouchAsync(int userId) => UpdateAsync(userId, _ => { });

    /// <summary>How long since the open session was last touched; null without one.</summary>
    public async Task<TimeSpan?> AwayForAsync(int userId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var last = await db.LiveWorkouts.Where(l => l.UserId == userId && l.EndedAt == null)
            .Select(l => (DateTime?)l.LastActiveAt).FirstOrDefaultAsync();
        return last is { } t ? Now - t : null;
    }

    /// <summary>The newest session that stopped by itself and whose note Home hasn't shown yet.</summary>
    public async Task<LiveStopNote?> GetStopNoteAsync(int userId)
    {
        LiveWorkout? l;
        WorkoutLog? log;
        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            l = await db.LiveWorkouts.AsNoTracking()
                .Where(x => x.UserId == userId && x.AutoStop != null && !x.StopNoteSeen)
                .OrderByDescending(x => x.EndedAt).FirstOrDefaultAsync();
            if (l is null) return null;
            log = await db.WorkoutLogs.AsNoTracking().FirstOrDefaultAsync(w => w.UserId == userId && w.Date == l.Date);
        }
        var exercises = await ExercisesAsync(l);
        var status = CheckInRule.Evaluate(exercises.Select(e => new CheckInExercise(e.ExerciseId, e.WorkingSets, e.TodaySets)));
        var (filled, total) = (log?.FilledExercises ?? status.Filled, log?.TotalExercises ?? status.Total);
        var points = log is null ? 0 : PointsCalculator.WorkoutPointsFor(new WorkoutRecord(l.Date, filled, total, log.Verified));
        return new LiveStopNote(l.Id, l.AutoStop == LiveWorkout.Midnight, filled, total, log is not null, points);
    }

    /// <summary>The note was shown; it never comes back.</summary>
    public async Task MarkStopNoteSeenAsync(int userId, int id)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        await db.LiveWorkouts.Where(l => l.UserId == userId && l.Id == id).ExecuteUpdateAsync(u => u.SetProperty(l => l.StopNoteSeen, true));
    }

    /// <summary>Which of the user's live workouts this is (1 for the first), counting every one started on this phone
    /// up to it; the rows are kept after a workout ends, so this is the stored count (0.29.0, L1: the card's hints).</summary>
    public async Task<int> WorkoutNumberAsync(int userId, int liveWorkoutId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.LiveWorkouts.CountAsync(l => l.UserId == userId && l.Id <= liveWorkoutId);
    }

    /// <summary>Notification permission is asked once, at the first Start workout. True the first time this is called.</summary>
    public async Task<bool> FirstStartAsync(int userId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        return await db.Users.Where(u => u.Id == userId && !u.WorkoutNotificationsAsked)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.WorkoutNotificationsAsked, true)) > 0;
    }

    /// <summary>
    /// Starts today's live workout: the planned day, or on a rest day <paramref name="splitDayId"/>, one of the split's
    /// days, or <paramref name="exerciseIds"/>, exercises picked one by one (0.18.1; without either,
    /// <see cref="LiveStartResult.NeedsDay"/>). An open session is returned as it is. Refused when today is already
    /// logged, while yesterday's missed workout needs a choice, with no split, or when the day has no exercises.
    /// With <paramref name="choices"/> (0.29.0, picked exercises only) those sets apply to the new session and are
    /// remembered, as when adding; an already open session ignores them.
    /// </summary>
    public async Task<LiveStartResult> StartAsync(int userId, int? splitDayId = null, IReadOnlyList<int>? exerciseIds = null,
        IReadOnlyList<LiveSetupChoice>? choices = null)
    {
        if (await GetOpenAsync(userId) is { } running) return new LiveStartResult(true, Workout: running);

        var today = Today;
        var checkIn = await workouts.GetCheckInAsync(userId, splitDayId, today);
        if (checkIn.Logged) return new LiveStartResult(false, "Today's workout is already logged.");
        if ((await streaks.GetAsync(userId, today)).Status == StreakStatus.NeedsChoice)
            return new LiveStartResult(false, WorkoutService.NeedsChoiceError);
        if (!checkIn.HasSplit) return new LiveStartResult(false, "Pick a split and build a workout first.");
        if (exerciseIds is { Count: > 0 })
        {
            if (checkIn.PlannedDay is not null) return new LiveStartResult(false, "Pick exercises only on a rest day.");
            if (exerciseIds.Distinct().Count() > WorkoutService.MaxPickedExercises)
                return new LiveStartResult(false, $"Pick up to {WorkoutService.MaxPickedExercises} exercises.");
            var picked = await workouts.GetPickedExercisesAsync(userId, exerciseIds, today);
            if (picked.Count == 0) return new LiveStartResult(false, "Pick at least one exercise.");
            var chosen = ValidChoices(choices, picked.Select(e => e.ExerciseId));
            var result = await OpenAsync(new LiveWorkout
            {
                UserId = userId, Date = today, ExerciseIds = LiveWorkoutRules.FormatIds(picked.Select(e => e.ExerciseId)),
                SetupSets = LiveWorkoutRules.FormatSetup(chosen.ToDictionary(c => c.ExerciseId, c => (c.WarmupSets, c.WorkingSets))),
            });
            if (result.Success)
                foreach (var c in chosen) await RememberAsync(userId, c.ExerciseId, null, (c.WarmupSets, c.WorkingSets));
            return result;
        }
        // A rest day: the phone picks exercises (0.18.1); the split's built days are offered too
        if (checkIn.PlannedDay is null && splitDayId is null)
            return new LiveStartResult(false, NeedsDay: true, PickableDays: checkIn.PickableDays);
        if (checkIn.Day is not { } day) return new LiveStartResult(false, "That day isn't in your split.");
        if (checkIn.Exercises.Count == 0) return new LiveStartResult(false, $"You haven't built a workout for {day.Name} yet.");

        return await OpenAsync(new LiveWorkout { UserId = userId, Date = today, SplitDayId = day.SplitDayId });
    }

    private async Task<LiveStartResult> OpenAsync(LiveWorkout session)
    {
        session.StartedAt = session.LastActiveAt = Now;
        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            db.LiveWorkouts.Add(session);
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException) { /* another tap started one: the unique open-session index */ }
        }
        signal?.Raise();
        return await GetOpenAsync(session.UserId) is { } started
            ? new LiveStartResult(true, Workout: started)
            : new LiveStartResult(false, "Could not start the workout.");
    }

    /// <summary>
    /// Saves one set of the open session's <paramref name="exerciseId"/>: a new one (a warm-up after the warm-ups, a
    /// working set at the end), or with <paramref name="replaceIndex"/> the set at that place among today's sets
    /// (warm-ups first, then working sets, as the card's chips show them). A new set that fills a picked exercise
    /// hands the card back to the plan's order. Logs today's workout once half the exercises are filled.
    /// </summary>
    public async Task<LiveSaveResult> SaveSetAsync(int userId, int exerciseId, SetInput set, int? replaceIndex = null)
    {
        if (await GetOpenAsync(userId) is not { } live) return new LiveSaveResult(false, "This workout has ended.");
        if (live.Exercises.FirstOrDefault(e => e.ExerciseId == exerciseId) is not { } exercise)
            return new LiveSaveResult(false, "That exercise isn't in this workout.");

        var ordered = Ordered(exercise.TodaySets).Select(s => new SetInput(s.Kind, s.Reps, s.WeightKg, s.Left, s.Right)).ToList();
        if (replaceIndex is { } i)
        {
            if (i < 0 || i >= ordered.Count) return new LiveSaveResult(false, "That set isn't logged.");
            ordered[i] = set with { Kind = ordered[i].Kind };
        }
        else if (set.Kind == SetKind.Warmup)
            ordered.Insert(ordered.Count(s => s.Kind == SetKind.Warmup), set);
        else if (set.Kind == SetKind.Drop && !LiveWorkoutRules.CanAddDrop(exercise.TodaySets))
            return new LiveSaveResult(false, LiveWorkoutRules.DropsAfterLastWorking(exercise.TodaySets) is null
                ? "A drop set follows a working set."
                : $"At most {LiveWorkoutRules.MaxDropsPerSet} drops after a set.");
        else
            ordered.Add(set);

        var saved = await sets.SaveDayAsync(userId, exerciseId, ordered, live.Date);
        if (!saved.Success) return new LiveSaveResult(false, saved.Error);

        var after = await GetOpenAsync(userId);
        if (after is null) return new LiveSaveResult(false, "This workout has ended.");
        var filledNow = after.Plan.First(e => e.ExerciseId == exerciseId).IsFilled;
        // A drop never moves the card on: it stays on the exercise until "Done"
        await UpdateAsync(userId, l => { if (replaceIndex is null && filledNow && set.Kind != SetKind.Drop) l.CurrentExerciseId = null; });

        if (!after.Logged && after.Status.CanLog)
        {
            var log = await workouts.LogTodayAsync(userId, after.SplitDayId, live.Date, verifiedGymId: after.VerifiedGymId,
                pickedExerciseIds: after.PickedExerciseIds);
            if (!log.Success) return new LiveSaveResult(false, log.Error);
        }
        return new LiveSaveResult(true, Workout: await GetOpenAsync(userId));
    }

    /// <summary>Puts <paramref name="exerciseId"/> on the card (any exercise of the day, in any order); null goes back
    /// to the plan's order.</summary>
    public async Task<LiveWorkoutInfo?> PickAsync(int userId, int? exerciseId)
    {
        await UpdateAsync(userId, l => l.CurrentExerciseId = exerciseId);
        return await GetOpenAsync(userId);
    }

    /// <summary>"Skip for now": the exercise moves behind the others until they're done; tapping it in the list still
    /// brings it back.</summary>
    public async Task<LiveWorkoutInfo?> SkipAsync(int userId, int exerciseId)
    {
        await UpdateAsync(userId, l =>
        {
            l.SkippedExerciseIds = LiveWorkoutRules.FormatIds(
                LiveWorkoutRules.ParseIds(l.SkippedExerciseIds).Where(id => id != exerciseId).Append(exerciseId));
            l.CurrentExerciseId = null;
        });
        return await GetOpenAsync(userId);
    }

    /// <summary>
    /// Quick swap (0.28.0, backlog 2d): <paramref name="exerciseId"/> (a planned exercise, or one already swapped in) is
    /// replaced by <paramref name="replacementId"/> for this session only; the split doesn't change. The replacement takes
    /// the planned exercise's place, planned sets and count toward the workout; sets already logged on the one swapped
    /// out stay in its history. Swapping back to the planned exercise undoes the swap. Refused (null) for an exercise
    /// that isn't in the workout, a replacement already in it, or one the user can't see.
    /// </summary>
    public async Task<LiveWorkoutInfo?> SwapAsync(int userId, int exerciseId, int replacementId, (int Warmup, int Working)? sets = null)
    {
        if (await GetOpenAsync(userId) is not { } live) return null;
        if (sets is { } given && !ValidSets(given.Warmup, given.Working)) sets = null;
        var slot = live.Exercises.FirstOrDefault(e => e.ExerciseId == exerciseId);
        if (slot is null || exerciseId == replacementId) return null;
        var planned = slot.InsteadOfId ?? exerciseId;
        if (replacementId != planned && live.Exercises.Any(e => e.ExerciseId == replacementId)) return null;
        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            if (!await db.Exercises.AnyAsync(e => e.Id == replacementId && (e.OwnerUserId == null || e.OwnerUserId == userId)))
                return null;
        }
        await UpdateAsync(userId, l =>
        {
            var swaps = LiveWorkoutRules.ParseSwaps(l.SwappedExerciseIds).ToDictionary();
            if (replacementId == planned) swaps.Remove(planned);
            else swaps[planned] = replacementId;
            l.SwappedExerciseIds = LiveWorkoutRules.FormatSwaps(swaps);
            // The sets chosen for the exercise swapped out go with it; the replacement's (0.29.0) are kept
            var setup = LiveWorkoutRules.ParseSetup(l.SetupSets).ToDictionary();
            setup.Remove(exerciseId);
            if (sets is { } chosen && replacementId != planned) setup[replacementId] = chosen;
            l.SetupSets = LiveWorkoutRules.FormatSetup(setup);
            if (l.CurrentExerciseId == exerciseId) l.CurrentExerciseId = replacementId;
            var skipped = LiveWorkoutRules.ParseIds(l.SkippedExerciseIds);
            if (skipped.Contains(exerciseId))
                l.SkippedExerciseIds = LiveWorkoutRules.FormatIds(skipped.Select(id => id == exerciseId ? replacementId : id));
        });
        if (sets is { } kept && replacementId != planned) await RememberAsync(userId, replacementId, exerciseId, kept);
        await workouts.RefreshCompletionAsync(userId, live.Date);   // a logged workout counts the replacement now
        return await GetOpenAsync(userId);
    }

    /// <summary>The most exercises one session can have added (the picker's limit).</summary>
    public const int MaxAddedExercises = WorkoutService.MaxPickedExercises;

    /// <summary>
    /// Adds exercises to this session only (0.28.0, backlog 2e): they join the end of the plan, with the planned sets
    /// they have on the user's days (else 3 working sets), and count toward the workout's share of exercises done. The
    /// split doesn't change. Ids already in the workout, repeats and ones the user can't see are left out; null when
    /// nothing could be added.
    /// </summary>
    public Task<LiveWorkoutInfo?> AddExercisesAsync(int userId, IReadOnlyList<int> exerciseIds) =>
        AddExercisesAsync(userId, exerciseIds, null);

    /// <summary>0.29.0: as above, with the sets chosen in the pop-up for some of them (others keep their planned sets). What
    /// was chosen is remembered for next time.</summary>
    public async Task<LiveWorkoutInfo?> AddExercisesAsync(int userId, IReadOnlyList<int> exerciseIds,
        IReadOnlyList<LiveSetupChoice>? choices)
    {
        if (await GetOpenAsync(userId) is not { } live) return null;
        var inWorkout = live.Exercises.SelectMany(e => e.InsteadOfId is { } p ? new[] { e.ExerciseId, p } : [e.ExerciseId]).ToHashSet();
        var candidates = exerciseIds.Distinct().Where(id => !inWorkout.Contains(id)).ToList();
        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            var visible = await db.Exercises.Where(e => candidates.Contains(e.Id) && (e.OwnerUserId == null || e.OwnerUserId == userId))
                .Select(e => e.Id).ToListAsync();
            candidates = candidates.Where(visible.Contains).ToList();
        }
        var room = MaxAddedExercises - live.Exercises.Count(e => e.IsAdded);
        candidates = candidates.Take(Math.Max(0, room)).ToList();
        if (candidates.Count == 0) return null;
        var chosen = ValidChoices(choices, candidates);
        await UpdateAsync(userId, l =>
        {
            l.AddedExerciseIds = LiveWorkoutRules.FormatIds(LiveWorkoutRules.ParseIds(l.AddedExerciseIds).Concat(candidates));
            var setup = LiveWorkoutRules.ParseSetup(l.SetupSets).ToDictionary();
            foreach (var c in chosen) setup[c.ExerciseId] = (c.WarmupSets, c.WorkingSets);
            l.SetupSets = LiveWorkoutRules.FormatSetup(setup);
        });
        foreach (var c in chosen) await RememberAsync(userId, c.ExerciseId, null, (c.WarmupSets, c.WorkingSets));
        await workouts.RefreshCompletionAsync(userId, live.Date);   // a logged workout's share includes them now
        return await GetOpenAsync(userId);
    }

    private static List<LiveSetupChoice> ValidChoices(IReadOnlyList<LiveSetupChoice>? choices, IEnumerable<int> ids)
    {
        var allowed = ids.ToHashSet();
        return (choices ?? []).Where(c => allowed.Contains(c.ExerciseId) && ValidSets(c.WarmupSets, c.WorkingSets))
            .GroupBy(c => c.ExerciseId).Select(g => g.Last()).ToList();
    }

    private static bool ValidSets(int warmup, int working) =>
        warmup is >= 0 and <= DayExerciseService.MaxWarmupSets && working is >= 1 and <= DayExerciseService.MaxWorkingSets;

    /// <summary>
    /// 0.29.0: the sets the pop-up starts on for <paramref name="exerciseId"/> being added (<paramref name="replacesId"/>
    /// null) or swapped in for <paramref name="replacesId"/>. What the user chose last time for the exercise or the pair,
    /// else the exercise's sets on the user's days; a swap with neither takes the replaced exercise's slot sets, else 0
    /// warm-up and 3 working.
    /// </summary>
    public async Task<LiveSetupSuggestion> GetSetupAsync(int userId, int exerciseId, int? replacesId = null)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var memory = await db.LiveSetupMemories.AsNoTracking()
            .FirstOrDefaultAsync(m => m.UserId == userId && m.ExerciseId == exerciseId && m.ReplacesExerciseId == replacesId);
        if (memory is not null) return new(memory.WarmupSets, memory.WorkingSets, true);
        if (replacesId is not null && await GetOpenAsync(userId) is { } live
            && live.Exercises.FirstOrDefault(e => e.ExerciseId == replacesId) is { } slot)
            return new(slot.WarmupSets, slot.WorkingSets, false);
        var planned = await db.UserDayExercises.AsNoTracking()
            .Where(x => x.UserId == userId && x.ExerciseId == exerciseId)
            .OrderBy(x => x.SplitDayId).ThenBy(x => x.Order)
            .Select(x => new { x.WarmupSets, x.WorkingSets }).FirstOrDefaultAsync();
        return planned is null ? new(0, WorkoutService.DefaultPickedSets, false) : new(planned.WarmupSets, planned.WorkingSets, false);
    }

    private async Task RememberAsync(int userId, int exerciseId, int? replacesId, (int Warmup, int Working) sets)
    {
        if (!ValidSets(sets.Warmup, sets.Working)) return;
        await using var db = await dbFactory.CreateDbContextAsync();
        var row = await db.LiveSetupMemories
            .FirstOrDefaultAsync(m => m.UserId == userId && m.ExerciseId == exerciseId && m.ReplacesExerciseId == replacesId);
        if (row is null)
            db.LiveSetupMemories.Add(row = new LiveSetupMemory { UserId = userId, ExerciseId = exerciseId, ReplacesExerciseId = replacesId });
        row.WarmupSets = sets.Warmup;
        row.WorkingSets = sets.Working;
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException) { }   // a memory is a convenience, never a reason to refuse the add
    }

    /// <summary>Takes an exercise added for today back off (its ✕), until its first set is logged. Null when it isn't
    /// an added exercise or already has sets.</summary>
    public async Task<LiveWorkoutInfo?> RemoveAddedAsync(int userId, int exerciseId)
    {
        if (await GetOpenAsync(userId) is not { } live) return null;
        if (live.Exercises.FirstOrDefault(e => e.ExerciseId == exerciseId) is not { IsAdded: true, TodaySets.Count: 0 } slot) return null;
        var added = slot.InsteadOfId ?? exerciseId;
        await UpdateAsync(userId, l =>
        {
            l.AddedExerciseIds = LiveWorkoutRules.FormatIds(LiveWorkoutRules.ParseIds(l.AddedExerciseIds).Where(id => id != added));
            var swaps = LiveWorkoutRules.ParseSwaps(l.SwappedExerciseIds).ToDictionary();
            swaps.Remove(added);
            l.SwappedExerciseIds = LiveWorkoutRules.FormatSwaps(swaps);
            var setup = LiveWorkoutRules.ParseSetup(l.SetupSets).ToDictionary();
            setup.Remove(exerciseId);
            setup.Remove(added);
            l.SetupSets = LiveWorkoutRules.FormatSetup(setup);
            l.SkippedExerciseIds = LiveWorkoutRules.FormatIds(LiveWorkoutRules.ParseIds(l.SkippedExerciseIds).Where(id => id != exerciseId));
            if (l.CurrentExerciseId == exerciseId) l.CurrentExerciseId = null;
        });
        await workouts.RefreshCompletionAsync(userId, live.Date);
        return await GetOpenAsync(userId);
    }

    /// <summary>
    /// Finish: half or more of the exercises filled, so today is logged (it already is, silently); saves the cardio
    /// onto the log and ends the session. Refused below half; that's <see cref="EndAsync"/>.
    /// </summary>
    public async Task<LiveEndResult> FinishAsync(int userId, int? cardioMinutes = null)
    {
        if (await GetOpenAsync(userId) is not { } live)
            return new LiveEndResult(false, "This workout has ended.", LiveOutcome.NotCounted, 0, 0, 0, 0, null);
        var (filled, total) = (live.Status.Filled, live.Status.Total);
        if (!live.Status.CanLog)
            return new LiveEndResult(false, $"Fill in at least {live.Status.Required} of {total} exercises to finish.",
                LiveOutcome.NotCounted, filled, total, 0, 0, null);

        var log = await workouts.LogTodayAsync(userId, live.SplitDayId, live.Date, cardioMinutes, live.VerifiedGymId,
            live.PickedExerciseIds);
        if (!log.Success) return new LiveEndResult(false, log.Error, LiveOutcome.NotCounted, filled, total, 0, 0, null);
        var cardio = await workouts.SetCardioForTodayAsync(userId, cardioMinutes, live.Date);
        if (!cardio.Success) return new LiveEndResult(false, cardio.Error, LiveOutcome.NotCounted, filled, total, 0, 0, null);
        // Cardio done earlier the same day, on its own, goes onto this log (0.28.0)
        if (cardioMinutes is null or 0 && await workouts.AttachEarlierCardioAsync(userId, live.Date) is { } attached)
            cardio = cardio with { Points = attached };

        await UpdateAsync(userId, l => l.EndedAt = Now);
        signal?.Raise();
        var points = PointsCalculator.WorkoutPointsFor(new WorkoutRecord(live.Date, filled, total, live.IsVerified));
        return new LiveEndResult(true, null, LiveWorkoutRules.Outcome(filled, total), filled, total, points,
            PointsCalculator.CardioPoints(cardioMinutes ?? 0), log with { Points = cardio.Points ?? log.Points });
    }

    /// <summary>"End workout": ends the session without logging. The sets stay. With half or more filled the workout
    /// is already logged and stays logged.</summary>
    public async Task<LiveEndResult> EndAsync(int userId)
    {
        if (await GetOpenAsync(userId) is not { } live)
            return new LiveEndResult(false, "This workout has ended.", LiveOutcome.NotCounted, 0, 0, 0, 0, null);
        await UpdateAsync(userId, l => l.EndedAt = Now);
        signal?.Raise();
        var outcome = live.Logged ? LiveWorkoutRules.Outcome(live.Status.Filled, live.Status.Total) : LiveOutcome.NotCounted;
        return new LiveEndResult(true, null, outcome, live.Status.Filled, live.Status.Total, 0, 0, null);
    }

    /// <summary>Warm-ups first, then working sets with their drops after them, each in the order logged: the card's
    /// chips.</summary>
    public static IReadOnlyList<SetEntry> Ordered(IEnumerable<SetEntry> sets)
    {
        var list = sets.OrderBy(s => s.SetNumber).ToList();
        return list.Where(s => s.Kind == SetKind.Warmup).Concat(list.Where(s => s.Kind != SetKind.Warmup)).ToList();
    }

    private async Task UpdateAsync(int userId, Action<LiveWorkout> change)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var open = await db.LiveWorkouts.FirstOrDefaultAsync(l => l.UserId == userId && l.EndedAt == null);
        if (open is null) return;
        change(open);
        open.LastActiveAt = Now;
        await db.SaveChangesAsync();
    }

    private async Task<LiveWorkoutInfo> InfoAsync(LiveWorkout l)
    {
        string dayName;
        bool logged;
        string? gymName = null;
        await using (var db = await dbFactory.CreateDbContextAsync())
        {
            dayName = l.SplitDayId is null ? PickedName
                : await db.SplitDays.Where(d => d.Id == l.SplitDayId).Select(d => d.Name).FirstOrDefaultAsync() ?? "Workout";
            logged = await db.WorkoutLogs.AnyAsync(w => w.UserId == l.UserId && w.Date == l.Date);
            if (l.VerifiedGymId is { } gymId) gymName = await db.Gyms.Where(g => g.Id == gymId).Select(g => g.Name).FirstOrDefaultAsync();
        }
        var picked = l.SplitDayId is null ? LiveWorkoutRules.ParseIds(l.ExerciseIds) : null;
        var exercises = await ExercisesAsync(l);
        var status = CheckInRule.Evaluate(exercises.Select(e => new CheckInExercise(e.ExerciseId, e.WorkingSets, e.TodaySets)));
        return new LiveWorkoutInfo(l.Id, l.Date, l.SplitDayId, dayName, l.StartedAt, l.LastActiveAt, l.CurrentExerciseId,
            LiveWorkoutRules.ParseIds(l.SkippedExerciseIds), exercises, status, logged, gymName is null ? null : l.VerifiedGymId, gymName,
            picked, await MinutesPerSetAsync(l));
    }

    /// <summary>The user's minutes per set from their earlier live workouts, for the time left (0.28.0). Workouts that
    /// stopped by themselves say nothing about the pace.</summary>
    private Task<double> MinutesPerSetAsync(LiveWorkout current) => MinutesPerSetAsync(current.UserId, current.Date);

    /// <summary>The user's minutes per set from their live workouts before <paramref name="today"/> (the Helper's
    /// estimate, 0.28.0); 3 until there are enough.</summary>
    public async Task<double> MinutesPerSetAsync(int userId, DateOnly today)
    {
        var current = new { UserId = userId, Date = today };
        await using var db = await dbFactory.CreateDbContextAsync();
        var past = await db.LiveWorkouts.AsNoTracking()
            .Where(w => w.UserId == current.UserId && w.Date != current.Date && w.EndedAt != null && w.AutoStop == null)
            .OrderByDescending(w => w.StartedAt).Take(3 * TimeLeftRules.WorkoutsUsed).ToListAsync();
        if (past.Count < TimeLeftRules.WorkoutsNeeded) return TimeLeftRules.DefaultMinutesPerSet;
        var dates = past.Select(w => w.Date).Distinct().ToList();
        // A day with a session that stopped by itself is left out whole: its sets can't be told apart from the others'
        var stopped = await db.LiveWorkouts.Where(w => w.UserId == current.UserId && w.AutoStop != null && dates.Contains(w.Date))
            .Select(w => w.Date).ToListAsync();
        var sets = (await db.SetLogs.AsNoTracking()
                .Where(s => s.UserId == current.UserId && dates.Contains(s.Date) && s.Kind != SetKind.Drop && s.Reps >= 1)
                .Select(s => s.Date).ToListAsync())
            .GroupBy(d => d).ToDictionary(g => g.Key, g => g.Count());
        // One entry a day: a day's sets are shared by all its sessions
        return TimeLeftRules.MinutesPerSet(past.Where(w => !stopped.Contains(w.Date)).GroupBy(w => w.Date).Select(g => (
            TimeSpan.FromTicks(g.Sum(w => (w.EndedAt!.Value - w.StartedAt).Ticks)), sets.GetValueOrDefault(g.Key))));
    }

    /// <summary>The session's exercises with today's sets: its split day's, or the hand-picked ones (0.18.1).</summary>
    private Task<IReadOnlyList<CheckInExerciseInfo>> ExercisesAsync(LiveWorkout l) =>
        l.SplitDayId is { } dayId
            ? workouts.GetDayExercisesAsync(l.UserId, dayId, l.Date)
            : workouts.GetPickedExercisesAsync(l.UserId, LiveWorkoutRules.ParseIds(l.ExerciseIds), l.Date);

    /// <summary>The name a rest day's workout of hand-picked exercises goes by on the card.</summary>
    public const string PickedName = "Extra workout";

    // ===== Verified at gym (18c) =====

    /// <summary>
    /// Checks one fix from the phone against the user's gyms that have a position (<see cref="GymProximity"/>): every
    /// active gym in the local database, so the cached OpenStreetMap gyms of their cities and their own custom gyms. No
    /// lookup around the position, which would send it to OpenStreetMap. Found: the session is verified at that gym,
    /// and today's log too when it's already written. The fix itself is never stored. Returns the session as it is now.
    /// </summary>
    public async Task<LiveWorkoutInfo?> VerifyAsync(int userId, LocationFix fix)
    {
        if (await GetOpenAsync(userId) is not { } live) return null;
        if (live.IsVerified) return live;

        List<GymSpot> gyms;
        await using (var db = await dbFactory.CreateDbContextAsync())
            gyms = await GymService.Pickable(db, userId).Where(g => g.Latitude != null && g.Longitude != null)
                .Select(g => new GymSpot(g.Id, g.Name, g.Latitude!.Value, g.Longitude!.Value, g.OwnerUserId != null))
                .ToListAsync();
        if (GymProximity.Nearest(fix, gyms) is not { } gym) return live;

        await UpdateAsync(userId, l => l.VerifiedGymId = gym.GymId);
        if (live.Logged) await workouts.MarkVerifiedAsync(userId, gym.GymId, live.Date);
        return await GetOpenAsync(userId);
    }
}
