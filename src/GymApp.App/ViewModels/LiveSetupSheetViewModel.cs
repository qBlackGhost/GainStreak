using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymApp.Core;
using GymApp.Services;

namespace GymApp.App.ViewModels;

/// <summary>An exercise to set up: <see cref="IsBuiltIn"/> false for the user's own.</summary>
public record LiveSetupTarget(int ExerciseId, string Name, bool IsBuiltIn);

/// <summary>
/// The pop-up after choosing exercises to add to (or swap into) a live workout (0.29.0; a sheet from the bottom on phones,
/// opened through the shell's popup so back and a tap on the dimmed area close it and leave the picker as it was). One exercise
/// at a time with Next and Back: its warm-up and working sets (for today only) and the exercise's own settings, the rep range,
/// how weight is typed, one side at a time and the hint step. An exercise set up before shows what was chosen, with Keep
/// or Change. Nothing is saved or added before the last step. Before a rest day's workout (<c>startsWorkout</c>) the
/// subtitle and the last button speak of starting instead of adding.
/// </summary>
public partial class LiveSetupSheetViewModel : ViewModelBase
{
    private readonly LiveWorkoutService _live;
    private readonly SetService _sets;
    private readonly int _userId;
    private readonly int? _replacesId;
    private readonly string? _replacesName;
    private readonly bool _startsWorkout;
    private readonly IReadOnlyList<LiveSetupTarget> _targets;
    private readonly Func<IReadOnlyList<LiveSetupChoice>, Task> _done;
    private readonly Action _close;
    private readonly UnitSystem _units;
    private readonly List<StepState?> _steps;

    public LiveSetupSheetViewModel(LiveWorkoutService live, SetService sets, int userId, IReadOnlyList<LiveSetupTarget> targets,
        int? replacesId, string? replacesName, Func<IReadOnlyList<LiveSetupChoice>, Task> done, Action close,
        bool startsWorkout = false)
    {
        _startsWorkout = startsWorkout;
        _live = live;
        _sets = sets;
        _userId = userId;
        _targets = targets;
        _replacesId = replacesId;
        _replacesName = replacesName;
        _done = done;
        _close = close;
        _units = sets.UnitsFor(userId);
        _steps = targets.Select(_ => (StepState?)null).ToList();
        _ = ShowStepAsync(0);
    }

    /// <summary>Everything one exercise's step holds, kept when the user goes Back.</summary>
    private sealed class StepState
    {
        public required LiveSetupTarget Target { get; init; }
        public required LiveSetupSuggestion Suggestion { get; init; }
        public required RepSetting RepBefore { get; init; }
        public required BarSetting BarBefore { get; init; }
        public required bool OneSidedBefore { get; init; }
        public required RepRangeSheetViewModel Rep { get; init; }
        public required bool UsesBar { get; init; }
        public int Warmup { get; set; }
        public int Working { get; set; }
        public bool PerSide { get; set; }
        public string BarText { get; set; } = "";
        public bool OneSided { get; set; }
        public bool Changing { get; set; }
    }

