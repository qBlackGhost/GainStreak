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

/// <summary>One exercise in the rest day's picker. The same instance stays through searches and filters, so a pick
/// isn't lost when the list changes.</summary>
public partial class RestDayPickItem(PickableExercise exercise, RestDayPickerViewModel owner) : ObservableObject
{
    public PickableExercise Exercise { get; } = exercise;
    public int ExerciseId => Exercise.ExerciseId;
    public string Name => Exercise.Name;
    public bool IsRecommended => RecommendedExercises.Contains(ExerciseId);
    /// <summary>"60 kg × 8", the top set of the last time; null if never done.</summary>
    public string? LastText => Exercise.LastText;
    public bool HasLast => Exercise.LastText is not null;

    [ObservableProperty] public partial bool IsSelected { get; set; }
    /// <summary>Quick swap (0.28.0): exercises already in today's workout are shown dimmed and can't be picked.</summary>
    public bool IsAvailable { get; init; } = true;
    public string? UnavailableNote => IsAvailable ? null : owner.UnavailableText;
    /// <summary>The tick box, only when picking several; last time's set only when it can be picked.</summary>
    public bool ShowBox => owner.IsMultiPick;
    public bool ShowLast => HasLast && IsAvailable;
    /// <summary>Add to today (0.29.0, backlog 5): two-line rows with the muscle under the name and a round tick.</summary>
    public string Muscle => Exercise.Group;
    public bool IsAddMode => owner.IsAddMode;

    [RelayCommand] private void Toggle() => owner.Toggle(this);
}

/// <param name="ShowTitle">False for "Today's muscles" (0.29.0, L9): the selected chip and "Today: Chest" already say it.</param>
public record RestDayPickGroup(string Name, IReadOnlyList<RestDayPickItem> Items, bool ShowTitle = true)
{
    public string Title => Name.ToUpperInvariant();
}

/// <summary>A chip above the list: Recent, All, or one muscle group ("Custom" for the user's own exercises).</summary>
public partial class RestDayPickFilter(string label, string? group, bool recent = false, bool today = false) : ObservableObject
{
    /// <summary>"Today's muscles" (0.29.0, Add to today): the muscles of today's workout, then ones not trained this week.</summary>
    public bool IsToday { get; } = today;
    public string Label { get; } = label;
    /// <summary>The muscle group shown, or null for Recent and All.</summary>
    public string? Group { get; } = group;
    public bool IsRecent { get; } = recent;

    [ObservableProperty] public partial bool IsSelected { get; set; }
}

/// <summary>
/// "Start workout anyway" on a rest day, on phones (0.18.1, option B of the GainStreak Mobile canvas): a sheet over most
/// of the screen to pick any exercises, with a search, Recent and muscle group chips, and a tray of the picks in the
/// order picked. Start begins a live workout of those exercises.
/// </summary>
public partial class RestDayPickerViewModel : ObservableObject
{
    /// <summary>The Recent list, and the recent ones shown on top of All.</summary>
    public const int RecentCount = 12, RecentOnTop = 5, IdleShown = 5;

    private readonly IReadOnlyList<RestDayPickItem> _all;
    private readonly List<RestDayPickItem> _picked = [];
    private readonly Func<IReadOnlyList<int>, Task> _start;
    private readonly Action _cancel;

    public RestDayPickerViewModel(IReadOnlyList<PickableExercise> choices, Func<IReadOnlyList<int>, Task> start, Action cancel)
        : this(choices, start, cancel, null, null, new HashSet<int>()) { }

    /// <summary>Quick swap (0.28.0, backlog 2d): one pick at a time. It opens on the swapped exercise's muscle group,
    /// exercises already in the workout are dimmed, and tapping one calls <paramref name="pick"/> straight away.</summary>
    public static RestDayPickerViewModel ForSwap(IReadOnlyList<PickableExercise> choices, string swappedName, string? group,
        IReadOnlySet<int> inWorkout, Func<int, Task> pick, Action cancel) =>
        new(choices, _ => Task.CompletedTask, cancel, pick, group, inWorkout)
        {
            Title = $"Swap {swappedName}",
            Subtitle = "For today only. Your split stays the same.",
        };

    /// <summary>The Helper's swap (0.28.0, backlog 5d): like the quick swap, for a list not saved yet; exercises already
    /// in it are dimmed.</summary>
    public static RestDayPickerViewModel ForListSwap(IReadOnlyList<PickableExercise> choices, string swappedName, string? group,
        IReadOnlySet<int> inList, Func<int, Task> pick, Action cancel) =>
        new(choices, _ => Task.CompletedTask, cancel, pick, group, inList)
        {
            Title = $"Swap {swappedName}",
            Subtitle = "Pick one for this list.",
            UnavailableText = "in the list",
        };

