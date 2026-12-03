using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymApp.Core;
using GymApp.Services;

namespace GymApp.App.ViewModels;

/// <summary>A chip of step 1: a preset (Push, Upper...) or one muscle.</summary>
public partial class HelperChipViewModel(HelperSheetViewModel owner, string label, FocusPreset? preset, Muscle? muscle) : ObservableObject
{
    public string Label { get; } = label;
    public FocusPreset? Preset { get; } = preset;
    public Muscle? Muscle { get; } = muscle;
    [ObservableProperty] public partial bool IsSelected { get; set; }
    [RelayCommand] private void Toggle() => owner.Toggle(this);
}

/// <summary>A choice of step 2: minutes, or null for No limit.</summary>
public partial class HelperTimeViewModel(HelperSheetViewModel owner, int? minutes) : ObservableObject
{
    public int? Minutes { get; } = minutes;
    public string Label => Minutes is { } m ? $"{m} min" : "No limit";
    public string? Line => Minutes is null ? $"A full session, up to {WorkoutBuilder.MostNoLimit} exercises" : null;
    public bool HasLine => Line is not null;
    [ObservableProperty] public partial bool IsSelected { get; set; }
    [RelayCommand] private void Pick() => owner.PickTime(this);
}

/// <summary>One exercise of a built list: "3 sets × 8–12 reps", swap and remove.</summary>
public partial class HelperRowViewModel(HelperSheetViewModel owner, int exerciseId, string name, string group, bool? compound) : ObservableObject
{
    public int ExerciseId { get; } = exerciseId;
    public string Name { get; } = name;
    /// <summary>The muscle group's name ("Custom" for the user's own), where the swap picker opens.</summary>
    public string Group { get; } = group;
    public bool? Compound { get; } = compound;
    [ObservableProperty] public partial int Number { get; set; }
    [ObservableProperty] public partial string RepsText { get; set; } = "";
    public string SwapName => $"Swap {Name}";
    public string RemoveName => $"Remove {Name}";
    [RelayCommand] private Task Swap() => owner.SwapAsync(this);
    [RelayCommand] private void Remove() => owner.Remove(this);
}

/// <summary>A muscle's count on the suggestions view ("Back 3"); a zero is dimmed.</summary>
public record HelperCountViewModel(string Text, bool IsZero);

/// <summary>A suggested addition: "+ Add" puts it at the end of the day with 3 working sets.</summary>
public partial class HelperSuggestionViewModel(HelperSheetViewModel owner, Suggestion suggestion, string dayName) : ObservableObject
{
    public Suggestion Suggestion { get; } = suggestion;
    public string Name => Suggestion.Exercise.Name;
    public string AddName => $"Add {Name}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Reason), nameof(CanAdd))]
    public partial bool IsAdded { get; set; }

    public string Reason => IsAdded ? $"Added to {dayName}" : Suggestion.Reason;
    public bool CanAdd => !IsAdded;
    [RelayCommand] private Task Add() => owner.AddSuggestionAsync(this);
}

/// <summary>
/// The Helper (0.28.0, backlog 5d; sections 1–3 of docs/mockups/PHASE_28_beginner_help.html), a sheet from the day
/// page's wand chip, phones only. A day with exercises opens on the suggestions; an empty one on three steps (muscles,
/// time, rep range) and then a built list to change and save to the day, or on a rest day to start once. The rules are
/// <see cref="WorkoutBuilder"/>'s. Back closes the swap picker, then steps back; the shell closes the sheet after that.
/// </summary>
public partial class HelperSheetViewModel : ViewModelBase, IClosesOnBack
{
    private readonly WorkoutBuilderService _builder;
    private readonly WorkoutService _workouts;
    private readonly int _userId, _dayId;
    private readonly Func<Task> _changed;
    private readonly Action _close;
    private readonly Func<IReadOnlyList<int>, Task> _startToday;
    private readonly Random _random;
    private HelperData? _data;
    private BuilderReps _reps = BuilderReps.Recommended;
    private IReadOnlyList<PickableExercise>? _choices;
    private bool _openedOnSuggestions;
    private BuilderFocus? _suggestFocus;

