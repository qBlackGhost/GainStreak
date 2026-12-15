using System;
using CommunityToolkit.Mvvm.Input;
using GymApp.Core;

namespace GymApp.App.ViewModels;

/// <summary>
/// The "How to do it" sheet (0.28.0, backlog 5b; a sheet from the bottom on phones): one built-in exercise's Setup,
/// Avoid and Breathe lines, one rest line and "Not medical advice.". Nothing else. Opened from the live workout's card
/// and the exercise page, through the shell's popup, so back and a tap on the dimmed page close it.
/// </summary>
public partial class HowToSheetViewModel : ViewModelBase
{
    private readonly Action _close;

    public HowToSheetViewModel(string exerciseName, ExerciseInfo info, Action close, RepRange? reps = null)
    {
        ExerciseName = exerciseName;
        Setup = info.Setup;
        Avoid = info.Avoid;
        Breathe = info.Breathe;
        RestText = ExerciseGuide.RestText(info.Compound, reps);
        _close = close;
    }

    /// <summary>The sheet for a built-in exercise; null for a custom one (or a built-in without lines).</summary>
    public static HowToSheetViewModel? For(int exerciseId, bool isBuiltIn, string exerciseName, Action close, RepRange? reps = null) =>
        ExerciseGuide.For(exerciseId, isBuiltIn) is { } info ? new HowToSheetViewModel(exerciseName, info, close, reps) : null;

    public string ExerciseName { get; }
    public string Setup { get; }
    public string Avoid { get; }
    public string Breathe { get; }
    public string RestText { get; }
    public string Disclaimer => ExerciseGuide.Disclaimer;

    [RelayCommand] private void Close() => _close();
}
