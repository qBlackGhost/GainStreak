using System;
using CommunityToolkit.Mvvm.Input;
using GymApp.Core;

namespace GymApp.App.ViewModels;

/// <summary>
/// The "How to do it" sheet (0.28.0, backlog 5b; a sheet from the bottom on phones): one built-in exercise's animation
/// (if it has one), Setup, Avoid and Breathe lines, one rest line and "Not medical advice.". Opened from the live workout's card
/// and the exercise page, through the shell's popup, so back and a tap on the dimmed page close it.
/// </summary>
public partial class HowToSheetViewModel : ViewModelBase
{
    private readonly Action _close;

    public HowToSheetViewModel(int exerciseId, string exerciseName, ExerciseInfo info, Action close, RepRange? reps = null)
    {
        ExerciseId = exerciseId;
        ExerciseName = exerciseName;
        Setup = info.Setup;
        Avoid = info.Avoid;
        Breathe = info.Breathe;
        RestText = ExerciseGuide.RestText(info.Compound, reps);
        _close = close;
    }

    /// <summary>The sheet for a built-in exercise; null for a custom one (or a built-in without lines).</summary>
    public static HowToSheetViewModel? For(int exerciseId, bool isBuiltIn, string exerciseName, Action close, RepRange? reps = null) =>
        ExerciseGuide.For(exerciseId, isBuiltIn) is { } info ? new HowToSheetViewModel(exerciseId, exerciseName, info, close, reps) : null;

    public int ExerciseId { get; }
    public string ExerciseName { get; }
    /// <summary>A looping animation above the lines (0.29.0), for the exercises that have one.</summary>
    public bool HasAnimation => ExerciseAnimations.Has(ExerciseId, isBuiltIn: true);
    public string Setup { get; }
    public string Avoid { get; }
    public string Breathe { get; }
    public string RestText { get; }
    public string Disclaimer => ExerciseGuide.Disclaimer;

    [RelayCommand] private void Close() => _close();
}
