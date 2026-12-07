using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymApp.Core;
using GymApp.Services;

namespace GymApp.App.ViewModels;

/// <summary>One kg/reps row in the check-in popup. Text, so half-typed values never break anything.</summary>
public partial class CheckInSetRowViewModel : ObservableObject
{
    private readonly CheckInViewModel _owner;

    public CheckInSetRowViewModel(CheckInViewModel owner, SetKind kind, int number, string weightText, string repsText,
                                  SetEntry? previous, SetEntry? saved = null)
    {
        _owner = owner;
        Kind = kind;
        // One side at a time (0.28.0): the sheet shows the counted reps; the sides stay while those are unchanged
        if (saved is { Left: { } l, Right: { } r }) _sides = (saved.Reps, l, r);
        // A drop (0.28.0) carries the number of the working set it follows
        Label = kind switch { SetKind.Warmup => $"Warm-up {number}", SetKind.Drop => $"Drop after set {number}", _ => $"Set {number}" };
        Tag = kind switch { SetKind.Warmup => "W", SetKind.Drop => "↓", _ => number.ToString(CultureInfo.InvariantCulture) };
        WeightText = weightText;
        RepsText = repsText;
        WeightHint = previous is null ? "—" : Units.LiftNumber(previous.WeightKg, _owner?.Units ?? UnitSystem.Metric);
        RepsHint = previous is null ? "—" : previous.Reps.ToString(CultureInfo.InvariantCulture);
        IsComplete = ToInput() is not null;
    }

    public SetKind Kind { get; }
    private readonly (int Reps, int Left, int Right)? _sides;
    public string Label { get; }
    /// <summary>The chip's label: "W" for a warm-up, "↓" for a drop, the set number for a working set.</summary>
    public string Tag { get; }
    public bool IsWarmup => Kind == SetKind.Warmup;

    /// <summary>Placeholders: the same set from the previous workout, only a suggestion until "Fill from previous workout".</summary>
    public string WeightHint { get; }
    /// <summary>" kg ×" or " lb ×", after the weight box.</summary>
    public string UnitTimes => $" {Units.WeightUnit(_owner?.Units ?? UnitSystem.Metric)} ×";
    public string WeightName => $"{Label} {Units.WeightUnit(_owner?.Units ?? UnitSystem.Metric)}";
    public string RepsHint { get; }

    [ObservableProperty] public partial string WeightText { get; set; } = "";
    [ObservableProperty] public partial string RepsText { get; set; } = "";

    /// <summary>Both kg and reps are valid: the chip turns solid.</summary>
    [ObservableProperty] public partial bool IsComplete { get; set; }

    partial void OnWeightTextChanged(string value) => Changed();
    partial void OnRepsTextChanged(string value) => Changed();

    private void Changed()
    {
        IsComplete = ToInput() is not null;
        _owner.RowChanged();
    }

    public bool IsEmpty => string.IsNullOrWhiteSpace(WeightText) && string.IsNullOrWhiteSpace(RepsText);

    /// <summary>The set, when both kg and reps are valid.</summary>
    public SetInput? ToInput() =>
        Units.TryParseLift(WeightText, _owner?.Units ?? UnitSystem.Metric, out var kg) && NumberParsing.TryParseReps(RepsText, out var reps)
            ? _sides is { } x && x.Reps == reps ? new SetInput(Kind, reps, kg, x.Left, x.Right) : new SetInput(Kind, reps, kg)
            : null;
}

/// <summary>One exercise in the check-in popup, with a row per planned set.</summary>
public partial class CheckInExerciseViewModel : ObservableObject
{
    private readonly CheckInViewModel _owner;

    public CheckInExerciseViewModel(CheckInViewModel owner, CheckInExerciseInfo info)
    {
        _owner = owner;
        ExerciseId = info.ExerciseId;
        Name = info.Name;
        WorkingSets = info.WorkingSets;
        PlanSummary = info.WarmupSets > 0
            ? $"{info.WarmupSets} warm-up + {info.WorkingSets} working"
            : $"{info.WorkingSets} working";
        _lastSession = info.LastSession;
        LastSessionText = LastSessionSummary(info.LastSession, _owner?.Units ?? UnitSystem.Metric);
        var top = info.LastSession.FirstOrDefault(x => x.Kind == SetKind.Working) ?? info.LastSession.FirstOrDefault();
        SubText = top is null ? PlanSummary : $"{PlanSummary} · last {Units.LiftNumber(top.WeightKg, _owner?.Units ?? UnitSystem.Metric)} × {top.Reps}";
        Fill(info.TodaySets.Count > 0 ? info.TodaySets : null, info.WarmupSets, info.WorkingSets);
    }