    /// <param name="changed">After the day's list changed (a suggestion added, a list saved): the day page reloads.</param>
    /// <param name="startToday">"Start today only": starts the one-off workout of these exercises, as Home does.</param>
    /// <param name="random">The Helper's chance (tests pass a seeded one).</param>
    public HelperSheetViewModel(WorkoutBuilderService builder, WorkoutService workouts, int userId, int splitDayId, string dayName,
        Func<Task> changed, Action close, Func<IReadOnlyList<int>, Task> startToday, Random? random = null)
    {
        _builder = builder;
        _workouts = workouts;
        _userId = userId;
        _dayId = splitDayId;
        DayName = dayName;
        _changed = changed;
        _close = close;
        _startToday = startToday;
        _random = random ?? new Random();
        Presets = Enum.GetValues<FocusPreset>().Select(p => new HelperChipViewModel(this, WorkoutBuilder.PresetName(p), p, null)).ToList();
        MuscleChips = Enum.GetValues<Muscle>().Select(m => new HelperChipViewModel(this, m.ToString(), null, m)).ToList();
        Times = WorkoutBuilder.TimeChoices.Select(m => (int?)m).Append(null).Select(m => new HelperTimeViewModel(this, m)).ToList();
        PickTime(Times.First(t => t.Minutes == WorkoutBuilder.DefaultMinutes));
        Picker = new RepRangePickerViewModel(compound: true, RepRanges.Recommended.Reps);
        ApplyFocus(WorkoutBuilder.FocusFromName(dayName));
    }

    public string DayName { get; }

    /// <summary>Loads the day: with exercises the suggestions, else step 1. Call once after creating.</summary>
    public async Task LoadAsync()
    {
        try
        {
            _data = await _builder.LoadAsync(_userId, _dayId);
            Picker = new RepRangePickerViewModel(compound: true, _data.DefaultRange ?? _data.LastRange ?? RepRanges.Recommended.Reps);
            DayCount = _data.Day.Count;
            CanStartToday = _data.CanStartToday;
            if (_data.Day.Count > 0)
            {
                _openedOnSuggestions = true;
                ShowSuggestions(_data.Day);
                Page = HelperPage.Suggestions;
            }
            else Page = HelperPage.Muscles;
        }
        catch (Exception) { Error = "Could not load the Helper."; }
    }