    /// <summary>Add to today (0.28.0, backlog 2e): pick one or more for the live workout; exercises already in it are
    /// dimmed, and a line says an unfinished one lowers the workout's share.</summary>
    public static RestDayPickerViewModel ForAdd(IReadOnlyList<PickableExercise> choices, IReadOnlySet<int> inWorkout,
        Func<IReadOnlyList<int>, Task> add, Action cancel) =>
        new(choices, add, cancel, null, null, inWorkout, addMode: true)
        {
            Title = "Add to today",
            Subtitle = "",
            Verb = "Add",
            Note = null,
        };

    private RestDayPickerViewModel(IReadOnlyList<PickableExercise> choices, Func<IReadOnlyList<int>, Task> start, Action cancel,
        Func<int, Task>? pickOne, string? startGroup, IReadOnlySet<int> unavailable, bool addMode = false)
    {
        IsAddMode = addMode;
        _all = choices.Select(c => new RestDayPickItem(c, this) { IsAvailable = !unavailable.Contains(c.ExerciseId) }).ToList();
        _start = start;
        _cancel = cancel;
        _pickOne = pickOne;

        var hasRecent = _all.Any(i => i.HasLast);
        if (addMode)
        {
            _todayGroups = _all.Where(i => unavailable.Contains(i.ExerciseId)).Select(i => i.Exercise.Group).ToHashSet();
            var weekAgo = AppClock.Today.AddDays(-7);
            var trainedThisWeek = _all.Where(i => i.Exercise.LastDate is { } d && d >= weekAgo).Select(i => i.Exercise.Group).ToHashSet();
            _idleGroups = _all.Select(i => i.Exercise.Group).Distinct().Where(g => !trainedThisWeek.Contains(g) && !_todayGroups.Contains(g)).ToHashSet();
            TodayMuscles = string.Join(" · ", _todayGroups.OrderBy(Order));
        }
        var hasToday = addMode && _todayGroups.Count > 0;
        Filters = (hasToday ? new[] { new RestDayPickFilter("Today's muscles", null, today: true) } : [])
            .Concat(hasRecent ? new[] { new RestDayPickFilter("Recent", null, recent: true) } : [])
            .Append(new RestDayPickFilter("All", null))
            .Concat(_all.Select(i => i.Exercise.Group).Distinct()
                .OrderBy(g => g == "Custom" ? 1 : 0).ThenBy(g => Order(g))
                .Select(g => new RestDayPickFilter(g, g)))
            .ToList();
        SelectFilter(Filters.FirstOrDefault(f => startGroup is not null && f.Group == startGroup) ?? Filters[0]);
    }

    private readonly HashSet<string> _todayGroups = [];
    private readonly HashSet<string> _idleGroups = [];
    /// <summary>Add to today: roomier two-line rows, round ticks and the picks as removable chips.</summary>
    public bool IsAddMode { get; }
    /// <summary>"Chest · Shoulders · Triceps": the muscles of today's workout, under the chips on "Today's muscles".</summary>
    public string TodayMuscles { get; private set; } = "";
    [ObservableProperty] public partial bool ShowTodayHint { get; set; }
    /// <summary>The "★ Recommended" line over the list, only while a starred exercise is in it.</summary>
    [ObservableProperty] public partial bool ShowStarKey { get; set; }
    /// <summary>The picks, as chips in Add to today (tap to remove).</summary>
    public ObservableCollection<RestDayPickItem> PickedItems { get; } = new();

    private readonly Func<int, Task>? _pickOne;
    /// <summary>One pick at a time (quick swap): no tray and no Start, just the list and Cancel.</summary>
    public bool IsSinglePick => _pickOne is not null;
    public bool IsMultiPick => !IsSinglePick;
    public string Title { get; private init; } = "Pick exercises";
    public string Subtitle { get; private init; } = "It's a rest day, so train whatever you like.";
    /// <summary>The line above the button; null shows the rest day's streak line.</summary>
    public string? Note { get; private init; }
    /// <summary>Beside a dimmed exercise.</summary>
    public string UnavailableText { get; private init; } = "in today's workout";
    public bool HasNote => Note is not null;
    public bool ShowStreakLine => IsMultiPick && !HasNote && !IsAddMode;
    private string Verb { get; init; } = "Start";

    public IReadOnlyList<RestDayPickFilter> Filters { get; }
    public ObservableCollection<RestDayPickGroup> Groups { get; } = new();

    [ObservableProperty] public partial string Search { get; set; } = "";

