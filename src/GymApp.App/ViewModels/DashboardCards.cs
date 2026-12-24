using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymApp.Core;
using GymApp.Services;

namespace GymApp.App.ViewModels;

/// <summary>One day of the "This week" row: the weekday, the planned day's name and how it went.</summary>
public class WeekChipViewModel(WeekChip chip, string name)
{
    public string Day { get; } = chip.Date.ToString("ddd", CultureInfo.InvariantCulture);
    public string Name { get; } = name;
    public string Tip { get; } = chip.Kind switch
    {
        WeekChipKind.Done => "Done",
        WeekChipKind.MadeUp => "Made up",
        WeekChipKind.Missed => "Missed",
        WeekChipKind.Rest => "Rest day",
        WeekChipKind.Vacation => "Vacation",
        _ => "Upcoming"
    };

    // Today has its own look (open or done), so the other kinds only describe the other days
    public bool IsTodayDone { get; } = chip.IsToday && chip.Kind == WeekChipKind.Done;
    public bool IsTodayOpen { get; } = chip.IsToday && chip.Kind is not (WeekChipKind.Done or WeekChipKind.Vacation);
    public bool IsToday { get; } = chip.IsToday;
    /// <summary>A vacation day (0.19.0), today included: neither done nor missed.</summary>
    public bool IsVacation { get; } = chip.Kind == WeekChipKind.Vacation;
    public bool IsDone { get; } = !chip.IsToday && chip.Kind == WeekChipKind.Done;
    public bool IsMadeUp { get; } = !chip.IsToday && chip.Kind == WeekChipKind.MadeUp;
    public bool IsMissed { get; } = !chip.IsToday && chip.Kind == WeekChipKind.Missed;
    public bool IsRest { get; } = !chip.IsToday && chip.Kind == WeekChipKind.Rest;
    public bool IsUpcoming { get; } = !chip.IsToday && chip.Kind == WeekChipKind.Upcoming;
}

/// <summary>The "This week" card: Monday to Sunday, today highlighted.</summary>
public partial class WeekCardViewModel : ObservableObject
{
    [ObservableProperty] public partial IReadOnlyList<WeekChipViewModel> Chips { get; set; } = [];

    /// <summary><paramref name="names"/>: the planned day's name per date ("Push", "Rest"); a missing date shows no name.</summary>
    /// <summary>The week has a vacation day (0.19.0): the legend explains the moon.</summary>
    [ObservableProperty] public partial bool HasVacation { get; set; }

    public void Apply(IReadOnlyList<WeekChip> chips, IReadOnlyDictionary<DateOnly, string> names)
    {
        Chips = chips.Select(c => new WeekChipViewModel(c, names.GetValueOrDefault(c.Date, ""))).ToList();
        HasVacation = chips.Any(c => c.Kind == WeekChipKind.Vacation);
    }

    /// <summary>The weekly recap (0.28.0, phones): "Recap ›" beside the title and one line under the days.</summary>
    public bool HasRecap { get; init; }
    public Action? OpenRecap { get; init; }

    /// <summary>"3 of 4 workouts · 2 PRs so far"; null until the recap's numbers are in.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasRecapLine))] public partial string? RecapLine { get; set; }
    public bool HasRecapLine => HasRecap && RecapLine is not null;

    [RelayCommand] private void ShowRecap() => OpenRecap?.Invoke();

    /// <summary>Phones (0.29 declutter H4): the legend hides behind the (i) next to "This week".</summary>
    [ObservableProperty] public partial bool ShowLegend { get; set; }
    [RelayCommand] private void ToggleLegend() => ShowLegend = !ShowLegend;
}

/// <summary>One exercise on the "Today's workout" card.</summary>
public class TodayExerciseViewModel(TodayExercise e, UnitSystem units = UnitSystem.Metric)
{
    public string Name { get; } = e.Name;
    public string Plan { get; } = e.WarmupSets > 0
        ? $"{e.WorkingSets} × working, {e.WarmupSets} warm-up"
        : $"{e.WorkingSets} × working";
    /// <summary>"1 + 3": warm-up + working sets.</summary>
    public string Sets { get; } = $"{e.WarmupSets} + {e.WorkingSets}";
    public string LastTime { get; } = e.LastTopSet is { } s
        ? DashboardWeight.Set(s.WeightKg, s.Reps, units, s.Left, s.Right)
        : "First time";
}

/// <summary>The "Today's workout" card: the planned day and its exercises, or why there's nothing to show.</summary>
/// <param name="canVerify">Phones, where a workout can be verified at a gym, so a rest day's workout adds a day.</param>
public partial class TodayWorkoutCardViewModel(Func<MainViewModel> shell, bool canVerify = false) : ObservableObject
{
    [ObservableProperty] public partial string Title { get; set; } = "";
    [ObservableProperty] public partial string? EmptyText { get; set; }
    [ObservableProperty] public partial IReadOnlyList<TodayExerciseViewModel> Exercises { get; set; } = [];
    [ObservableProperty] public partial bool ShowBuildLink { get; set; }
    [ObservableProperty] public partial bool ShowPickSplit { get; set; }

    public bool HasExercises => Exercises.Count > 0;
    partial void OnExercisesChanged(IReadOnlyList<TodayExerciseViewModel> value)
    {
        OnPropertyChanged(nameof(HasExercises));
        OnPropertyChanged(nameof(ShowToggle));
    }

