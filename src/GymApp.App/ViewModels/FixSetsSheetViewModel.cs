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

/// <summary>One logged set in the "fix sets" sheet. A side of a set logged one side at a time has its own reps box.</summary>
public partial class FixSetRowViewModel : ObservableObject
{
    private readonly FixSetsSheetViewModel _owner;
    private readonly string _weight, _reps, _left;

    public FixSetRowViewModel(FixSetsSheetViewModel owner, SetEntry set, string weightText)
    {
        _owner = owner;
        Set = set;
        IsOneSided = set.Left is not null && set.Right is not null;
        WeightText = _weight = weightText;
        RepsText = _reps = (IsOneSided ? set.Right!.Value : set.Reps).ToString(CultureInfo.InvariantCulture);
        LeftRepsText = _left = IsOneSided ? set.Left!.Value.ToString(CultureInfo.InvariantCulture) : "";
    }

    /// <summary>The set as it is saved.</summary>
    public SetEntry Set { get; }
    public bool IsOneSided { get; }
    /// <summary>With one side at a time, <see cref="RepsText"/> is the right side.</summary>
    public string RepsLabel => IsOneSided ? "R" : "reps";
    /// <summary>"kg", "lb", or "kg/side".</summary>
    public string UnitLabel => _owner.UnitLabel;

    /// <summary>"W" for a warm-up, the working set's number, or "↓" for a drop.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Name), nameof(WeightName), nameof(RepsName), nameof(LeftName), nameof(RemoveName))]
    public partial string Label { get; set; } = "";

    public string Name => Set.Kind switch { SetKind.Warmup => "Warm-up", SetKind.Drop => "Drop", _ => $"Set {Label}" };
    public string WeightName => $"{Name} weight";
    public string RepsName => IsOneSided ? $"{Name} right reps" : $"{Name} reps";
    public string LeftName => $"{Name} left reps";
    public string RemoveName => $"Delete {Name.ToLowerInvariant()}";

    [ObservableProperty] public partial string WeightText { get; set; } = "";
    [ObservableProperty] public partial string RepsText { get; set; } = "";
    [ObservableProperty] public partial string LeftRepsText { get; set; } = "";

    /// <summary>Per side: what the row adds up to.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTotalHint))]
    public partial string TotalHint { get; set; } = "";
    public bool HasTotalHint => TotalHint.Length > 0;

    public bool WeightChanged => WeightText.Trim() != _weight;
    public bool IsChanged => WeightChanged || RepsText.Trim() != _reps || LeftRepsText.Trim() != _left;

    partial void OnWeightTextChanged(string value) => _owner.RowChanged(this);
    partial void OnRepsTextChanged(string value) => _owner.RowChanged(this);
    partial void OnLeftRepsTextChanged(string value) => _owner.RowChanged(this);

    [RelayCommand] private void Remove() => _owner.Remove(this);
}

/// <summary>Fixing past sets (0.28.0, backlog 16; option A of docs/mockups/PHASE_28_past_sets.html): one day's sets of one
/// exercise. Weight and reps can be changed and sets deleted, nothing added. Nothing is saved until Save changes.</summary>
public partial class FixSetsSheetViewModel : ViewModelBase
{
    private readonly SetService _sets;
    private readonly int _userId, _exerciseId, _logged;
    private readonly DateOnly _date;
    private readonly UnitSystem _units;
    private readonly bool _perSide;
    private readonly double? _barKg;
    private readonly Func<Task> _saved;
    private readonly Action _close;
    private List<FixSetRowViewModel> _pending = [];

    /// <param name="perSide">The exercise's weights are typed per side (with <paramref name="barKg"/>), as in the live
    /// workout. A day with a set lighter than the bar shows totals instead.</param>
    public FixSetsSheetViewModel(SetService sets, int userId, int exerciseId, string exerciseName, DateOnly date,
        DateOnly today, IReadOnlyList<SetEntry> logged, UnitSystem units, bool perSide, double? barKg,
        Func<Task> saved, Action close)
    {
        _sets = sets;
        _userId = userId;
        _exerciseId = exerciseId;
        _date = date;
        _units = units;
        _barKg = barKg;
        _perSide = perSide && logged.All(s => s.WeightKg >= (barKg ?? 0));
        _saved = saved;
        _close = close;
        _logged = logged.Count;
        ExerciseName = exerciseName;
        IsEarlierDay = date < today;
        DayText = date == today ? "Today" : date.ToString("ddd d MMM", CultureInfo.InvariantCulture);
        foreach (var s in logged.OrderBy(s => s.SetNumber))
            Rows.Add(new FixSetRowViewModel(this, s,
                Units.LiftNumber(_perSide ? BarWeight.PerSide(s.WeightKg, barKg) : s.WeightKg, units)));
        foreach (var r in Rows) ShowTotal(r);
        Number();
    }