    /// <summary>0.29.0: the search field has the keyboard. The muscle chips and the picks tray step aside so the list gets
    /// the room (the picks stay counted in the button).</summary>
    [ObservableProperty] public partial bool IsTyping { get; set; }
    public bool HasSearch => Search.Length > 0;
    [RelayCommand] private void ClearSearch() => Search = "";
    [ObservableProperty] public partial bool NoResults { get; set; }
    [ObservableProperty] public partial string? Error { get; set; }
    [ObservableProperty] public partial bool IsBusy { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPicks), nameof(StartLabel), nameof(ShowTray))]
    public partial int PickedCount { get; set; }

    /// <summary>The tray: "Barbell row · Hammer curl · Lat pulldown".</summary>
    [ObservableProperty] public partial string PickedText { get; set; } = "";

    public bool HasPicks => PickedCount > 0;
    /// <summary>The text tray (not in Add to today, which has chips).</summary>
    public bool ShowTray => HasPicks && !IsAddMode;
    public string StartLabel => PickedCount switch
    {
        0 => Verb == "Start" ? "Pick exercises to start" : "Pick exercises to add",
        1 => $"{Verb} · 1 exercise",
        _ => $"{Verb} · {PickedCount} exercises"
    };

    private RestDayPickFilter? _filter;

    [RelayCommand]
    private void SelectFilter(RestDayPickFilter filter)
    {
        _filter = filter;
        foreach (var f in Filters) f.IsSelected = f == filter;
        Rebuild();
    }

    partial void OnSearchChanged(string value)
    {
        OnPropertyChanged(nameof(HasSearch));
        Rebuild();
    }

    private void Rebuild()
    {
        var term = Search?.Trim() ?? "";
        var searching = term.Length > 0;
        var matches = _all.Where(i => !searching || i.Name.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();

        ShowTodayHint = _filter is { IsToday: true } && !searching;
        List<RestDayPickGroup> groups;
        if (_filter is { IsToday: true } && !searching)
        {
            groups = [new RestDayPickGroup("Today's muscles", matches.Where(i => _todayGroups.Contains(i.Exercise.Group))
                .OrderBy(i => i.IsAvailable ? 0 : 1).ThenBy(i => Order(i.Exercise.Group)).ThenBy(i => i.Name).ToList(), ShowTitle: false)];
            groups.Add(new RestDayPickGroup("Not trained this week", matches.Where(i => _idleGroups.Contains(i.Exercise.Group) && i.HasLast)
                .OrderByDescending(i => i.Exercise.LastDate).Take(IdleShown).ToList()));
        }
        else if (_filter is { IsRecent: true } && !searching)
            groups = [new RestDayPickGroup("Recent", matches.Where(i => i.HasLast).Take(RecentCount).ToList())];
        else if (_filter?.Group is { } group)
            groups = [new RestDayPickGroup(group, matches.Where(i => i.Exercise.Group == group).OrderBy(i => i.Name).ToList())];
        else
        {
            // All (or a search from Recent): the latest few on top when not searching, then every group
            groups = [];
            if (!searching && matches.Where(i => i.HasLast).Take(RecentOnTop).ToList() is { Count: > 0 } recent)
                groups.Add(new RestDayPickGroup("Recent", recent));
            groups.AddRange(matches.GroupBy(i => i.Exercise.Group)
                .OrderBy(g => g.Key == "Custom" ? 1 : 0).ThenBy(g => Order(g.Key))
                .Select(g => new RestDayPickGroup(g.Key, g.OrderBy(i => i.Name).ToList())));
        }
        groups = groups.Where(g => g.Items.Count > 0).ToList();

        Groups.Clear();
        foreach (var g in groups) Groups.Add(g);
        NoResults = groups.Count == 0;
        ShowStarKey = groups.Any(g => g.Items.Any(i => i.IsRecommended));
    }

    /// <summary>Muscle groups in the app's usual order (the enum's), by name.</summary>
    private static int Order(string group) =>
        Enum.TryParse<Data.Models.MuscleGroup>(group, out var g) ? (int)g : int.MaxValue;

    internal void Toggle(RestDayPickItem item)
    {
        Error = null;
        if (_pickOne is { } pickOne)
        {
            if (!item.IsAvailable || IsBusy) return;
            _ = PickOneAsync(pickOne, item);
            return;
        }
        if (item.IsSelected)
        {
            item.IsSelected = false;
            _picked.Remove(item);
        }
        else
        {
            if (!item.IsAvailable) return;
            if (_picked.Count >= WorkoutService.MaxPickedExercises)
            {
                Error = $"Pick up to {WorkoutService.MaxPickedExercises} exercises.";
                return;
            }
            item.IsSelected = true;
            _picked.Add(item);
        }
        PickedItems.Clear();
        foreach (var p in _picked) PickedItems.Add(p);
        PickedCount = _picked.Count;
        PickedText = string.Join(" · ", _picked.Select(i => i.Name));
    }

    [RelayCommand]
    private async Task Start()
    {
        if (!HasPicks || IsBusy) { Error = HasPicks ? null : "Pick at least one exercise."; return; }
        IsBusy = true;
        try { await _start(_picked.Select(i => i.ExerciseId).ToList()); }
        finally { IsBusy = false; }
    }

    private async Task PickOneAsync(Func<int, Task> pick, RestDayPickItem item)
    {
        IsBusy = true;
        try { await pick(item.ExerciseId); }
        finally { IsBusy = false; }
    }

    [RelayCommand] private void Cancel() => _cancel();
}