    /// <summary>Phones, once today's live workout is finished (0.27.1): the list folds away behind a button, since the
    /// workout is done. Home moves the card under Recent PRs then.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowList), nameof(ShowToggle), nameof(ShowOpenLink))]
    public partial bool Collapsible { get; set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowList), nameof(ToggleText), nameof(ChevronAngle))]
    public partial bool Expanded { get; set; }

    /// <summary>The exercise list shows: always, unless the card is folded.</summary>
    public bool ShowList => !Collapsible || Expanded;
    public bool ShowToggle => Collapsible && HasExercises;
    public bool ShowOpenLink => !Collapsible;
    public string ToggleText => Expanded ? "Hide" : "Show";
    public double ChevronAngle => Expanded ? 180 : 0;

    partial void OnCollapsibleChanged(bool value)
    {
        if (!value) Expanded = false;
    }

    [RelayCommand] private void ToggleExpanded() => Expanded = !Expanded;

    public void Apply(TodayWorkoutInfo info, UnitSystem units = UnitSystem.Metric)
    {
        Exercises = info.Exercises.Select(e => new TodayExerciseViewModel(e, units)).ToList();
        Title = !info.HasSplit ? "No split selected" : info.DayName ?? "Rest day";
        ShowPickSplit = !info.HasSplit;
        ShowBuildLink = info.DayName is not null && info.Exercises.Count == 0;
        EmptyText = !info.HasSplit ? "Pick a split to get a weekly schedule."
                  : info.DayName is null ? (canVerify ? "Enjoy the rest. A gym workout adds a day." : "Enjoy the rest.")
                  : info.Exercises.Count == 0 ? $"You haven't built a workout for {info.DayName} yet."
                  : null;
    }

    [RelayCommand] private void BuildWorkout() => shell().ShowWorkouts();
    [RelayCommand] private void PickSplit() => shell().ShowSplits();
}

/// <summary>A set on Home's cards, in the user's units: "60 kg × 8", "132.3 lb × 8".</summary>
internal static class DashboardWeight
{
    public static string Set(double kg, int reps, UnitSystem units, int? left = null, int? right = null) =>
        $"{Weight(kg, units)} × {PerHand.Reps(reps, left, right)}";

    public static string Spoken(double kg, int reps, UnitSystem units, int? left, int? right) =>
        left is { } l && right is { } r ? $"{Weight(kg, units)}, left {l}, right {r}" : Set(kg, reps, units);

    private static string Weight(double kg, UnitSystem units) =>
        units == UnitSystem.Imperial
            ? Units.FormatWeight(kg, units)
            : $"{NumberParsing.FormatKg(kg)} kg";   // keeps two decimals (81.25), which FormatWeight rounds
}

public class RecentPrViewModel(RecentPr pr, UnitSystem units = UnitSystem.Metric, Func<RecentPr, Task>? share = null)
{
    public string Exercise { get; } = pr.ExerciseName;
    public string Value { get; } = DashboardWeight.Set(pr.WeightKg, pr.Reps, units, pr.Left, pr.Right);
    public string SpokenValue { get; } = DashboardWeight.Spoken(pr.WeightKg, pr.Reps, units, pr.Left, pr.Right);
    public string Date { get; } = DayLabel(pr.Date, AppClock.Today);

    /// <summary>Row dates (0.29 consistency S12): "Today", "Yesterday", else "Tue 15 Dec".</summary>
    public static string DayLabel(DateOnly date, DateOnly today) =>
        date == today ? "Today"
        : date == today.AddDays(-1) ? "Yesterday"
        : date.ToString("ddd d MMM", CultureInfo.InvariantCulture);
    /// <summary>The share button (phones that can share a picture): the PR card for this record.</summary>
    public bool CanShare { get; } = share is not null;
    public System.Windows.Input.ICommand ShareCommand { get; } = new CommunityToolkit.Mvvm.Input.AsyncRelayCommand(() => share?.Invoke(pr) ?? Task.CompletedTask);
}

/// <summary>The "Recent PRs" card: the last 3. Hidden when there are none.</summary>
public partial class RecentPrsCardViewModel : ObservableObject
{
    [ObservableProperty] public partial IReadOnlyList<RecentPrViewModel> Items { get; set; } = [];

    public bool HasAny => Items.Count > 0;
    partial void OnItemsChanged(IReadOnlyList<RecentPrViewModel> value) => OnPropertyChanged(nameof(HasAny));

    public void Apply(IReadOnlyList<RecentPr> prs, UnitSystem units = UnitSystem.Metric, Func<RecentPr, Task>? share = null) =>
        Items = prs.Select(p => new RecentPrViewModel(p, units, share)).ToList();
}

/// <summary>One row of the dashboard's friends board.</summary>
public class BoardRowViewModel(LeaderboardRow row)
{
    public string Rank { get; } = row.Rank.ToString(CultureInfo.InvariantCulture);
    public string Name { get; } = row.IsYou ? "You" : row.Username;
    public string Streak { get; } = row.CurrentStreak.ToString(CultureInfo.InvariantCulture);
    public string Level { get; } = $"Level {row.Level.Number} · {row.Level.Name}";
    public string Points { get; } = row.Points.ToString("N0", CultureInfo.InvariantCulture);
    public bool IsYou { get; } = row.IsYou;

    // Phones (0.29 consistency S5): the Friends tab's row look, avatar, flame chip and YOU tag
    public string Username { get; } = row.Username;
    public string Initials { get; } = ViewModels.Initials.Of(row.Username);
    public string? Avatar { get; } = row.Avatar;
    public int LevelNumber { get; } = row.Level.Number;
    public bool HasStreak { get; } = row.CurrentStreak > 0;
    public bool IsFirst { get; } = row.Rank == 1;
}
