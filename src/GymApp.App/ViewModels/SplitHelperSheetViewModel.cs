using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymApp.Core;
using GymApp.Data.Models;

namespace GymApp.App.ViewModels;

public enum SplitHelperPage { Week, Focus, Result }

/// <summary>One option of "How many days can you train?".</summary>
public partial class SplitHelperDaysViewModel(SplitHelperSheetViewModel owner, int days) : ObservableObject
{
    public int Days { get; } = days;
    public string Label { get; } = days.ToString(CultureInfo.InvariantCulture);
    public string AccessibleName { get; } = $"{days} days a week";
    [ObservableProperty] public partial bool IsSelected { get; set; }
    [RelayCommand] private void Pick() => owner.Days = Days;
}

/// <summary>One option of "What suits you best?".</summary>
public partial class SplitHelperFocusViewModel(SplitHelperSheetViewModel owner, SplitFocus focus) : ObservableObject
{
    public SplitFocus Focus { get; } = focus;
    public string Label { get; } = focus switch
    {
        SplitFocus.TwiceAWeek => "Each muscle twice a week",
        SplitFocus.OneMuscleADay => "One muscle a day",
        _ => "More rest"
    };
    public string Line { get; } = focus switch
    {
        SplitFocus.TwiceAWeek => "The usual pick for building muscle and strength",
        SplitFocus.OneMuscleADay => "A long session for it, then a week until the next",
        _ => "You often feel tired or sore, or your weeks are busy"
    };
    [ObservableProperty] public partial bool IsSelected { get; set; }
    [RelayCommand] private void Pick() => owner.PickFocus(Focus);
}

/// <summary>
/// The split Helper (0.29.0, docs/mockups/PHASE_29_split_helper.html), a sheet from the Splits page's wand chip, phones
/// only: days per week and time lifting, sometimes a third question, then one suggested preset. The rules are
/// <see cref="SplitHelper"/>'s. It saves nothing: "Set it up" opens the split's page with the days picked.
/// </summary>
public partial class SplitHelperSheetViewModel : ViewModelBase, IClosesOnBack
{
    private readonly IReadOnlyList<WorkoutSplit> _presets;
    private readonly WorkoutSplit? _active;
    private readonly int? _activeVariantId;
    private readonly Action _close;
    private readonly Action<WorkoutSplit, SplitVariant> _setUp;
    private SplitFocus _focus = SplitFocus.TwiceAWeek;
    private SplitSuggestion _suggestion = null!;
    private WorkoutSplit _split = null!;
    private SplitVariant _variant = null!;