    public int ExerciseId { get; }
    public string Name { get; }
    public int WorkingSets { get; }
    public string PlanSummary { get; }
    /// <summary>"1 warm-up + 3 working · last 60 × 8", under the name.</summary>
    public string SubText { get; }
    public ObservableCollection<CheckInSetRowViewModel> Rows { get; } = new();

    private readonly IReadOnlyList<SetEntry> _lastSession;

    /// <summary>"Last time (12 Oct): warm-up 20×10 | 60×8 · 60×8" (kg×reps), or null with no earlier session.</summary>
    public string? LastSessionText { get; }
    public bool HasLastSession => LastSessionText is not null;

    internal static string? LastSessionSummary(IReadOnlyList<SetEntry> sets, UnitSystem units = UnitSystem.Metric)
    {
        if (sets.Count == 0) return null;
        string Set(SetEntry s) => $"{Units.LiftNumber(s.WeightKg, units)}×{PerHand.Reps(s.Reps, s.Left, s.Right)}";
        var warmups = sets.Where(s => s.Kind == SetKind.Warmup).Select(Set).ToList();
        var working = sets.Where(s => s.Kind != SetKind.Warmup).OrderBy(s => s.SetNumber)
            .Select(s => s.Kind == SetKind.Drop ? "↓" + Set(s) : Set(s)).ToList();
        var parts = new List<string>();
        if (warmups.Count > 0) parts.Add("warm-up " + string.Join(" · ", warmups));
        if (working.Count > 0) parts.Add(string.Join(" · ", working));
        return $"Last time ({sets[0].Date.ToString("d MMM", CultureInfo.InvariantCulture)}): {string.Join(" | ", parts)}";
    }

    [ObservableProperty] public partial bool IsFilled { get; set; }
    partial void OnIsFilledChanged(bool value) => OnPropertyChanged(nameof(ShowUseLast));

    /// <summary>"Use last time" until the exercise is filled; then a "Filled" badge takes its place.</summary>
    public bool ShowUseLast => HasLastSession && !IsFilled;
    [ObservableProperty] public partial string? Info { get; set; }

    /// <summary>Rows from <paramref name="sets"/> when given (today's or last time's), padded to the plan;
    /// otherwise empty rows following the plan.</summary>
    internal void Fill(IReadOnlyList<SetEntry>? sets, int warmupSets, int workingSets)
    {
        var warmups = sets?.Where(s => s.Kind == SetKind.Warmup).ToList() ?? [];
        // Working sets, each with the drops logged after it (0.28.0), kept as drop rows under it
        var working = new List<SetEntry>();
        var drops = new List<List<SetEntry>>();
        foreach (var s in (sets ?? []).Where(s => s.Kind != SetKind.Warmup).OrderBy(s => s.SetNumber))
        {
            if (s.Kind == SetKind.Working) { working.Add(s); drops.Add([]); }
            else if (working.Count > 0) drops[^1].Add(s);
        }

        Rows.Clear();
        for (var i = 0; i < Math.Max(warmupSets, warmups.Count); i++)
            Rows.Add(Row(SetKind.Warmup, i, warmups));
        for (var i = 0; i < Math.Max(workingSets, working.Count); i++)
        {
            Rows.Add(Row(SetKind.Working, i, working));
            foreach (var d in i < drops.Count ? drops[i] : [])
                Rows.Add(new(_owner, SetKind.Drop, i + 1, Units.LiftNumber(d.WeightKg, _owner?.Units ?? UnitSystem.Metric),
                    d.Reps.ToString(CultureInfo.InvariantCulture), null, d));
        }
    }

    private CheckInSetRowViewModel Row(SetKind kind, int i, List<SetEntry> sets)
    {
        // The same set last time (n-th warm-up or n-th working set), shown as the placeholder
        var previous = _lastSession.Where(s => s.Kind == kind).ElementAtOrDefault(i);
        return i < sets.Count
            ? new(_owner, kind, i + 1, Units.LiftNumber(sets[i].WeightKg, _owner?.Units ?? UnitSystem.Metric), sets[i].Reps.ToString(CultureInfo.InvariantCulture), previous,
                sets[i])
            : new(_owner, kind, i + 1, "", "", previous);
    }

    /// <summary>The fully filled rows, as the rule sees them.</summary>
    internal CheckInExercise ToRuleInput(DateOnly today) =>
        new(ExerciseId, WorkingSets, Rows.Select(r => r.ToInput()).OfType<SetInput>()
            .Select((s, i) => new SetEntry(today, i + 1, s.Kind, s.Reps, s.WeightKg)).ToList());

    [RelayCommand] private void FillFromPrevious() => _owner.Prefill(this, _lastSession);
}