    private StepState? _state;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowProgress), nameof(ProgressText), nameof(IsLast), nameof(CanGoBack), nameof(PrimaryText))]
    public partial int Index { get; set; }
    [ObservableProperty] public partial bool IsLoading { get; set; } = true;
    [ObservableProperty] public partial string? Error { get; set; }
    [ObservableProperty] public partial bool IsSaving { get; set; }

    public int Count => _targets.Count;
    public bool ShowProgress => Count > 1;
    public string ProgressText => $"{Index + 1} of {Count}";
    public bool IsLast => Index == Count - 1;
    public bool CanGoBack => Index > 0;
    public bool IsSwap => _replacesId is not null;

    public string Title => _state?.Target.Name ?? _targets[Index].Name;
    public string Subtitle => IsSwap ? $"Instead of {_replacesName}"
        : _startsWorkout ? "For today's workout" : "Added for today only";

    // ===== What the current step shows =====

    [ObservableProperty] public partial RepRangeSheetViewModel? Rep { get; set; }
    [ObservableProperty] public partial bool UsesBar { get; set; }
    [ObservableProperty] public partial int WarmupSets { get; set; }
    [ObservableProperty] public partial int WorkingSets { get; set; }
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsTotalMode), nameof(WeightModeIndex))]
    public partial bool IsPerSide { get; set; }
    [ObservableProperty] public partial string BarText { get; set; } = "";
    [ObservableProperty] public partial bool IsOneSided { get; set; }
    public bool IsTotalMode => !IsPerSide;
    public int WeightModeIndex => IsPerSide ? 1 : 0;
    public string WeightUnitText => Units.WeightUnit(_units);

    /// <summary>The remembered card (the exercise or the pair was set up before) instead of the controls.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowForm), nameof(PrimaryText), nameof(ShowChange))]
    public partial bool IsRemembered { get; set; }
    public bool ShowForm => !IsLoading && !IsRemembered;
    public bool ShowChange => IsRemembered;
    public string RememberedKicker => IsSwap ? "LAST TIME YOU SWAPPED THESE" : "LAST TIME YOU ADDED THIS";
    [ObservableProperty] public partial string SetsSummary { get; set; } = "";
    [ObservableProperty] public partial string DetailSummary { get; set; } = "";
    [ObservableProperty] public partial string HintSummary { get; set; } = "";

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(ShowForm));

    public string PrimaryText => IsRemembered && Count == 1 ? "Keep these"
        : !IsLast ? "Next"
        : IsSwap ? "Swap exercise"
        : _startsWorkout ? (Count == 1 ? "Start · 1 exercise" : $"Start · {Count} exercises")
        : Count == 1 ? "Add exercise" : $"Add {Count} exercises";

    private async Task ShowStepAsync(int index)
    {
        IsLoading = true;
        Index = index;
        try
        {
            _steps[index] ??= await LoadAsync(_targets[index]);
        }
        catch (Exception)
        {
            Error = "Could not open the settings.";
            return;
        }
        finally { IsLoading = false; }
        Bind(_steps[index]!);
    }

    private async Task<StepState> LoadAsync(LiveSetupTarget t)
    {
        var suggestion = await _live.GetSetupAsync(_userId, t.ExerciseId, _replacesId);
        var rep = await _sets.GetRepSettingAsync(_userId, t.ExerciseId);
        var usesBar = BarWeight.UsesBar(t.Name);
        var bar = usesBar ? await _sets.GetBarSettingAsync(_userId, t.ExerciseId) : BarSetting.Total;
        var oneSided = await _sets.IsOneSidedAsync(_userId, t.ExerciseId);
        return new StepState
        {
            Target = t,
            Suggestion = suggestion,
            RepBefore = rep,
            BarBefore = bar,
            OneSidedBefore = oneSided,
            UsesBar = usesBar,
            Rep = new RepRangeSheetViewModel(_sets, _userId, t.ExerciseId, t.IsBuiltIn, t.Name, rep, _ => { }, () => { }),
            Warmup = suggestion.WarmupSets,
            Working = suggestion.WorkingSets,
            PerSide = bar.PerSide,
            BarText = bar.BarKg is { } kg ? Units.BarNumber(kg, _units) : "",
            OneSided = oneSided,
            Changing = !suggestion.Remembered,
        };
    }

    private void Bind(StepState s)
    {
        _state = s;
        OnPropertyChanged(nameof(Title));
        Rep = s.Rep;
        UsesBar = s.UsesBar;
        WarmupSets = s.Warmup;
        WorkingSets = s.Working;
        IsPerSide = s.PerSide;
        BarText = s.BarText;
        IsOneSided = s.OneSided;
        IsRemembered = !s.Changing;
        Error = null;
        RefreshSummary(s);
    }

    private void RefreshSummary(StepState s)
    {
        SetsSummary = s.Warmup > 0 ? $"{s.Warmup} warm-up · {s.Working} working" : $"{s.Working} working";
        var rep = s.RepBefore.InUse is { } range ? $"{range.Text} reps" : "No rep range";
        var weight = !s.UsesBar ? null
            : s.BarBefore.PerSide ? (s.BarBefore.BarKg is { } kg ? $"Per side + {Units.BarNumber(kg, _units)} {WeightUnitText} bar" : "Per side") : "Total";
        DetailSummary = weight is null ? rep : $"{rep} · {weight}";
        HintSummary = (s.OneSidedBefore ? "One side at a time" : "Both sides together")
            + $" · hint step {Units.LiftText(s.RepBefore.StepKg ?? WeightHint.DefaultStepKg(s.Target.ExerciseId, s.Target.IsBuiltIn, s.Target.Name, _units), _units)}";
    }

    // Copies the controls into the step before leaving it
    private void Capture()
    {
        if (_state is not { } s) return;
        s.Warmup = WarmupSets;
        s.Working = WorkingSets;
        s.PerSide = IsPerSide;
        s.BarText = BarText;
        s.OneSided = IsOneSided;
    }

    // ===== Controls =====

    [RelayCommand] private void FewerWarmup() { if (WarmupSets > 0) WarmupSets--; }
    [RelayCommand] private void MoreWarmup() { if (WarmupSets < DayExerciseService.MaxWarmupSets) WarmupSets++; }
    [RelayCommand] private void FewerWorking() { if (WorkingSets > 1) WorkingSets--; }
    [RelayCommand] private void MoreWorking() { if (WorkingSets < DayExerciseService.MaxWorkingSets) WorkingSets++; }
    [RelayCommand] private void SetTotalMode() => IsPerSide = false;
    [RelayCommand] private void SetPerSideMode() => IsPerSide = true;

    [RelayCommand]
    private void Change()
    {
        if (_state is not { } s) return;
        s.Changing = true;
        IsRemembered = false;
    }

    [RelayCommand]
    private async Task BackAsync()
    {
        if (!CanGoBack) return;
        Capture();
        await ShowStepAsync(Index - 1);
    }

    [RelayCommand] private void Close() => _close();

    [RelayCommand]
    private async Task NextAsync()
    {
        if (IsSaving || IsLoading || _state is null) return;
        Capture();
        Error = null;
        if (!IsLast) { await ShowStepAsync(Index + 1); return; }
        IsSaving = true;
        try
        {
            var choices = new List<LiveSetupChoice>();
            foreach (var s in _steps.OfType<StepState>())
            {
                if (!await SaveSettingsAsync(s)) return;
                choices.Add(new LiveSetupChoice(s.Target.ExerciseId, s.Warmup, s.Working, _replacesId));
            }
            await _done(choices);
        }
        catch (Exception) { Error = "Could not save the settings."; }
        finally { IsSaving = false; }
    }

    // Only what the user changed is written, so an untouched exercise keeps following the defaults
    private async Task<bool> SaveSettingsAsync(StepState s)
    {
        var rep = s.Rep.BuildSetting();
        if (rep != s.RepBefore)
        {
            var r = await _sets.SaveRepSettingAsync(_userId, s.Target.ExerciseId, rep);
            if (!r.Success) return Fail(r.Error);
        }
        if (s.UsesBar)
        {
            double? bar = Units.TryParseLift(s.BarText, _units, out var kg) ? kg : null;
            if (!string.IsNullOrWhiteSpace(s.BarText) && bar is null) return Fail("The bar weight isn't a number.");
            var setting = new BarSetting(s.PerSide, bar);
            if (setting != s.BarBefore)
            {
                var r = await _sets.SaveBarSettingAsync(_userId, s.Target.ExerciseId, setting);
                if (!r.Success) return Fail(r.Error);
            }
        }
        if (s.OneSided != s.OneSidedBefore)
        {
            var r = await _sets.SaveOneSidedAsync(_userId, s.Target.ExerciseId, s.OneSided);
            if (!r.Success) return Fail(r.Error);
        }
        return true;

        bool Fail(string? error) { Error = error ?? "Could not save the settings."; return false; }
    }
}
