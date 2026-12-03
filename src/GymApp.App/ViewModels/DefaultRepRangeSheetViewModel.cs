using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymApp.Core;
using GymApp.Services;

namespace GymApp.App.ViewModels;

/// <summary>
/// The default rep range sheet (0.28.0, backlog 5; section 1 of docs/mockups/PHASE_28_rep_range_default.html), opened
/// from Profile → Settings → Training: the picker and "Off". Every exercise without a setting of its own follows it.
/// Nothing is saved before Save.
/// </summary>
public partial class DefaultRepRangeSheetViewModel : ViewModelBase
{
    public const string StrengthNote =
        "Strength is for big lifts: Bench Press gets 4–6, a lateral raise stays at 8–12. Your own custom exercises get 4–6.";

    private readonly SetService _sets;
    private readonly int _userId;
    private readonly Action<RepRange?> _saved;
    private readonly Action _close;

    /// <param name="current">The default now; null: off.</param>
    /// <param name="saved">After Save, with what was saved (before the sheet closes).</param>
    public DefaultRepRangeSheetViewModel(SetService sets, int userId, RepRange? current, Action<RepRange?> saved, Action close)
    {
        _sets = sets;
        _userId = userId;
        _saved = saved;
        _close = close;
        Picker = new RepRangePickerViewModel(compound: true, current);
        Picker.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(RepRangePickerViewModel.Selected)) OnPropertyChanged(nameof(ShowStrengthNote));
        };
    }

    public RepRangePickerViewModel Picker { get; }
    public bool ShowStrengthNote => Picker.Selected?.Goal == RepGoal.Strength;

    [RelayCommand] private void Off() => Picker.SelectOff();

    [ObservableProperty] public partial string? Error { get; set; }
    [ObservableProperty] public partial bool IsSaving { get; set; }

    [RelayCommand] private void Cancel() => _close();
    [RelayCommand] private void Close() => _close();

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (IsSaving) return;
        var range = Picker.Range;
        IsSaving = true;
        try
        {
            var result = await _sets.SaveDefaultRepRangeAsync(_userId, range);
            if (!result.Success) { Error = result.Error; return; }
            Error = null;
            _saved(range);
            _close();
        }
        catch (Exception) { Error = "Could not save the rep range."; }
        finally { IsSaving = false; }
    }
}