/// <summary>
/// The "I went today" popup: kg and reps for today's exercises, then the check-in. The 50% rule itself lives in
/// <see cref="CheckInRule"/> (shown live here) and is enforced again by <see cref="WorkoutService.LogTodayAsync"/>.
/// </summary>
public partial class CheckInViewModel : ViewModelBase
{
    private readonly WorkoutService _workouts;
    private readonly SetService _sets;
    private readonly WorkoutMenuService _menu;
    private readonly Func<MainViewModel> _shell;
    private readonly int _userId;
    private readonly Action<LogResult> _logged;
    private readonly Action _closed;
    private DateOnly _today;
    private bool _loading;

    public CheckInViewModel(WorkoutService workouts, SetService sets, WorkoutMenuService menu, Func<MainViewModel> shell,
                            int userId, Action<LogResult> logged, Action closed)
    {
        _workouts = workouts;
        _sets = sets;
        Units = sets.UnitsFor(userId);
        _units = Units;
        _menu = menu;
        _shell = shell;
        _userId = userId;
        _logged = logged;
        _closed = closed;
        _ = LoadAsync(null);
    }

    /// <summary>The unit weights are typed and shown in (backlog 11); stored in kg.</summary>
    public UnitSystem Units { get; }
    private readonly UnitSystem _units;
    public string WeightUnit => GymApp.Core.Units.WeightUnit(Units);
    public ObservableCollection<CheckInExerciseViewModel> Exercises { get; } = new();
    public ObservableCollection<CheckInDay> PickableDays { get; } = new();

    [ObservableProperty] public partial string Title { get; set; } = "Check in";
    [ObservableProperty] public partial string Subtitle { get; set; } = "";
    [ObservableProperty] public partial bool IsLoaded { get; set; }
    [ObservableProperty] public partial bool HasExercises { get; set; }
    [ObservableProperty] public partial bool ShowDayPicker { get; set; }
    [ObservableProperty] public partial CheckInDay? PickedDay { get; set; }
    [ObservableProperty] public partial string? EmptyText { get; set; }
    [ObservableProperty] public partial bool CanOpenWorkouts { get; set; }
    [ObservableProperty] public partial bool CanOpenSplits { get; set; }
    [ObservableProperty] public partial string CounterText { get; set; } = "";
    [ObservableProperty] public partial bool CanLog { get; set; }
    [ObservableProperty] public partial bool IsSaving { get; set; }
    [ObservableProperty] public partial string? Error { get; set; }

    /// <summary>Optional cardio minutes under the exercises. Empty means none; it never blocks the check-in.</summary>
    [ObservableProperty] public partial string CardioText { get; set; } = "";
    [ObservableProperty] public partial string CardioHint { get; set; } = CardioHintFor(null);

    partial void OnCardioTextChanged(string value)
    {
        Error = null;
        CardioHint = CardioHintFor(ParseCardio(value, out var minutes) ? minutes : null);
    }

    /// <summary>"+2 pts" for 29 minutes, capped at +3; the rule itself while nothing valid is typed.</summary>
    internal static string CardioHintFor(int? minutes) => minutes switch
    {
        null or 0 => $"+1 pt for every {PointsCalculator.CardioMinutesPerPoint} minutes, up to +{PointsCalculator.MaxCardioPoints}",
        var m when PointsCalculator.CardioPoints(m.Value) is var p and > 0 =>
            $"+{p} pt{(p == 1 ? "" : "s")}{(p == PointsCalculator.MaxCardioPoints ? " (the most cardio can earn)" : "")}",
        _ => $"Under {PointsCalculator.CardioMinutesPerPoint} minutes earns no points"
    };