    // ===== Pages =====

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoading), nameof(IsSuggestions), nameof(IsSteps), nameof(IsMuscles), nameof(IsTime), nameof(IsReps),
        nameof(IsResult), nameof(Kicker), nameof(Title), nameof(Dot2), nameof(Dot3), nameof(NextLabel))]
    public partial HelperPage Page { get; set; } = HelperPage.Loading;

    public bool IsLoading => Page == HelperPage.Loading;
    public bool IsSuggestions => Page == HelperPage.Suggestions;
    public bool IsSteps => Page is HelperPage.Muscles or HelperPage.Time or HelperPage.Reps;
    public bool IsMuscles => Page == HelperPage.Muscles;
    public bool IsTime => Page == HelperPage.Time;
    public bool IsReps => Page == HelperPage.Reps;
    public bool IsResult => Page == HelperPage.Result;
    public bool Dot2 => Page is HelperPage.Time or HelperPage.Reps;
    public bool Dot3 => Page == HelperPage.Reps;
    public string NextLabel => IsReps ? "Build workout" : "Next";

    public string Kicker => Page switch
    {
        HelperPage.Muscles => "Step 1 of 3",
        HelperPage.Time => "Step 2 of 3",
        HelperPage.Reps => "Step 3 of 3",
        HelperPage.Result => $"{Focus?.Name ?? DayName} · {(SelectedTime?.Minutes is null ? "No limit" : $"{_reps.Range.Text} reps")}",
        _ => DayName,
    };

    public string Title => Page switch
    {
        HelperPage.Muscles => "Which muscles?",
        HelperPage.Time => "How long have you got?",
        HelperPage.Reps => "How many reps?",
        HelperPage.Result => "Your workout",
        _ => "Helper",
    };

    [ObservableProperty] public partial string? Error { get; set; }
    [ObservableProperty] public partial bool IsBusy { get; set; }

    [RelayCommand] private void Close() => _close();

    /// <summary>Back: the swap picker first, then a step back (step 1 goes back to the suggestions it came from).</summary>
    public bool CloseOnBack()
    {
        if (SwapPicker is not null) { SwapPicker = null; return true; }
        switch (Page)
        {
            case HelperPage.Time: Page = HelperPage.Muscles; return true;
            case HelperPage.Reps: Page = HelperPage.Time; return true;
            case HelperPage.Muscles when _openedOnSuggestions: Page = HelperPage.Suggestions; return true;
            default: return false;
        }
    }

    [RelayCommand] private void Back() { if (!CloseOnBack()) _close(); }

    [RelayCommand(CanExecute = nameof(CanNext))]
    private async Task NextAsync()
    {
        Error = null;
        switch (Page)
        {
            case HelperPage.Muscles: Page = HelperPage.Time; break;
            case HelperPage.Time: Page = HelperPage.Reps; break;
            case HelperPage.Reps: await BuildAsync(); break;
        }
    }

    private bool CanNext() => Page != HelperPage.Muscles || Focus is not null;

    // ===== Step 1: muscles =====

    public IReadOnlyList<HelperChipViewModel> Presets { get; }
    public IReadOnlyList<HelperChipViewModel> MuscleChips { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    public partial BuilderFocus? Focus { get; private set; }

    /// <summary>A preset replaces everything; a muscle clears the preset and toggles itself.</summary>
    public void Toggle(HelperChipViewModel chip)
    {
        if (chip.Preset is { } p) { ApplyFocus(chip.IsSelected ? null : BuilderFocus.Of(p)); return; }
        var muscles = MuscleChips.Where(c => c.IsSelected).Select(c => c.Muscle!.Value).ToList();
        if (Focus?.Preset is not null) muscles.Clear();
        if (chip.IsSelected) muscles.Remove(chip.Muscle!.Value); else muscles.Add(chip.Muscle!.Value);
        ApplyFocus(BuilderFocus.OfMuscles(muscles));
    }

    private void ApplyFocus(BuilderFocus? focus)
    {
        Focus = focus;
        foreach (var c in Presets) c.IsSelected = focus?.Preset == c.Preset && c.Preset is not null;
        foreach (var c in MuscleChips) c.IsSelected = focus is { Preset: null } && focus.Muscles.Contains(c.Muscle!.Value);
    }

    // ===== Step 2: time =====

    public IReadOnlyList<HelperTimeViewModel> Times { get; }
    [ObservableProperty] public partial HelperTimeViewModel? SelectedTime { get; private set; }

    public void PickTime(HelperTimeViewModel time)
    {
        SelectedTime = time;
        foreach (var t in Times) t.IsSelected = t == time;
    }

    // ===== Step 3: rep range =====

    [ObservableProperty] public partial RepRangePickerViewModel Picker { get; private set; }

    private BuilderReps PickedReps() => Picker.Selected is { } g ? new BuilderReps(g, g.Reps)
        : new BuilderReps(null, Picker.Range ?? RepRanges.Recommended.Reps);

    // ===== The result =====

    public ObservableCollection<HelperRowViewModel> Rows { get; } = new();

    [ObservableProperty] public partial string SummaryText { get; private set; } = "";
    [ObservableProperty] public partial string? ShortNote { get; private set; }
    public bool HasShortNote => ShortNote is not null;
    partial void OnShortNoteChanged(string? value) => OnPropertyChanged(nameof(HasShortNote));
    public bool IsNoLimit => SelectedTime?.Minutes is null;

    /// <summary>How many exercises the day has now: with any, the Add / Replace switch shows.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasExistingList), nameof(ModeQuestion), nameof(SaveLabel))]
    public partial int DayCount { get; private set; }

    public bool HasExistingList => DayCount > 0;
    public string ModeQuestion => $"{DayName} already has {DayCount}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAddMode), nameof(SaveLabel), nameof(ModeIndex))]
    public partial bool IsReplace { get; set; }

    public bool IsAddMode => !IsReplace;
    public int ModeIndex => IsReplace ? 1 : 0;
    public string SaveLabel => HasExistingList && !IsReplace ? $"Add to {DayName}" : $"Save to {DayName}";

    [RelayCommand] private void AddMode() => IsReplace = false;
    [RelayCommand] private void ReplaceMode() => IsReplace = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowStartToday))]
    public partial bool CanStartToday { get; private set; }

    public bool ShowStartToday => CanStartToday && IsResult;
    partial void OnPageChanged(HelperPage value) => OnPropertyChanged(nameof(ShowStartToday));

    public bool HasRows => Rows.Count > 0;

    private async Task BuildAsync()
    {
        if (_data is null || Focus is null) return;
        _reps = PickedReps();
        try { await _builder.RememberAsync(_userId, _reps.Range); }
        catch (Exception) { /* only the next start's preselection */ }
        Draw();
        Page = HelperPage.Result;
    }

    private void Draw()
    {
        var built = WorkoutBuilder.Build(_data!.Candidates, Focus!, SelectedTime?.Minutes, _data.MinutesPerSet, _data.Recent, _random);
        Rows.Clear();
        foreach (var e in built.Exercises) Rows.Add(new HelperRowViewModel(this, e.Id, e.Name, e.Muscle.ToString(), e.Compound));
        ShortNote = built.ShortNote;
        RowsChanged();
    }

    private void RowsChanged()
    {
        for (var i = 0; i < Rows.Count; i++)
        {
            Rows[i].Number = i + 1;
            // An exercise with a range of its own keeps it
            var own = _data?.OwnRanges.TryGetValue(Rows[i].ExerciseId, out var set) == true ? set : (RepRange?)null;
            Rows[i].RepsText = $"{WorkoutBuilder.SetsPerExercise} sets × {(own ?? _reps.For(Rows[i].Compound)).Text} reps" +
                               (own is null ? "" : " · yours");
        }
        SummaryText = WorkoutBuilder.SummaryText(Rows.Count, _data?.MinutesPerSet ?? TimeLeftRules.DefaultMinutesPerSet);
        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(IsNoLimit));
        SaveCommand.NotifyCanExecuteChanged();
        StartTodayCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand] private void Shuffle() { if (_data is not null && Focus is not null) Draw(); }

    public void Remove(HelperRowViewModel row)
    {
        Rows.Remove(row);
        RowsChanged();
    }

    // ===== Swap: the quick swap picker, over the list =====

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSwapping))]
    public partial RestDayPickerViewModel? SwapPicker { get; private set; }

    public bool IsSwapping => SwapPicker is not null;

    public async Task SwapAsync(HelperRowViewModel row)
    {
        try
        {
            _choices ??= await _workouts.GetPickerChoicesAsync(_userId);
            var inList = Rows.Select(r => r.ExerciseId).ToHashSet();
            SwapPicker = RestDayPickerViewModel.ForListSwap(_choices, row.Name, row.Group, inList, id =>
            {
                Replace(row, id);
                return Task.CompletedTask;
            }, () => SwapPicker = null);
        }
        catch (Exception) { Error = "Could not load the exercises."; }
    }

    private void Replace(HelperRowViewModel row, int exerciseId)
    {
        SwapPicker = null;
        var i = Rows.IndexOf(row);
        if (i < 0 || _choices?.FirstOrDefault(c => c.ExerciseId == exerciseId) is not { } pick) return;
        if (Rows.Any(r => r.ExerciseId == exerciseId)) return;
        var builtIn = pick.Group != "Custom";
        Rows[i] = new HelperRowViewModel(this, pick.ExerciseId, pick.Name, pick.Group, ExerciseGuide.For(pick.ExerciseId, builtIn)?.Compound);
        RowsChanged();
    }

    // ===== Save / Start today only =====

    private IReadOnlyList<int> Ids => Rows.Select(r => r.ExerciseId).ToList();

    [RelayCommand(CanExecute = nameof(HasRows))]
    private async Task SaveAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            var mode = HasExistingList && !IsReplace ? CopyMode.Append : CopyMode.Replace;
            var r = await _builder.SaveAsync(_userId, _dayId, Ids, mode, _reps);
            if (!r.Success) { Error = r.Error; return; }
            Error = null;
            await _changed();
            _close();
        }
        catch (Exception) { Error = "Could not save the workout."; }
        finally { IsBusy = false; }
    }

    [RelayCommand(CanExecute = nameof(HasRows))]
    private async Task StartTodayAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        try
        {
            if (await _builder.PrepareStartTodayAsync(_userId, Ids, _reps) is { } error) { Error = error; return; }
            Error = null;
            _close();
            await _startToday(Ids);
        }
        catch (Exception) { Error = "Could not start the workout."; }
        finally { IsBusy = false; }
    }

    // ===== Suggestions (a day with exercises) =====

    public ObservableCollection<HelperCountViewModel> Counts { get; } = new();
    public ObservableCollection<HelperSuggestionViewModel> Suggestions { get; } = new();

    [ObservableProperty] public partial bool IsComplete { get; private set; }
    public string CompleteTitle => WorkoutBuilder.CompleteTitle(DayName);
    [ObservableProperty] public partial string CompleteLine { get; private set; } = "";

    private void ShowSuggestions(IReadOnlyList<DayItem> day)
    {
        _suggestFocus = WorkoutBuilder.FocusFromName(DayName) ?? BuilderFocus.OfMuscles(day.Select(d => d.Muscle));
        var s = WorkoutBuilder.Suggest(_data!.Candidates, _suggestFocus, day, _data.MinutesPerSet, _data.Recent, _random);
        ShowCounts(s.Counts);
        Suggestions.Clear();
        foreach (var item in s.Items) Suggestions.Add(new HelperSuggestionViewModel(this, item, DayName));
        IsComplete = s.IsComplete;
        CompleteLine = WorkoutBuilder.CompleteLine(s);
    }

    private void ShowCounts(IReadOnlyList<MuscleCount> counts)
    {
        Counts.Clear();
        foreach (var c in counts) Counts.Add(new HelperCountViewModel(c.Text, c.Count == 0));
    }

    /// <summary>"+ Add": appended with 3 working sets; the counts update, the sheet stays open.</summary>
    public async Task AddSuggestionAsync(HelperSuggestionViewModel item)
    {
        if (item.IsAdded || IsBusy) return;
        IsBusy = true;
        try
        {
            var r = await _builder.AddAsync(_userId, _dayId, item.Suggestion.Exercise.Id);
            if (!r.Success) { Error = r.Error; return; }
            Error = null;
            item.IsAdded = true;
            var day = await _builder.GetDayAsync(_userId, _dayId);
            DayCount = day.Count;
            if (_suggestFocus is { } focus) ShowCounts(focus.Muscles.Select(m => new MuscleCount(m, day.Count(d => d.Muscle == m))).ToList());
            await _changed();
        }
        catch (Exception) { Error = "Could not add the exercise."; }
        finally { IsBusy = false; }
    }

    /// <summary>"Build a new list instead": the three steps.</summary>
    [RelayCommand] private void BuildNew() { Error = null; Page = HelperPage.Muscles; }
}

public enum HelperPage { Loading, Suggestions, Muscles, Time, Reps, Result }