    /// <param name="active">The split in use, preset or custom; null for none.</param>
    /// <param name="setUp">"Set it up": opens the split's page with this variant picked.</param>
    public SplitHelperSheetViewModel(IReadOnlyList<WorkoutSplit> presets, WorkoutSplit? active, int? activeVariantId,
        Action close, Action<WorkoutSplit, SplitVariant> setUp)
    {
        _presets = presets;
        _active = active;
        _activeVariantId = activeVariantId;
        _close = close;
        _setUp = setUp;
        DayOptions = Enumerable.Range(SplitHelper.MinDays, SplitHelper.MaxDays - SplitHelper.MinDays + 1)
            .Select(d => new SplitHelperDaysViewModel(this, d)).ToList();
        IsExperienced = active is not null;
        Days = active is null ? 3 : Math.Clamp(DaysOf(active, activeVariantId), SplitHelper.MinDays, SplitHelper.MaxDays);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWeek), nameof(IsFocus), nameof(IsResult), nameof(Title))]
    public partial SplitHelperPage Page { get; set; }
    public bool IsWeek => Page == SplitHelperPage.Week;
    public bool IsFocus => Page == SplitHelperPage.Focus;
    public bool IsResult => Page == SplitHelperPage.Result;
    public string Title => Page switch
    {
        SplitHelperPage.Week => "Your week",
        SplitHelperPage.Focus => "What suits you best?",
        _ => IsInUse ? "Your split already fits" : "Your split"
    };

    // Page 1
    public IReadOnlyList<SplitHelperDaysViewModel> DayOptions { get; }
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DaysIndex), nameof(NextLabel))]
    public partial int Days { get; set; }
    public int DaysIndex => Days - SplitHelper.MinDays;
    partial void OnDaysChanged(int value)
    {
        foreach (var d in DayOptions) d.IsSelected = d.Days == value;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNewLifter), nameof(NextLabel))]
    public partial bool IsExperienced { get; set; }
    public bool IsNewLifter => !IsExperienced;
    [RelayCommand] private void PickNewLifter() => IsExperienced = false;
    [RelayCommand] private void PickExperienced() => IsExperienced = true;

    private LiftingTime Time => IsExperienced ? LiftingTime.SixMonthsOrMore : LiftingTime.UnderSixMonths;
    private bool AsksFocus => SplitHelper.Focuses(Days, Time).Count > 0;
    public string NextLabel => AsksFocus ? "Next" : "See my split";

    // Page 2, only when it changes the answer
    [ObservableProperty] public partial IReadOnlyList<SplitHelperFocusViewModel> FocusOptions { get; set; } = [];
    internal void PickFocus(SplitFocus focus)
    {
        _focus = focus;
        foreach (var f in FocusOptions) f.IsSelected = f.Focus == focus;
    }

    // The suggestion
    [ObservableProperty] public partial string Name { get; set; } = "";
    [ObservableProperty] public partial string DaysText { get; set; } = "";
    [ObservableProperty] public partial IReadOnlyList<ScheduleCell> Cells { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<string> Reasons { get; set; } = [];
    [ObservableProperty] public partial string OtherLabel { get; set; } = "";
    [ObservableProperty] public partial string OtherName { get; set; } = "";
    [ObservableProperty] public partial string OtherDays { get; set; } = "";
    /// <summary>Switching to another split: its days have their own exercise lists.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasListsNote))]
    public partial string? ListsNote { get; set; }
    public bool HasListsNote => ListsNote is not null;
    /// <summary>The split shown is the one in use, at the same days per week: only Done is left.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title), nameof(FinishLabel))]
    public partial bool IsInUse { get; set; }
    public string FinishLabel => IsInUse ? "Done" : "Set it up";
    private bool _showsOther;

    [RelayCommand]
    private void Next()
    {
        if (IsWeek && AsksFocus)
        {
            var focuses = SplitHelper.Focuses(Days, Time);
            FocusOptions = focuses.Select(f => new SplitHelperFocusViewModel(this, f)).ToList();
            PickFocus(focuses.Contains(_focus) ? _focus : SplitFocus.TwiceAWeek);
            Page = SplitHelperPage.Focus;
            return;
        }
        _suggestion = SplitHelper.Suggest(Days, Time, _focus);
        Show(other: false);
        Page = SplitHelperPage.Result;
    }

    /// <summary>The other option takes the card's place, and the first suggestion its row.</summary>
    [RelayCommand] private void Swap() => Show(!_showsOther);

    private void Show(bool other)
    {
        _showsOther = other;
        var (shown, row) = other ? (_suggestion.Other, _suggestion.Pick) : (_suggestion.Pick, _suggestion.Other);
        (_split, _variant) = Find(shown);
        var names = _split.Days.OrderBy(d => d.Order).Select(d => d.Name).ToList();

        Name = _split.Name;
        DaysText = $"{shown.Days} days a week";
        Cells = WeekSchedule.Build(_variant.Pattern, DayOfWeek.Monday, names.Count).Select(s => new ScheduleCell(
            s.Weekday.ToString()[..3], s.RotationIndex is { } i ? names[i] : "Rest", s.IsTraining, false, s.Weekday, false)).ToList();
        Reasons = other ? [$"{shown.Days} training days and {7 - shown.Days} rest days a week."] : _suggestion.Reasons;
        OtherLabel = other ? "First suggestion" : _suggestion.OtherLabel;
        OtherName = Find(row).Split.Name;
        OtherDays = $"{row.Days} days a week";
        IsInUse = _active?.Id == _split.Id && _activeVariantId == _variant.Id;
        ListsNote = _active is null || _active.Id == _split.Id ? null
            : $"{_split.Name} has its own exercise lists. Your {_active.Name} lists are kept if you switch back.";
    }

    private (WorkoutSplit Split, SplitVariant Variant) Find(SplitPick pick)
    {
        var split = _presets.Single(s => s.Id == pick.PresetId);
        return (split, split.Variants.Single(v => TrainingDays(v) == pick.Days));
    }

    private static int TrainingDays(SplitVariant variant) => variant.Pattern.Count(c => c == 'W');

    private static int DaysOf(WorkoutSplit split, int? variantId) =>
        split.Variants.FirstOrDefault(v => v.Id == variantId) is { } variant ? TrainingDays(variant)
            : split.Days.Count(d => d.Weekday is not null);

    /// <summary>"Set it up", or "Done" when nothing would change.</summary>
    [RelayCommand]
    private void Finish()
    {
        _close();
        if (!IsInUse) _setUp(_split, _variant);
    }

    [RelayCommand] private void Close() => _close();
    [RelayCommand] private void Back() { if (!CloseOnBack()) _close(); }

    /// <summary>Back goes one page back first.</summary>
    public bool CloseOnBack()
    {
        if (IsWeek) return false;
        Page = IsResult && AsksFocus ? SplitHelperPage.Focus : SplitHelperPage.Week;
        return true;
    }
}
