using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymApp.Core;
using GymApp.Services;

namespace GymApp.App.ViewModels;

/// <summary>
/// The rep range sheet (0.28.0, backlog 5c; a sheet from the bottom on phones), opened from the exercise page's "Rep
/// range" row through the shell's popup, so back and a tap on the dimmed page close it: with a default rep range "Use my
/// default" beside "No rep range" (else that alone), then the picker, and the weight step behind one "Change" line.
/// Nothing is saved before Save.
/// </summary>
public partial class RepRangeSheetViewModel : ViewModelBase
{
    private readonly SetService _sets;
    private readonly int _userId, _exerciseId;
    private readonly Action<RepSetting> _saved;
    private readonly Action _close;
    private readonly RepSetting _current;

    /// <param name="current">What's saved now. With nothing set the sheet starts on "Use my default", or with no default on
    /// the mass range.</param>
    /// <param name="saved">After Save, with what was saved (before the sheet closes).</param>
    public RepRangeSheetViewModel(SetService sets, int userId, int exerciseId, bool isBuiltIn, string exerciseName,
        RepSetting current, Action<RepSetting> saved, Action close)
    {
        _sets = sets;
        _units = sets.UnitsFor(userId);
        _userId = userId;
        _exerciseId = exerciseId;
        _saved = saved;
        _close = close;
        ExerciseName = exerciseName;
        IsPerDumbbell = PerDumbbell(exerciseId, isBuiltIn, exerciseName);
        DefaultStepKg = WeightHint.DefaultStepKg(exerciseId, isBuiltIn, exerciseName, _units);
        _current = current;
        var compound = Compound(exerciseId, isBuiltIn);
        var usual = RepRanges.For(RepRanges.Recommended, compound);
        Picker = new RepRangePickerViewModel(compound, current.Range ?? usual);
        if (current.Off) Picker.SelectOff(current.Default ?? usual);
        else if (current.Range is null && current.Default is { } followed)
        {
            Picker.SelectOff(followed);
            UsesDefault = true;
        }
        IsCustomOpen = Picker.IsOwn;
        // A card or a number is a range for this exercise only
        Picker.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(RepRangePickerViewModel.IsOwn) && Picker.IsOwn) IsCustomOpen = true;
            if (e.PropertyName == nameof(RepRangePickerViewModel.Selected) && Picker.Selected is not null) IsCustomOpen = false;
            if (e.PropertyName != nameof(RepRangePickerViewModel.IsOff)) return;
            if (!Picker.IsOff) UsesDefault = false;
            OnPropertyChanged(nameof(IsNoRange));
            OnPropertyChanged(nameof(HasRange));
        };
        StepKg = current.StepKg is { } step && WeightHint.IsValidStep(step) ? WeightHint.StepInUnit(step, _units) : DefaultStepKg;
    }

    /// <summary>Compound or isolation for the rep ranges: built-ins from the guide; null for the user's own.</summary>
    public static bool? Compound(int exerciseId, bool isBuiltIn) => ExerciseGuide.For(exerciseId, isBuiltIn)?.Compound;

    /// <summary>Weights are typed per dumbbell: the guide's equipment for a built-in, else the name.</summary>
    public static bool PerDumbbell(int exerciseId, bool isBuiltIn, string exerciseName) =>
        ExerciseGuide.For(exerciseId, isBuiltIn) is { } guide
            ? guide.Equipment == ExerciseEquipment.Dumbbell
            : BarWeight.UsesDumbbells(exerciseName);

    private readonly UnitSystem _units;
    public bool IsMetric => _units == UnitSystem.Metric;
    public bool IsImperial => !IsMetric;
    public string ExerciseName { get; }
    /// <summary>The kicker above "Rep range": the exercise's name in capitals.</summary>
    public string Kicker => ExerciseName.ToUpperInvariant();
    public RepRangePickerViewModel Picker { get; }
    /// <summary>The ranges as chips (the pop-up of 0.29.0): an isolation exercise keeps strength at the mass range, so a
    /// range already listed isn't listed twice.</summary>
    public System.Collections.Generic.IReadOnlyList<RepRangeOptionViewModel> ChipOptions => Picker.Options.DistinctBy(o => o.RepsText).ToList();
    public bool IsPerDumbbell { get; }
    public double DefaultStepKg { get; }

    public bool HasDefault => _current.Default is not null;
    /// <summary>"Use my default · 8–12".</summary>
    public string DefaultLabel => $"Use my default · {_current.Default?.Text}";

    /// <summary>No setting of its own: the exercise follows the profile's default.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNoRange), nameof(HasRange))]
    public partial bool UsesDefault { get; set; }

    /// <summary>The pop-up's "Custom" chip is open: From and To show (0.29.0).</summary>
    [ObservableProperty]
    public partial bool IsCustomOpen { get; set; }

    [RelayCommand]
    private void ToggleCustom()
    {
        if (IsNoRange || UsesDefault) { UsesDefault = false; Picker.Select(Picker.Selected ?? RepRanges.Recommended); }
        IsCustomOpen = !IsCustomOpen;
    }

    /// <summary>The hint needs a rep range: not shown for "No rep range".</summary>
    public bool HasRange => !IsNoRange;

    /// <summary>"No rep range" is picked.</summary>
    public bool IsNoRange => Picker.IsOff && !UsesDefault;

    [RelayCommand]
    private void UseDefault()
    {
        if (_current.Default is not { } usual) return;
        Picker.SelectOff(usual);
        UsesDefault = true;
        IsCustomOpen = false;
    }

    [RelayCommand]
    private void NoRange()
    {
        UsesDefault = false;
        Picker.SelectOff();
        IsCustomOpen = false;
    }

    // ===== Weight step: 1 / 2 / 2.5 / 5 behind "Change" =====

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StepText), nameof(StepIndex), nameof(IsStep1), nameof(IsStep2), nameof(IsStep25), nameof(IsStep5), nameof(IsLb2), nameof(IsLb5), nameof(IsLb10))]
    public partial double StepKg { get; set; }

    /// <summary>"2.5 kg", after "Weight step".</summary>
    public string StepText => Units.LiftText(StepKg, _units);
    /// <summary>" per dumbbell" after the step, for dumbbell exercises.</summary>
    public string StepSuffix => IsPerDumbbell ? " per dumbbell" : "";
    public int StepIndex => Math.Max(0, IndexOf(StepKg));
    public bool IsStep1 => StepKg == 1;
    public bool IsStep2 => StepKg == 2;
    public bool IsStep25 => StepKg == 2.5;
    public bool IsStep5 => StepKg == 5;
    public bool IsLb2 => StepKg == WeightHint.StepsLbAsKg[0];
    public bool IsLb5 => StepKg == WeightHint.StepsLbAsKg[1];
    public bool IsLb10 => StepKg == WeightHint.StepsLbAsKg[2];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowChange))]
    public partial bool IsChangingStep { get; set; }
    public bool ShowChange => !IsChangingStep;

    [RelayCommand] private void ChangeStep() => IsChangingStep = true;

    /// <summary>The step at <paramref name="index"/> in <see cref="WeightHint.Steps"/> (a string from the view).</summary>
    [RelayCommand]
    private void PickStep(string index)
    {
        if (int.TryParse(index, NumberStyles.None, CultureInfo.InvariantCulture, out var i) && i < WeightHint.StepsFor(_units).Count)
            StepKg = WeightHint.StepsFor(_units)[i];
    }

    private int IndexOf(double step)
    {
        var steps = WeightHint.StepsFor(_units);
        for (var i = 0; i < steps.Count; i++)
            if (steps[i] == step) return i;
        return -1;
    }

    // ===== Cancel / Save =====

    [ObservableProperty] public partial string? Error { get; set; }
    [ObservableProperty] public partial bool IsSaving { get; set; }

    [RelayCommand] private void Cancel() => _close();
    [RelayCommand] private void Close() => _close();

    /// <summary>What's picked now as a setting (the default, an own range or "No rep range", and the step; the usual step
    /// is kept as null).</summary>
    public RepSetting BuildSetting() => _current with
    {
        Range = UsesDefault ? null : Picker.Range,
        Off = IsNoRange,
        StepKg = StepKg == DefaultStepKg ? null : StepKg,
    };

    /// <summary>Saves what's picked (the default, an own range or "No rep range") and the step; the usual step is kept as
    /// null.</summary>
    [RelayCommand]
    private async Task SaveAsync()
    {
        if (IsSaving) return;
        var setting = BuildSetting();
        IsSaving = true;
        try
        {
            var result = await _sets.SaveRepSettingAsync(_userId, _exerciseId, setting);
            if (!result.Success) { Error = result.Error; return; }
            Error = null;
            _saved(setting);
            _close();
        }
        catch (Exception) { Error = "Could not save the rep range."; }
        finally { IsSaving = false; }
    }
}
