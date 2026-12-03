using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymApp.Core;

namespace GymApp.App.ViewModels;

/// <summary>One recommendation card of the rep range picker: radio, name, short line and its reps.</summary>
public partial class RepRangeOptionViewModel(RepRangePickerViewModel owner, RepRecommendation goal, bool? compound) : ViewModelBase
{
    public RepRecommendation Goal { get; } = goal;
    public string Name => Goal.Name;
    /// <summary>"Medium weight"; strength on an isolation exercise says only big lifts go heavy.</summary>
    public string Line { get; } = goal.Goal == RepGoal.Strength && compound == false ? RepRanges.StrengthIsolationLine : goal.Line;
    public RepRange Reps { get; } = RepRanges.For(goal, compound);
    public string RepsText => Reps.Text;
    public string AccessibleName => $"{Name}, {Reps.Min} to {Reps.Max} reps";

    [ObservableProperty] public partial bool IsSelected { get; set; }

    [RelayCommand] private void Select() => owner.Select(Goal);
}

/// <summary>
/// The rep range picker (0.28.0, backlog 5c, section 4 of docs/mockups/PHASE_28_beginner_help.html): the three named
/// ranges, then "Or set your own" with From and To, each − value +. Used by the profile's default rep range sheet, the
/// exercise page's rep range sheet and step 3 of the Helper, so it knows nothing of buttons or of one exercise: <see cref="Range"/> is the answer,
/// null when off. <c>compound</c> false (an isolation exercise) keeps "Increase strength" at the mass range.
/// </summary>
public partial class RepRangePickerViewModel : ViewModelBase
{
    public const string OwnRangeLine = "1 to 50. Used as set on every exercise.";
    private readonly bool? _compound;
    private bool _setting;

    /// <param name="compound">The exercise moves several joints (null: not known, as named).</param>
    /// <param name="range">The range to start on; null starts off, with the mass range's numbers in From and To.</param>
    public RepRangePickerViewModel(bool? compound, RepRange? range)
    {
        _compound = compound;
        Options = RepRanges.All.Select(g => new RepRangeOptionViewModel(this, g, compound)).ToList();
        var start = range is { } r && RepRanges.IsValid(r.Min, r.Max) ? r : RepRanges.For(RepRanges.Recommended, compound);
        _setting = true;
        From = start.Min;
        To = start.Max;
        _setting = false;
        if (range is null) SelectOff();
        else Show(RepRanges.Match(start, compound)?.Goal, on: true);
    }

    public IReadOnlyList<RepRangeOptionViewModel> Options { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FewerFromCommand), nameof(MoreFromCommand), nameof(FewerToCommand), nameof(MoreToCommand))]
    public partial int From { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FewerFromCommand), nameof(MoreFromCommand), nameof(FewerToCommand), nameof(MoreToCommand))]
    public partial int To { get; set; }

    /// <summary>No rep range: no card selected; the numbers stay for when one is picked again.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Range), nameof(IsOwn))]
    public partial bool IsOff { get; set; }

    /// <summary>The recommendation picked, or null for an own range (or off).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOwn))]
    public partial RepRecommendation? Selected { get; set; }

    /// <summary>The numbers are the user's own: the line under the cards says how they're used.</summary>
    public bool IsOwn => !IsOff && Selected is null;

    /// <summary>The answer: null when off.</summary>
    public RepRange? Range => IsOff ? null : new RepRange(From, To);

    public void Select(RepRecommendation goal)
    {
        var reps = RepRanges.For(goal, _compound);
        _setting = true;
        From = reps.Min;
        To = reps.Max;
        _setting = false;
        Show(goal.Goal, on: true);
    }

    public void SelectOff() => Show(null, on: false);

    /// <summary>No card selected, with <paramref name="numbers"/> in From and To.</summary>
    public void SelectOff(RepRange numbers)
    {
        _setting = true;
        From = numbers.Min;
        To = numbers.Max;
        _setting = false;
        SelectOff();
    }

    partial void OnFromChanged(int value) => NumbersChanged();
    partial void OnToChanged(int value) => NumbersChanged();

    // A typed number is an own range, unless it reads as a recommendation again
    private void NumbersChanged()
    {
        if (_setting) return;
        Show(RepRanges.Match(new RepRange(From, To), _compound)?.Goal, on: true);
        OnPropertyChanged(nameof(Range));
    }

    private void Show(RepGoal? goal, bool on)
    {
        IsOff = !on;
        Selected = on && goal is { } g ? RepRanges.All.First(x => x.Goal == g) : null;
        foreach (var o in Options) o.IsSelected = on && o.Goal.Goal == goal;
        OnPropertyChanged(nameof(Range));
    }

    [RelayCommand(CanExecute = nameof(CanFewerFrom))] private void FewerFrom() => From--;
    [RelayCommand(CanExecute = nameof(CanMoreFrom))] private void MoreFrom() => From++;
    [RelayCommand(CanExecute = nameof(CanFewerTo))] private void FewerTo() => To--;
    [RelayCommand(CanExecute = nameof(CanMoreTo))] private void MoreTo() => To++;

    private bool CanFewerFrom() => From > RepRanges.Lowest;
    private bool CanMoreFrom() => From + 1 < To;
    private bool CanFewerTo() => To - 1 > From;
    private bool CanMoreTo() => To < RepRanges.Highest;
}