    public string ExerciseName { get; }
    public string DayText { get; }
    /// <summary>An earlier day keeps its points and streak; the sheet says so.</summary>
    public bool IsEarlierDay { get; }
    public string UnitLabel => Units.WeightUnit(_units) + (_perSide ? "/side" : "");

    public ObservableCollection<FixSetRowViewModel> Rows { get; } = [];
    public bool IsEmptied => Rows.Count == 0;
    public bool HasChanges => Rows.Count != _logged || Rows.Any(r => r.IsChanged);
    public bool CanSave => HasChanges && !IsSaving && ConfirmText is null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    public partial bool IsSaving { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? Error { get; set; }
    public bool HasError => Error is not null;

    /// <summary>Set while a set with drops waits for "Delete both".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConfirming), nameof(CanSave))]
    public partial string? ConfirmText { get; set; }
    public bool IsConfirming => ConfirmText is not null;
    [ObservableProperty] public partial string ConfirmButtonText { get; set; } = "";

    internal void RowChanged(FixSetRowViewModel row)
    {
        Error = null;
        ShowTotal(row);
        Changed();
    }

    /// <summary>Deletes a set. A working set takes its drops with it, after asking: a drop can't stand alone.</summary>
    internal void Remove(FixSetRowViewModel row)
    {
        var i = Rows.IndexOf(row);
        if (i < 0) return;
        var drops = row.Set.Kind == SetKind.Working
            ? Rows.Skip(i + 1).TakeWhile(r => r.Set.Kind == SetKind.Drop).ToList()
            : [];
        if (drops.Count == 0)
        {
            ConfirmText = null;
            RemoveRows([row]);
            return;
        }
        _pending = [row, .. drops];
        ConfirmText = drops.Count == 1 ? $"Delete set {row.Label} and its drop?" : $"Delete set {row.Label} and its {drops.Count} drops?";
        ConfirmButtonText = drops.Count == 1 ? "Delete both" : "Delete all";
    }

    [RelayCommand]
    private void ConfirmRemove()
    {
        ConfirmText = null;
        RemoveRows(_pending);
        _pending = [];
    }

    [RelayCommand]
    private void Keep()
    {
        ConfirmText = null;
        _pending = [];
    }

    private void RemoveRows(IReadOnlyList<FixSetRowViewModel> rows)
    {
        foreach (var r in rows) Rows.Remove(r);
        Error = null;
        Number();
        Changed();
    }

    private void Number()
    {
        var n = 0;
        foreach (var r in Rows)
            r.Label = r.Set.Kind switch
            {
                SetKind.Warmup => "W",
                SetKind.Drop => "↓",
                _ => (++n).ToString(CultureInfo.InvariantCulture)
            };
    }

    private void Changed()
    {
        OnPropertyChanged(nameof(HasChanges));
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(IsEmptied));
    }

    private void ShowTotal(FixSetRowViewModel row) =>
        row.TotalHint = _perSide && Units.TryParseLift(row.WeightText, _units, out var side)
            ? $"{Units.LiftText(BarWeight.Total(side, _barKg), _units)} total"
            : "";

    // An untouched weight keeps its exact stored value: a round trip through pounds or per side could move it by a
    // hundredth of a kilo, which would be enough to look like a new PR
    private bool TryRead(FixSetRowViewModel row, out SetInput input)
    {
        input = null!;
        var kg = row.Set.WeightKg;
        if (row.WeightChanged)
        {
            if (!Units.TryParseLift(row.WeightText, _units, out kg)) return false;
            if (_perSide) kg = BarWeight.Total(kg, _barKg);
        }
        if (!row.IsOneSided)
        {
            if (!NumberParsing.TryParseReps(row.RepsText, out var reps)) return false;
            input = new SetInput(row.Set.Kind, reps, kg);
            return true;
        }
        if (!ExerciseViewModel.TryParseSide(row.LeftRepsText, out var left)
            || !ExerciseViewModel.TryParseSide(row.RepsText, out var right) || Math.Max(left, right) == 0) return false;
        input = new SetInput(row.Set.Kind, Math.Max(left, right), kg, left, right);
        return true;
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (!CanSave) return;
        var inputs = new List<SetInput>();
        foreach (var row in Rows)
        {
            if (!TryRead(row, out var input))
            {
                Error = $"{row.Name}: enter the weight and the reps.";
                return;
            }
            inputs.Add(input);
        }

        IsSaving = true;
        try
        {
            var result = await _sets.CorrectDayAsync(_userId, _exerciseId, _date, inputs);
            if (!result.Success) { Error = Units.AsUnit(result.Error, _units); return; }
            await _saved();
            _close();
        }
        catch (Exception) { Error = "Could not save your sets."; }
        finally { IsSaving = false; }
    }

    [RelayCommand] private void Close() => _close();
}