    /// <summary>Empty is valid (no cardio, 0); otherwise a whole number of minutes in range.</summary>
    internal static bool ParseCardio(string? text, out int minutes)
    {
        minutes = 0;
        if (string.IsNullOrWhiteSpace(text)) return true;
        return int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out minutes)
               && minutes <= PointsCalculator.MaxCardioMinutes;
    }

    private CheckInDay? _day;

    private async Task LoadAsync(int? splitDayId)
    {
        _loading = true;
        try
        {
            var info = await _workouts.GetCheckInAsync(_userId, splitDayId);
            _today = info.Date;
            _day = info.Day;

            PickableDays.Clear();
            foreach (var d in info.PickableDays) PickableDays.Add(d);
            ShowDayPicker = info.PlannedDay is null && PickableDays.Count > 0;
            PickedDay = ShowDayPicker ? PickableDays.FirstOrDefault(d => d.SplitDayId == info.Day?.SplitDayId) : null;

            Title = info.PlannedDay is { } planned ? $"Check in · {planned.Name}" : "Check in · Extra workout";
            Exercises.Clear();
            foreach (var e in info.Exercises) Exercises.Add(new CheckInExerciseViewModel(this, e));
            HasExercises = Exercises.Count > 0;

            // Nothing to fill in: point to where the workout gets built
            CanOpenSplits = !info.HasSplit;
            CanOpenWorkouts = info.HasSplit && !HasExercises;
            EmptyText = HasExercises ? null
                : !info.HasSplit ? "You haven't picked a split yet. Pick one, then build your workouts."
                : info.Day is { } day ? $"You haven't built a workout for {day.Name} yet."
                : "You haven't built any workouts yet.";

            Error = null;
            IsLoaded = true;
        }
        catch (Exception)
        {
            Error = "Could not load today's workout.";
        }
        finally
        {
            _loading = false;
        }
        Refresh();
    }

    // Rest day: switching the day reloads its exercises (anything typed for the old day is dropped)
    partial void OnPickedDayChanged(CheckInDay? value)
    {
        if (_loading || value is null || value.SplitDayId == _day?.SplitDayId) return;
        _ = LoadAsync(value.SplitDayId);
    }

    internal void RowChanged()
    {
        if (_loading) return;
        Error = null;
        Refresh();
    }

    private void Refresh()
    {
        foreach (var e in Exercises) e.IsFilled = CheckInRule.IsFilled(e.ToRuleInput(_today));
        var status = CheckInRule.Evaluate(Exercises.Select(e => e.ToRuleInput(_today)));
        CounterText = status.Total == 0 ? "" : $"{status.Filled} / {status.Required} needed";
        Subtitle = status.Total == 0 ? "Nothing to fill in yet."
            : $"Fill in at least {status.Required} of {status.Total} exercise{(status.Total == 1 ? "" : "s")} to log today.";
        CanLog = status.CanLog && !IsSaving;
    }

    internal void Prefill(CheckInExerciseViewModel exercise, IReadOnlyList<SetEntry> last)
    {
        if (last.Count == 0) { exercise.Info = "No previous workout to copy yet."; return; }

        _loading = true;
        var plannedWarmups = exercise.Rows.Count(r => r.Kind == SetKind.Warmup);
        exercise.Fill(last, plannedWarmups, exercise.WorkingSets);
        _loading = false;
        exercise.Info = null;
        Error = null;
        Refresh();
    }

    [RelayCommand]
    private async Task LogAsync()
    {
        if (!CanLog) return;

        // Check every row first, so nothing is saved when one is half filled
        var inputs = new List<(CheckInExerciseViewModel Exercise, List<SetInput> Sets)>();
        foreach (var e in Exercises)
        {
            var sets = new List<SetInput>();
            foreach (var row in e.Rows)
            {
                if (row.IsEmpty) continue;   // empty rows are skipped
                // A drop whose working set was left empty has nothing to follow, so it's left out too
                if (row.Kind == SetKind.Drop && (sets.Count == 0 || sets[^1].Kind == SetKind.Warmup)) continue;
                if (row.ToInput() is not { } set)
                {
                    Error = $"{e.Name}, {row.Label}: enter the weight (0 for bodyweight) and the number of reps.";
                    return;
                }
                sets.Add(set);
            }
            inputs.Add((e, sets));
        }

        if (!ParseCardio(CardioText, out var cardio))
        {
            Error = $"Cardio: enter whole minutes, up to {PointsCalculator.MaxCardioMinutes}, or leave it empty.";
            return;
        }

        IsSaving = true;
        CanLog = false;
        try
        {
            // Sets are saved even when the check-in fails: they're real training data
            foreach (var (e, sets) in inputs)
            {
                var saved = await _sets.SaveDayAsync(_userId, e.ExerciseId, sets);
                if (!saved.Success) { Error = $"{e.Name}: {saved.Error}"; return; }
            }

            var result = await _workouts.LogTodayAsync(_userId, _day?.SplitDayId, cardioMinutes: cardio);
            if (!result.Success) { Error = GymApp.Core.Units.AsUnit(result.Error, _units); return; }
            _logged(result);
        }
        catch (Exception)
        {
            Error = "Could not save your workout.";
        }
        finally
        {
            IsSaving = false;
            Refresh();
        }
    }

    [RelayCommand] private void Cancel() => _closed();

    [RelayCommand]
    private async Task OpenWorkoutsAsync()
    {
        try
        {
            var menu = await _menu.GetAsync(_userId);
            var day = menu?.Days.FirstOrDefault(d => d.SplitDayId == _day?.SplitDayId);
            if (menu is not null && day is not null) _shell().ShowDay(day, menu.SplitName);
            else _shell().ShowWorkouts();
        }
        catch (Exception)
        {
            _shell().ShowWorkouts();
        }
    }

    [RelayCommand] private void OpenSplits() => _shell().ShowSplits();
}
