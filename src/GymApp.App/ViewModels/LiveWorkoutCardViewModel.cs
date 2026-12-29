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

/// <summary>One set chip on the live card: "W: 60×5", "1: 90×8", "2: —×—". Its state is only in its style: logged
/// (tinted), the set to do now (outlined; dashed while another set is being changed), being changed (inverse), later
/// (dashed, not tappable).</summary>
public partial class LiveSetChipViewModel(string text, bool isLogged, bool isNow, bool isEditing, bool isAnotherEditing,
    string accessibleName, Action? tap) : ObservableObject
{
    public string Text { get; } = text;
    public bool IsLogged { get; } = isLogged && !isEditing;
    public bool IsNow { get; } = isNow && !isAnotherEditing;
    public bool IsNowWhileEditing { get; } = isNow && isAnotherEditing;
    public bool IsEditing { get; } = isEditing;
    public bool IsLater { get; } = tap is null;
    public bool IsTappable => tap is not null;
    public string AccessibleName { get; } = accessibleName;

    [RelayCommand] private void Tap() => tap?.Invoke();
}

/// <summary>One piece of the workout bar on the finish and return sheets: an exercise, done or not, with the points
/// reached at it ("+2 pts") under it.</summary>
public record LiveMarkViewModel(bool IsDone, string? Label);

/// <summary>One exercise in the card's list: tap it to do it now.</summary>
public partial class LiveExerciseRowViewModel(string name, string status, bool isFilled, bool isCurrent, Action pick,
    string? insteadOf = null, bool isAdded = false, Action? remove = null, bool isPr = false) : ObservableObject
{
    public string Name { get; } = name;
    /// <summary>"instead of Cable Fly" under a swapped-in exercise (2d), "added today" under an added one (2e).</summary>
    public string? InsteadOfText { get; } = insteadOf is not null ? $"instead of {insteadOf}" : isAdded ? "added today" : null;
    public bool HasInsteadOf => InsteadOfText is not null;
    /// <summary>An exercise added for today with no sets yet: its ✕ takes it off again.</summary>
    public bool CanRemove => remove is not null;
    [RelayCommand] private void Remove() => remove?.Invoke();
    /// <summary>"Now", "Changing", "Skipped", "2 / 3 sets", "3 sets", or "" for a finished exercise (its ✓ says it).</summary>
    public string Status { get; } = status;
    public bool HasStatus => Status.Length > 0;
    public bool IsFilled { get; } = isFilled;
    /// <summary>A finished exercise whose best set today is a new PR (0.28.0): the yellow tag. Never before it's
    /// finished.</summary>
    public bool IsPr { get; } = isFilled && isPr;
    public bool IsCurrent { get; } = isCurrent;
    public bool IsOpen => !IsFilled && !IsCurrent;

    [RelayCommand] private void Pick() => pick();
}

/// <summary>
/// Phase 18's live workout card on Home (the "Home during a workout" artboard): one exercise and one set at a time,
/// Next, Skip for now, the exercises to pick from, and one link under them: Finish once half are filled, End workout
/// below that. Nothing here says the workout already counts or mentions points while it runs (it's logged silently at
/// half); the Finish sheet pushes for the whole workout. The service does the saving; this keeps only what's being typed.
/// </summary>
public partial class LiveWorkoutCardViewModel : ViewModelBase
{
    private readonly LiveWorkoutService _service;
    private readonly SetService _sets;
    private readonly ILocationProvider _location;
    private readonly Action _addGym;
    private readonly int _userId;
    private readonly Action<LiveWorkoutInfo> _changed;
    private readonly Func<LiveEndResult, Task> _ended;
    /// <summary>The user's unit for lifting weights (backlog 11): weights are typed and shown in it, stored in kg.</summary>
    private readonly UnitSystem _units;
    private string Unit => Units.WeightUnit(_units);

    public LiveWorkoutCardViewModel(LiveWorkoutService service, SetService sets, ILocationProvider location, int userId,
        LiveWorkoutInfo info, Action<LiveWorkoutInfo> changed, Func<LiveEndResult, Task> ended, Action addGym,
        Action<int, string>? swap = null, Action? add = null, Action<CheckInExerciseInfo, RepRange?>? howTo = null)
    {
        _service = service;
        _swap = swap;
        _howTo = howTo;
        _add = add;
        _sets = sets;
        _units = sets.UnitsFor(userId);
        _location = location;
        _addGym = addGym;
        _userId = userId;
        _changed = changed;
        _ended = ended;
        Info = info;
        Render();
        _ = LoadBarsAsync();
        _ = LoadOneSidedAsync();
        HintsLoaded = LoadHintsAsync();
        _ = CheckLocationAsync();
    }

    // ===== Verified at gym (18c): read at Start and at each Next until found, then never again =====

    /// <summary>"At Iron Gym ✓" once the phone was found at one of the user's gyms.</summary>
    [ObservableProperty] public partial string? VerifiedText { get; set; }
    /// <summary>A fix came, and it isn't near any of the user's gyms: "Add this gym".</summary>
    [ObservableProperty] public partial bool IsNotAtGym { get; set; }
    /// <summary>Location permission refused: the workout runs unverified, with a link to Settings.</summary>
    [ObservableProperty] public partial bool IsLocationOff { get; set; }
    /// <summary>Location is allowed, but only approximate: too vague to verify, so it isn't read. Links to Settings.</summary>
    [ObservableProperty] public partial bool IsPreciseOff { get; set; }
    /// <summary>No fix within 10 seconds yet, or one too vague to count (indoors); tried again at the next set.</summary>
    [ObservableProperty] public partial bool IsLocationPending { get; set; }

    public static readonly TimeSpan FixTimeout = TimeSpan.FromSeconds(10);
    private bool _checkingLocation;

    private async Task CheckLocationAsync()
    {
        ShowVerified();
        if (Info.IsVerified || !_location.IsSupported || _checkingLocation) return;
        if (!_location.HasPermission || !_location.IsPrecise)
        {
            IsLocationOff = !_location.HasPermission;
            IsPreciseOff = _location.HasPermission;
            IsNotAtGym = IsLocationPending = false;
            return;
        }
        IsLocationOff = IsPreciseOff = false;
        _checkingLocation = true;
        try
        {
            var fix = await _location.GetFixAsync(FixTimeout);
            // No fix, or one too vague to count (often indoors): not a sign of being elsewhere, so try again next set
            if (fix is null || !GymProximity.IsUsable(fix)) { IsLocationPending = !IsNotAtGym; return; }
            var info = await _service.VerifyAsync(_userId, fix);
            if (info is { IsVerified: true }) Apply(info, keepFields: true);
            else { IsNotAtGym = true; IsLocationPending = false; }
        }
        catch (Exception) { /* unverified this time; the next set tries again */ }
        finally
        {
            _checkingLocation = false;
            ShowVerified();
        }
    }

    private void ShowVerified()
    {
        VerifiedText = Info.VerifiedGymName is { } gym ? $"At {gym} ✓" : null;
        if (Info.IsVerified) IsNotAtGym = IsLocationOff = IsPreciseOff = IsLocationPending = false;
    }

    [RelayCommand] private void AddThisGym() => _addGym();
    [RelayCommand] private void OpenLocationSettings() => _location.OpenSettings();

    public LiveWorkoutInfo Info { get; private set; }

    // ===== The exercise on the card =====
    [ObservableProperty] public partial bool HasCurrent { get; set; }
    [ObservableProperty] public partial bool AllDone { get; set; }
    [ObservableProperty] public partial string ExerciseName { get; set; } = "";
    [ObservableProperty] public partial string SetLabel { get; set; } = "";
    /// <summary>The PR line (0.28.0, backlog 17): "85 kg × 6", the exercise's best on this split day (the all-time record when
    /// the day never did it); null until there is one. Replaces the "Last time, set N" line, whose data still feeds the
    /// prefill hints and the "Beat it" tag.</summary>
    [ObservableProperty] public partial string? PrText { get; set; }
    [ObservableProperty] public partial string? PrSpoken { get; set; }
    /// <summary>"↑ +2.5 kg on last time": the typed working set beats last time's matching one (the PR rule).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBeat))]
    public partial string? BeatText { get; set; }
    public bool HasBeat => BeatText is not null;
    [ObservableProperty] public partial bool BeatsWeight { get; set; }
    [ObservableProperty] public partial bool BeatsReps { get; set; }
    private SetEntry? _lastMatch;
    public ObservableCollection<LiveSetChipViewModel> Chips { get; } = new();
    /// <summary>"Tap a logged set to change it." under the chips: during the first 3 workouts only (0.29.0, L1).</summary>
    [ObservableProperty] public partial bool ShowChipHint { get; set; }
    /// <summary>"Tap an exercise to do it now." above the list: during the first 3 workouts only (0.29.0, L1).</summary>
    [ObservableProperty] public partial bool ShowListHint { get; set; }
    /// <summary>One of the user's first <see cref="LiveWorkoutRules.HintWorkouts"/> workouts; false until it's read, so
    /// someone past them never sees the hints flash.</summary>
    private bool _showHints;
    private bool _chipHintWanted;
    /// <summary>Done once the workout's number is read (tests await it).</summary>
    public Task HintsLoaded { get; }

    private async Task LoadHintsAsync()
    {
        try { _showHints = LiveWorkoutRules.ShowHints(await _service.WorkoutNumberAsync(_userId, Info.Id)); }
        catch (Exception) { _showHints = false; }
        ShowListHint = _showHints;
        ShowChipHint = _showHints && _chipHintWanted;
    }
    [ObservableProperty] public partial bool CanSkip { get; set; }

    // ===== Drop sets (0.28.0): "↓ Drop", then Log drop as often as wanted (up to 3), then Done =====

    /// <summary>The card is logging drops after the exercise's last working set.</summary>
    [ObservableProperty] public partial bool IsDropping { get; set; }
    /// <summary>"Cancel" before the first drop of the chain, "Done" after it.</summary>
    [ObservableProperty] public partial string DropBackLabel { get; set; } = "Cancel";
    [ObservableProperty] public partial bool CanLogDrop { get; set; }
    /// <summary>"↓ Drop" while changing the exercise's last working set: a drop can still be added to a set logged with Next.</summary>
    [ObservableProperty] public partial bool ShowDropInEdit { get; set; }
    /// <summary>Next, when no set is being changed and no drop is being logged.</summary>
    [ObservableProperty] public partial bool ShowNext { get; set; } = true;
    /// <summary>"↓ Drop" beside Next (0.28.0, backlog 17): on a working set, so it can be logged with a drop after it.</summary>
    [ObservableProperty] public partial bool ShowDropBeside { get; set; }

    /// <summary>The exercise on the card has all its sets: "All sets logged" and "Next: Leg press".</summary>
    [ObservableProperty] public partial bool IsCurrentFilled { get; set; }
    [ObservableProperty] public partial bool ShowFocusDone { get; set; }
    [ObservableProperty] public partial string BackLabel { get; set; } = "";

    // ===== The fields =====
    [ObservableProperty] public partial bool ShowInputs { get; set; }
    [ObservableProperty] public partial string WeightText { get; set; } = "";
    [ObservableProperty] public partial string RepsText { get; set; } = "";
    [ObservableProperty] public partial string RepsPlaceholder { get; set; } = "";

    // ===== One side at a time (0.28.0): one weight, left and right reps; RepsText is then the right side =====
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RepsLabel), nameof(RepsColumn), nameof(RepsSpan))]
    public partial bool IsOneSided { get; set; }
    [ObservableProperty] public partial string LeftRepsText { get; set; } = "";
    [ObservableProperty] public partial string LeftRepsPlaceholder { get; set; } = "";
    public string RepsLabel => IsOneSided ? "Right" : "Reps";
    /// <summary>The reps field's place in its two-column row: the whole row, or the right half beside Left.</summary>
    public int RepsColumn => IsOneSided ? 1 : 0;
    public int RepsSpan => IsOneSided ? 1 : 2;
    partial void OnLeftRepsTextChanged(string value) => Validate();

    /// <summary>The exercises of this workout done one side at a time, loaded with the card.</summary>
    private HashSet<int> _oneSided = [];

    /// <summary>Loads the exercises' per-user switches: one side at a time, and (0.28.0, backlog 5c) the rep ranges
    /// and weight steps. Again after a swap, an add and Home's refresh, since the exercise's page may have changed them.</summary>
    private async Task LoadOneSidedAsync()
    {
        try
        {
            var exerciseIds = Info.Exercises.Select(e => e.ExerciseId).ToList();
            var ids = await _sets.GetOneSidedAsync(_userId, exerciseIds);
            var reps = await _sets.GetRepSettingsAsync(_userId, exerciseIds);
            var sameSides = ids.SetEquals(_oneSided);
            if (sameSides && SameRepSettings(reps)) return;
            _oneSided = ids;
            _repSettings = reps;
            // A new range only adds or takes away the hint, so what's typed stays
            Render(keepFields: IsEditing || sameSides);
        }
        catch (Exception) { /* two-sided and no hint, as before */ }
    }

    private bool SameRepSettings(Dictionary<int, RepSetting> reps) =>
        reps.Count == _repSettings.Count && reps.All(x => _repSettings.TryGetValue(x.Key, out var y) && y == x.Value);

    // ===== Rep range and weight hint (0.28.0, backlog 5c) =====

    /// <summary>The rep ranges and weight steps the user set, by exercise; loaded with the one side switches.</summary>
    private Dictionary<int, RepSetting> _repSettings = new();
    private WeightAdvice? _advice;

    /// <summary>" · 8–12 reps" after "Set 2 of 3" while the next working set is on the card and the exercise has a
    /// range; empty otherwise.</summary>
    [ObservableProperty] public partial string SetRangeText { get; set; } = "";
    /// <summary>"↑ Try 62.5 kg" under the boxes, from the working set before; hidden inside the range, and while the
    /// weight box already holds the suggestion.</summary>
    [ObservableProperty] public partial string? WeightHintText { get; set; }
    [ObservableProperty] public partial bool ShowWeightHint { get; set; }
    /// <summary>The hint has a weight to put in the box (not "Try a harder version").</summary>
    [ObservableProperty] public partial bool CanUseWeightHint { get; set; }

    /// <summary>Fills the weight box with the suggestion (Per side: what goes on each side). Nothing is saved.</summary>
    [RelayCommand]
    private void UseWeightHint()
    {
        if (_advice?.WeightKg is { } kg && ShowInputs) WeightText = ShowWeight(kg);
    }

    private void ShowRepHint(LiveExercise? current, CheckInExerciseInfo? info, LiveSet? next, bool dropping)
    {
        _advice = null;
        SetRangeText = "";
        WeightHintText = null;
        if (current is null || info is null || next is not { Kind: SetKind.Working } || EditingIndex is not null || dropping
            || _repSettings.GetValueOrDefault(info.ExerciseId) is not { InUse: { } range } setting) return;
        SetRangeText = $" · {range.Text} reps";
        var step = WeightHint.StepInUnit(setting.StepKg ?? WeightHint.DefaultStepKg(info.ExerciseId, info.IsBuiltIn, info.Name), _units);
        _advice = WeightHint.After(WeightHint.BeforeNext(LiveWorkoutService.Ordered(current.TodaySets), info.LastSession), range, step);
        // The box starts on last time's matching set: a hint that is not beyond it (a "↑ Try 57.5" over a box that already
        // holds 60) would disagree with it, so it stays away (0.29.0, backlog 14)
        if (!WeightHint.AgreesWithBox(_advice, PrefillKg(current, info, next))) _advice = null;
        if (_advice is not null)
            WeightHintText = WeightHint.Text(_advice, RepRangeSheetViewModel.PerDumbbell(info.ExerciseId, info.IsBuiltIn, info.Name), units: _units);
    }

    // The line goes once the box stands for the suggested total (after Use), and comes back if the box changes
    private void UpdateWeightHint()
    {
        var filled = _advice?.WeightKg is { } kg && TryReadTotal(WeightText, out var typed) && Math.Abs(typed - kg) < 0.001;
        ShowWeightHint = _advice is not null && !filled;
        CanUseWeightHint = _advice?.WeightKg is not null;
    }
    [ObservableProperty] public partial bool IsValid { get; set; }
    [ObservableProperty] public partial bool IsSaving { get; set; }
    [ObservableProperty] public partial string? Error { get; set; }

    /// <summary>A logged set is open for changes (its index among today's sets, warm-ups first).</summary>
    [ObservableProperty] public partial int? EditingIndex { get; set; }
    [ObservableProperty] public partial bool IsEditing { get; set; }
    /// <summary>The open set's weight or reps differ: Cancel / Save set instead of "Logged ✓".</summary>
    [ObservableProperty] public partial bool EditChanged { get; set; }
    [ObservableProperty] public partial bool EditUnchanged { get; set; }
    [ObservableProperty] public partial bool NotEditing { get; set; } = true;
    private SetEntry? _editOriginal;

    partial void OnWeightTextChanged(string value)
    {
        UpdateTotalHint();
        Validate();
    }
    partial void OnRepsTextChanged(string value) => Validate();

    // ===== Bar exercises: the weight typed as the total, or per side plus the bar (like the Exercise screen) =====
    [ObservableProperty] public partial bool UsesBar { get; set; }

    /// <summary>A dumbbell exercise (0.27.1): "Per dumbbell" under the weight, since that's what people type.</summary>
    [ObservableProperty] public partial bool IsDumbbell { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTotalMode), nameof(WeightModeIndex), nameof(WeightLabel), nameof(ShowLockedBar))]
    public partial bool IsPerSide { get; set; }

    public bool IsTotalMode => !IsPerSide;
    /// <summary>For the Total / Per side pill: 0 = total, 1 = per side.</summary>
    public int WeightModeIndex => IsPerSide ? 1 : 0;
    public string WeightUnitText => Unit;
    public string WeightAutomationName => $"Weight in {Spoken}";
    public string BarAutomationName => $"Bar weight in {Unit}, optional";
    public string WeightLabel => IsPerSide ? $"Per side ({Unit})" : $"Weight ({Unit})";
    [ObservableProperty] public partial string BarText { get; set; } = "";
    [ObservableProperty] public partial string? BarError { get; set; }
    /// <summary>The exercise already has a set today: Total / Per side and the bar are fixed for the rest of it, so its
    /// sets are all typed the same way. <see cref="LockedModeText"/> says which.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChangeBar))]
    public partial bool IsBarLocked { get; set; }

    public bool CanChangeBar => UsesBar && !IsBarLocked;
    /// <summary>"🔒 Per side · 20 kg bar" above the weight: only for Per side (0.29.0, L7); Total is the usual mode and
    /// the label already says "Weight".</summary>
    public bool ShowLockedBar => UsesBar && IsBarLocked && IsPerSide;
    [ObservableProperty] public partial string LockedModeText { get; set; } = "";
    partial void OnUsesBarChanged(bool value)
    {
        OnPropertyChanged(nameof(CanChangeBar));
        OnPropertyChanged(nameof(ShowLockedBar));
    }
    partial void OnIsBarLockedChanged(bool value) => OnPropertyChanged(nameof(ShowLockedBar));

    /// <summary>Per side: "= 140 kg (60 × 2 + 20 bar)" under the weight.</summary>
    [ObservableProperty] public partial string? TotalHint { get; set; }

    /// <summary>The bar exercises' settings, loaded once; the exercise the shown mode belongs to.</summary>
    private readonly Dictionary<int, BarSetting> _bars = new();
    private int? _barExerciseId;
    private bool _syncingBar;
    private Task _barSave = Task.CompletedTask;

    private double? BarKg => Units.TryParseLift(BarText, _units, out var kg) ? kg : null;

    // ===== The list, Finish and End =====
    public ObservableCollection<LiveExerciseRowViewModel> Rows { get; } = new();
    [ObservableProperty] public partial bool CanFinish { get; set; }
    [ObservableProperty] public partial bool CanEnd { get; set; }
    [ObservableProperty] public partial bool CanNext { get; set; }
    [ObservableProperty] public partial bool CanSave { get; set; }

    [ObservableProperty] public partial bool IsFinishOpen { get; set; }
    [ObservableProperty] public partial bool IsEndOpen { get; set; }
    [ObservableProperty] public partial string FinishTitle { get; set; } = "";
    /// <summary>The line under the bar; null when the bar and the buttons say it all.</summary>
    [ObservableProperty] public partial string? FinishText { get; set; }
    [ObservableProperty] public partial bool FinishPartial { get; set; }
    [ObservableProperty] public partial string? SheetError { get; set; }

    public int Filled => Info.Status.Filled;
    public int Total => Info.Status.Total;
    /// <summary>"2 of 4 exercises", under the arc.</summary>
    public string ProgressText => $"{Filled} of {Total} exercise{(Total == 1 ? "" : "s")}";

    // ===== What stopping now means: the bar and the buttons of the finish, end and return sheets (0.29.0) =====

    /// <summary>Exercises still needed for the full points; 0 once they are reached, or when the workout isn't verified
    /// (it earns the same either way).</summary>
    private int MoreForFull => Info.IsVerified ? Math.Max(0, CheckInRule.RequiredForFull(Total) - Filled) : 0;
    private bool Counts => Info.Status.CanLog;

    /// <summary>One piece per exercise, the finished ones first, with the points marks while there is one left to reach.</summary>
    public IReadOnlyList<LiveMarkViewModel> Marks
    {
        get
        {
            var half = CheckInRule.RequiredFor(Total);
            var full = CheckInRule.RequiredForFull(Total);
            var showMarks = !Counts || MoreForFull > 0;
            return Enumerable.Range(1, Total).Select(n => new LiveMarkViewModel(n <= Filled,
                !showMarks ? null
                : Info.IsVerified && n == full ? $"+{PointsCalculator.WorkoutPoints} pts"
                : n == half ? $"+{PointsCalculator.ReducedWorkoutPoints} pts"
                : null)).ToList();
        }
    }

    /// <summary>"2 of 5 done · next: Leg press"</summary>
    public string DoneText => $"{Filled} of {Total} done" + (NextExerciseName is { } next ? $" · next: {next}" : "");

    /// <summary>"1 more for +5 pts", between half and full points of a verified workout; null otherwise.</summary>
    public string? MoreText => Counts && MoreForFull > 0 ? $"{MoreForFull} more for +{PointsCalculator.WorkoutPoints} pts" : null;
    public bool HasMoreText => MoreText is not null;

    /// <summary>"+2 pts": what finishing now earns.</summary>
    public string PointsNowText =>
        $"+{PointsCalculator.WorkoutPointsFor(new WorkoutRecord(Info.Date, Filled, Total, Info.IsVerified))} pts";

    /// <summary>Below half, stopping logs nothing: End workout instead of Finish now.</summary>
    public bool WouldNotCount => !Counts;
    public bool WouldCount => Counts;

    /// <summary>Not finishing this workout puts a streak at risk (<see cref="MissedDayService.RiskAsync"/>); Home sets it.
    /// False on a rest day, with no streak, or when the day is already logged.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(EndResultText))]
    public partial bool StreakAtRisk { get; set; }

    /// <summary>"0 pts · streak at risk · sets kept", on the return popup's End workout.</summary>
    public string EndResultText => StreakAtRisk ? "0 pts · streak at risk · sets kept" : "0 pts · sets kept";

    /// <summary>The finish sheet names the points on its button: after "Start cardio", or when more can still be earned.</summary>
    public bool ShowFinishPoints => StartCardioAfter || MoreText is not null;

    /// <summary>"≈ 20 min left", in a pill under the arc (0.28.0); null once every set is done.</summary>
    public string? TimeLeft => Info.TimeLeft;
    /// <summary>The share of exercises filled, for the arc on Home. It moves only when an exercise is completed (0.28.0),
    /// after the page has scrolled to the top.</summary>
    public double Progress => Total == 0 ? 0 : (double)Filled / Total;

    /// <summary>Back closes a sheet, then a set being changed.</summary>
    public bool CloseOnBack()
    {
        if (IsFinishOpen || IsEndOpen) { CloseSheet(); return true; }
        if (IsEditing) { CancelEdit(); return true; }
        if (IsDropping) { _ = EndDropAsync(); return true; }
        return false;
    }

    /// <summary>The exercise on the card, for "next: Bench press"; null when every exercise is done.</summary>
    public string? NextExerciseName => CurrentInfo?.Name;

    // ===== How to do it (0.28.0, backlog 5b) =====

    /// <summary>Opens the sheet for the exercise on the card (the shell's popup); null where the head has no tips.</summary>
    private readonly Action<CheckInExerciseInfo, RepRange?>? _howTo;
    /// <summary>The "How to do it" link under the exercise name: built-in exercises only.</summary>
    [ObservableProperty] public partial bool HasHowTo { get; set; }

    [RelayCommand]
    private void OpenHowTo()
    {
        if (HasHowTo && CurrentInfo is { } info) _howTo?.Invoke(info, _repSettings.GetValueOrDefault(info.ExerciseId)?.InUse);
    }

    // ===== Quick swap (0.28.0, backlog 2d) =====

    /// <summary>Opens the picker for the exercise on the card (its id and name); null where the head has no picker.</summary>
    private readonly Action<int, string>? _swap;
    [ObservableProperty] public partial bool CanSwap { get; set; }
    /// <summary>"Instead of Cable Fly" on a swapped-in exercise, with Undo until its first set.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSwapped))]
    public partial string? InsteadOfText { get; set; }
    public bool IsSwapped => InsteadOfText is not null;
    [ObservableProperty] public partial bool CanUndoSwap { get; set; }

    [RelayCommand]
    private void Swap()
    {
        if (CurrentInfo is { } info) _swap?.Invoke(info.ExerciseId, info.Name);
    }

    /// <summary>The picker's choice: <paramref name="exerciseId"/> is done as <paramref name="replacementId"/> today.</summary>
    public async Task SwapToAsync(int exerciseId, int replacementId, (int Warmup, int Working)? sets = null)
    {
        try
        {
            if (await _service.SwapAsync(_userId, exerciseId, replacementId, sets) is { } info)
            {
                EditingIndex = null;
                _editOriginal = null;
                IsDropping = false;
                Error = null;
                Apply(info);
                _ = LoadBarsAsync();
                _ = LoadOneSidedAsync();
            }
            else Error = "Could not swap the exercise.";
        }
        catch (Exception) { Error = "Could not swap the exercise."; }
    }

    // ===== Add an exercise for today (0.28.0, backlog 2e) =====

    /// <summary>Opens the picker to add exercises; null where the head has no picker.</summary>
    private readonly Action? _add;
    public bool CanAdd => _add is not null;

    [RelayCommand] private void AddExercise() => _add?.Invoke();

    /// <summary>The picker's choices join the end of today's workout.</summary>
    public async Task AddExercisesAsync(IReadOnlyList<int> exerciseIds, IReadOnlyList<LiveSetupChoice>? setup = null)
    {
        try
        {
            if (await _service.AddExercisesAsync(_userId, exerciseIds, setup) is { } info)
            {
                Error = null;
                Apply(info, keepFields: !IsDropping && EditingIndex is null);
                _ = LoadBarsAsync();
                _ = LoadOneSidedAsync();
            }
            else Error = "Could not add the exercises.";
        }
        catch (Exception) { Error = "Could not add the exercises."; }
    }

    private async Task RemoveAddedAsync(int exerciseId)
    {
        try
        {
            if (await _service.RemoveAddedAsync(_userId, exerciseId) is { } info) Apply(info, keepFields: Current?.ExerciseId != exerciseId);
        }
        catch (Exception) { Error = "Could not remove the exercise."; }
    }

    [RelayCommand]
    private Task UndoSwapAsync() =>
        CurrentInfo is { InsteadOfId: { } planned } info ? SwapToAsync(info.ExerciseId, planned) : Task.CompletedTask;

    private LiveExercise? Current => LiveWorkoutRules.Current(Info.Plan, Info.CurrentExerciseId, Info.SkippedExerciseIds);

    private CheckInExerciseInfo? CurrentInfo => Current is { } c ? Info.Exercises.First(e => e.ExerciseId == c.ExerciseId) : null;

    /// <summary>A set (or a drop) was just saved (0.28.0): Home scrolls up to show the progress ring filling.</summary>
    public event EventHandler? SetLogged;

    /// <summary>The set being saved completes its exercise; raised just before the new numbers apply, so Home can hold
    /// the ring's fill until the page has scrolled to the top.</summary>
    public event EventHandler? ExerciseCompleting;

    /// <summary>A set saved with "↓ Drop" is on its way to drops (0.29.0, backlog 6): when it completes its exercise, the
    /// ring moves only once the drops are done, not before them.</summary>
    private bool _dropFollows;
    private bool _ringDeferred;

    /// <summary>Raises <see cref="SetLogged"/>, except while a completed exercise's ring is waiting for its drops.</summary>
    private void RaiseSetLogged()
    {
        if (_ringDeferred)
        {
            if (IsDropping || _dropFollows) return;
            _ringDeferred = false;
        }
        SetLogged?.Invoke(this, EventArgs.Empty);
    }

    private void Apply(LiveWorkoutInfo info, bool keepFields = false)
    {
        Info = info;
        Render(keepFields);
        _changed(info);
    }

    private void Render(bool keepFields = false)
    {
        var plan = Info.Plan;
        var order = LiveWorkoutRules.Order(plan, Info.SkippedExerciseIds);
        var current = Current;
        var info = CurrentInfo;

        // Drops only while the exercise's last set is a working set or a drop, and not while a set is being changed
        if (IsDropping && (current is null || EditingIndex is not null || !LiveWorkoutRules.CanAddDrop(current.TodaySets)))
            IsDropping = false;
        var dropping = IsDropping;
        IsOneSided = current is not null && _oneSided.Contains(current.ExerciseId);

        HasCurrent = current is not null;
        AllDone = current is null;
        HasHowTo = _howTo is not null && info is not null && ExerciseGuide.For(info.ExerciseId, info.IsBuiltIn) is not null;
        IsCurrentFilled = current is { IsFilled: true };
        var nextUp = order.FirstOrDefault(e => !e.IsFilled && e.ExerciseId != current?.ExerciseId);
        BackLabel = nextUp is null ? "Back to the workout" : $"Next: {NameOf(nextUp.ExerciseId)}";

        Chips.Clear();
        if (current is not null && info is not null)
        {
            ExerciseName = info.Name;
            BuildChips(current, info);
        }
        else
        {
            ExerciseName = "";
            PrText = PrSpoken = null;
        }

        var next = current is null ? null : LiveWorkoutRules.NextSet(current);
        var dropsSoFar = current?.DropsAfterLastWorking ?? 0;
        SetLabel = EditingIndex is { } e && info is not null ? $"Changing {SetName(info, e, lower: true)}"
            : current is null ? ""
            : dropping ? dropsSoFar == 0 ? $"Drop after set {current.LoggedWorking}" : $"Drop {dropsSoFar + 1} after set {current.LoggedWorking}"
            : next is null ? "All sets logged"
            : next.Kind == SetKind.Warmup
                ? current.WarmupSets > 1 ? $"Warm-up {next.Number}" : "Warm-up"
                : $"Set {next.Number}";   // 0.29.0 (L5): no "of 3", the chips show the count

        ShowInputs = current is not null && (next is not null || EditingIndex is not null || dropping);
        _chipHintWanted = next is not null && EditingIndex is null && !dropping && current!.TodaySets.Count > 0;
        ShowChipHint = _showHints && _chipHintWanted;
        CanSkip = next is not null && EditingIndex is null && !dropping && order.Count(x => !x.IsFilled) > 1;
        CanSwap = _swap is not null && current is not null && next is not null && EditingIndex is null && !dropping;
        InsteadOfText = info?.InsteadOf is { } instead ? $"Instead of {instead}" : null;
        CanUndoSwap = info is { InsteadOfId: not null } && current is { TodaySets.Count: 0 };
        IsEditing = EditingIndex is not null;
        NotEditing = !IsEditing;
        ShowNext = NotEditing && !dropping;
        ShowDropBeside = ShowNext && next is { Kind: SetKind.Working };
        ShowFocusDone = IsCurrentFilled && !IsEditing && !dropping;
        DropBackLabel = dropsSoFar == 0 ? "Cancel" : "Done";
        ShowDropInEdit = false;
        if (current is not null && EditingIndex is { } editAt && LiveWorkoutRules.CanAddDrop(current.TodaySets))
        {
            var logged = LiveWorkoutService.Ordered(current.TodaySets);
            ShowDropInEdit = editAt < logged.Count && logged[editAt].Kind == SetKind.Working
                && logged.Skip(editAt + 1).All(x => x.Kind == SetKind.Drop);
        }
        SyncBar(info);
        IsBarLocked = current is { TodaySets.Count: > 0 };
        LockedModeText = !IsPerSide ? "Total weight"
            : BarKg is { } lockedBar and > 0 ? $"Per side · {Kg(lockedBar)} {Unit} bar" : "Per side";
        ShowLastTime(info, next, dropping);
        ShowRepHint(current, info, next, dropping);
        if (!keepFields) Prefill(current, info, next);
        UpdateBeat();

        // The list keeps the plan's order (0.27.1): a skipped exercise stays where it is, marked Skipped, and still
        // comes back after the others (LiveWorkoutRules.Current)
        Rows.Clear();
        foreach (var x in plan)
        {
            var isCurrent = x.ExerciseId == current?.ExerciseId;
            var skipped = Info.SkippedExerciseIds.Contains(x.ExerciseId) && !x.IsFilled && !isCurrent;
            var done = Math.Min(x.LoggedWorking, x.PlannedWorking);
            // 0.29.0 (L6): a finished row has only its ✓ (and PR tag); "Changing" like the card while a set is changed
            var status = isCurrent ? (EditingIndex is not null ? "Changing" : x.IsFilled ? "" : "Now")
                : x.IsFilled ? ""
                : skipped ? "Skipped"
                : x.TodaySets.Count > 0 ? $"{done} / {x.PlannedWorking} {(x.PlannedWorking == 1 ? "set" : "sets")}"
                : x.PlannedWorking == 1 ? "1 set" : $"{x.PlannedWorking} sets";
            var id = x.ExerciseId;
            var ex = Info.Exercises.FirstOrDefault(e => e.ExerciseId == id);
            Rows.Add(new LiveExerciseRowViewModel(NameOf(id), status, x.IsFilled, isCurrent, () => _ = PickAsync(id),
                ex?.InsteadOf, ex?.IsAdded ?? false,
                ex is { IsAdded: true } && x.TodaySets.Count == 0 && _add is not null ? () => _ = RemoveAddedAsync(id) : null,
                ex?.IsPr ?? false));
        }

        CanFinish = current is not null && Info.Status.CanLog;
        CanStartCardio = Info.Status.CanLog;
        CanEnd = !Info.Status.CanLog;
        OnPropertyChanged(nameof(Filled));
        OnPropertyChanged(nameof(Total));
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(TimeLeft));
        foreach (var name in SheetProperties) OnPropertyChanged(name);
        Validate();
    }

    private static readonly string[] SheetProperties = [nameof(Marks), nameof(DoneText), nameof(MoreText), nameof(HasMoreText),
        nameof(PointsNowText), nameof(WouldNotCount), nameof(WouldCount), nameof(ShowFinishPoints)];

    private string NameOf(int exerciseId) => Info.Exercises.FirstOrDefault(e => e.ExerciseId == exerciseId)?.Name ?? "Exercise";

    /// <summary>The chips: today's sets in the card's order (warm-ups first, each drop after its working set), then the
    /// drop being logged, then the planned working sets still to do.</summary>
    private void BuildChips(LiveExercise current, CheckInExerciseInfo info)
    {
        var logged = LiveWorkoutService.Ordered(current.TodaySets);
        var warmups = logged.Count(s => s.Kind == SetKind.Warmup);
        var next = LiveWorkoutRules.NextSet(current);
        // Number: a warm-up's or working set's own number; a drop's is the working set it follows
        var slots = new List<(SetKind Kind, int Number, SetEntry? Set, int? Index)>();
        for (var i = 0; i < Math.Max(current.WarmupSets, warmups); i++)
            slots.Add((SetKind.Warmup, i + 1, i < warmups ? logged[i] : null, i < warmups ? i : null));
        var working = 0;
        for (var i = warmups; i < logged.Count; i++)
        {
            if (logged[i].Kind == SetKind.Working) working++;
            slots.Add((logged[i].Kind, working, logged[i], i));
        }
        if (IsDropping) slots.Add((SetKind.Drop, working, null, null));
        for (var n = working + 1; n <= current.PlannedWorking; n++)
            slots.Add((SetKind.Working, n, null, null));

        foreach (var (kind, number, set, index) in slots)
        {
            var isNow = set is null && (kind == SetKind.Drop
                ? IsDropping
                : !IsDropping && next is { } n && n.Kind == kind && n.Number == number);
            var editing = index is not null && index == EditingIndex;
            var name = SetName(info, kind, number);
            Action? tap = set is not null && index is { } at ? () => StartEdit(at, set)
                : isNow ? CancelEdit
                : null;
            var numbers = set is null ? "—×—" : ChipNumbers(set);
            var text = kind == SetKind.Drop ? $"↓ {numbers}"
                : $"{(kind == SetKind.Warmup ? "W" : number.ToString(CultureInfo.InvariantCulture))}: {numbers}";
            Chips.Add(new LiveSetChipViewModel(text, set is not null, isNow, editing, EditingIndex is not null && !editing,
                set is null ? name : $"Change {name.ToLowerInvariant()}, {SpokenNumbers(set)}", tap));
        }
    }

    /// <summary>"80×8", or "20×12/10" (left/right) for a set done one side at a time.</summary>
    private string ChipNumbers(SetEntry s) =>
        $"{Kg(s.WeightKg)}×{PerHand.Reps(s.Reps, s.Left, s.Right)}";

    private string SpokenNumbers(SetEntry s) =>
        s.Left is { } l && s.Right is { } r ? $"{Kg(s.WeightKg)} {Spoken}, left {l}, right {r}" : $"{Kg(s.WeightKg)} {Spoken} × {s.Reps}";

    private static string SetName(CheckInExerciseInfo info, SetKind kind, int number) => kind switch
    {
        SetKind.Warmup => info.WarmupSets > 1 ? $"Warm-up {number}" : "Warm-up",
        SetKind.Drop => $"Drop after set {number}",
        _ => $"Set {number}",
    };

    private string SetName(CheckInExerciseInfo info, int index, bool lower)
    {
        var sets = LiveWorkoutService.Ordered(info.TodaySets);
        if (index >= sets.Count) return "set";
        var set = sets[index];
        // A drop is named after the working set it follows
        var number = sets.Take(index + 1).Count(s => s.Kind == (set.Kind == SetKind.Drop ? SetKind.Working : set.Kind));
        var name = SetName(info, set.Kind, number);
        return lower ? name.ToLowerInvariant() : name;
    }

    /// <summary>The PR line, and last time's set for the one on the card (the same kind and number, else the last one of
    /// that kind) for the "Beat it" tag. The set being changed, else the next one; none for a drop.</summary>
    private void ShowLastTime(CheckInExerciseInfo? info, LiveSet? next, bool dropping)
    {
        _lastMatch = null;
        PrText = info?.PrNow is { } pr ? PerHand.Set(Kg(pr.WeightKg), pr.Reps, pr.Left, pr.Right, Unit) : null;
        PrSpoken = info?.PrNow is { } p ? $"PR: {PerHand.Spoken(Kg(p.WeightKg), p.Reps, p.Left, p.Right, Unit)}" : null;
        if (info is null || dropping) return;
        (SetKind kind, int number)? target = next is null ? null : (next.Kind, next.Number);
        if (EditingIndex is { } index)
        {
            var today = LiveWorkoutService.Ordered(info.TodaySets);
            target = index < today.Count && today[index].Kind != SetKind.Drop
                ? (today[index].Kind, today.Take(index + 1).Count(s => s.Kind == today[index].Kind))
                : null;
        }
        if (target is not { } t) return;
        var last = info.LastSession.Where(s => s.Kind == t.kind).ToList();
        _lastMatch = last.ElementAtOrDefault(t.number - 1) ?? last.LastOrDefault();
    }

    /// <summary>Option B of the "Beat it" hint: when the typed working set beats last time's matching one (a heavier
    /// weight, or more reps at the same weight), its box gets a lime edge and a tag says by how much.</summary>
    private void UpdateBeat()
    {
        string? text = null;
        bool weight = false, reps = false;
        if (_lastMatch is { Kind: SetKind.Working } m && !IsDropping && Input(SetKind.Working) is { } typed
            && PrCalculator.Beats(typed.WeightKg, typed.CountedReps,
                new PrEntry(m.Date, m.WeightKg, m.Reps, 0, PrEntryKind.Pr, m.Left, m.Right), typed.Left, typed.Right))
        {
            if (typed.WeightKg > m.WeightKg)
            {
                weight = true;
                text = $"↑ +{Kg(typed.WeightKg - m.WeightKg)} {Unit} on last time";
            }
            else
            {
                reps = true;
                var more = typed.Left is null && m.Left is null ? typed.CountedReps - m.Reps
                    : PerHand.TotalReps(typed.CountedReps, typed.Left, typed.Right) - m.TotalReps;
                text = $"↑ +{more} {(more == 1 ? "rep" : "reps")} on last time";
            }
        }
        BeatsWeight = weight;
        BeatsReps = reps;
        BeatText = text;
    }

    /// <summary>The weight from the set before it today (same kind), else the same set last time; reps stay empty with
    /// last time's as the placeholder.</summary>
    private void Prefill(LiveExercise? current, CheckInExerciseInfo? info, LiveSet? next)
    {
        Error = null;
        if (EditingIndex is not null) return;
        if (IsDropping && current is not null && LiveWorkoutService.Ordered(current.TodaySets).LastOrDefault() is { } previous)
        {
            // The drop that followed this set last workout when there was one, else about 20% lighter than the set before
            var lastDrop = LastDrop(current, info);
            WeightText = ShowWeight(lastDrop?.WeightKg ?? DropTotal(previous.WeightKg));
            SetRepsHints(lastDrop ?? previous);
            return;
        }
        if (current is null || info is null || next is null)
        {
            WeightText = "";
            SetRepsHints(null);
            return;
        }
        // Set N of the last workout, set by set (0.28.0, backlog 17); with fewer sets then, the set before it today (the
        // weight) and last time's last set of that kind (the reps hint)
        var last = info.LastSession.Where(s => s.Kind == next.Kind).ToList();
        var hint = last.ElementAtOrDefault(next.Number - 1) ?? last.LastOrDefault();
        var kg = PrefillKg(current, info, next);
        WeightText = kg is { } w ? ShowWeight(w) : "";
        SetRepsHints(hint);
    }

    /// <summary>The weight the box starts on for a working or warm-up set: set N of the last workout; with fewer sets
    /// then, the set before it today, else last time's last set of that kind. Null when there is nothing to go by.</summary>
    private static double? PrefillKg(LiveExercise current, CheckInExerciseInfo info, LiveSet? next)
    {
        if (next is null) return null;
        var today = current.TodaySets.Where(s => s.Kind == next.Kind).OrderBy(s => s.SetNumber).LastOrDefault();
        var last = info.LastSession.Where(s => s.Kind == next.Kind).ToList();
        return last.ElementAtOrDefault(next.Number - 1)?.WeightKg ?? today?.WeightKg ?? last.LastOrDefault()?.WeightKg;
    }

    /// <summary>Last workout's drop at the same place: drop k after working set N, for the drop on the card now (the k-th
    /// drop after today's N-th working set).</summary>
    private static SetEntry? LastDrop(LiveExercise current, CheckInExerciseInfo? info)
    {
        if (info is null) return null;
        var today = LiveWorkoutService.Ordered(current.TodaySets).Where(s => s.Kind != SetKind.Warmup).ToList();
        var workingSoFar = today.Count(s => s.Kind == SetKind.Working);
        var dropsSoFar = current.DropsAfterLastWorking ?? 0;
        var last = LiveWorkoutService.Ordered(info.LastSession).Where(s => s.Kind != SetKind.Warmup).ToList();
        var seen = 0;
        var drop = 0;
        foreach (var s in last)
        {
            if (s.Kind == SetKind.Working) { seen++; drop = 0; continue; }
            if (seen == workingSoFar && ++drop == dropsSoFar + 1) return s;
        }
        return null;
    }

    /// <summary>Empty reps, with <paramref name="from"/>'s as the hints (each side's, for one side at a time).</summary>
    private void SetRepsHints(SetEntry? from)
    {
        RepsText = "";
        LeftRepsText = "";
        RepsPlaceholder = (from?.Right ?? from?.Reps)?.ToString(CultureInfo.InvariantCulture) ?? "";
        LeftRepsPlaceholder = (from?.Left ?? from?.Reps)?.ToString(CultureInfo.InvariantCulture) ?? "";
    }

    private SetInput? Input(SetKind kind)
    {
        if (!TryReadTotal(WeightText, out var kg)) return null;
        if (!IsOneSided)
            return NumberParsing.TryParseReps(RepsText, out var reps) ? new SetInput(kind, reps, kg) : null;
        // One side can fail at 0, but not both
        return TryParseSide(LeftRepsText, out var left) && TryParseSide(RepsText, out var right) && Math.Max(left, right) > 0
            ? new SetInput(kind, Math.Max(left, right), kg, left, right)
            : null;
    }

    private static bool TryParseSide(string text, out int reps) =>
        int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out reps) && reps <= SetService.MaxReps;

    /// <summary>The total the weight field stands for, whichever way it's typed.</summary>
    /// <summary>The drop's total. In pounds, per side mode drops what goes on each side to a 5 lb step, so the plates stay round.</summary>
    private double DropTotal(double previousKg)
    {
        if (_units != UnitSystem.Imperial || !IsPerSide || BarError is not null)
            return LiveWorkoutRules.DropWeight(previousKg, _units);
        var side = LiveWorkoutRules.DropWeight(BarWeight.PerSide(previousKg, BarKg), _units);
        return BarWeight.Total(side, BarKg);
    }

    private bool TryReadTotal(string text, out double totalKg)
    {
        if (!Units.TryParseLift(text, _units, out totalKg)) return false;
        if (!IsPerSide) return true;
        if (BarError is not null) return false;
        totalKg = BarWeight.Total(totalKg, BarKg);
        return true;
    }

    /// <summary>A total as the weight field shows it: the total, or what goes on each side.</summary>
    private string ShowWeight(double totalKg) => Kg(IsPerSide ? BarWeight.PerSide(totalKg, BarKg) : totalKg);

    /// <summary>Shows the mode saved for the exercise on the card, keeping what was typed as the same total.</summary>
    private void SyncBar(CheckInExerciseInfo? info)
    {
        var id = info?.ExerciseId;
        if (id == _barExerciseId) return;
        var typed = TryReadTotal(WeightText, out var total) ? total : (double?)null;
        _barExerciseId = id;
        _syncingBar = true;
        UsesBar = info is not null && BarWeight.UsesBar(info.Name);
        IsDumbbell = info is not null && BarWeight.UsesDumbbells(info.Name);
        var setting = id is { } x && UsesBar ? _bars.GetValueOrDefault(x, BarSetting.Total) : BarSetting.Total;
        IsPerSide = setting.PerSide;
        BarText = setting.BarKg is { } bar ? Units.BarNumber(bar, _units) : "";
        BarError = null;
        _syncingBar = false;
        if (typed is { } kg) WeightText = ShowWeight(kg);
        UpdateTotalHint();
    }

    private async Task LoadBarsAsync()
    {
        try
        {
            foreach (var e in Info.Exercises.Where(e => BarWeight.UsesBar(e.Name)))
                _bars[e.ExerciseId] = await _sets.GetBarSettingAsync(_userId, e.ExerciseId);
            _barExerciseId = -1;   // shows the loaded mode for the exercise on the card
            SyncBar(CurrentInfo);
            Validate();
        }
        catch (Exception) { /* the total, as before */ }
    }

    [RelayCommand] private void SetTotalMode() => SwitchWeightMode(perSide: false);
    [RelayCommand] private void SetPerSideMode() => SwitchWeightMode(perSide: true);

    // What you typed keeps its meaning: 140 total becomes 60 per side on a 20 kg bar, and back
    private void SwitchWeightMode(bool perSide)
    {
        if (IsPerSide == perSide || !CanChangeBar) return;
        var typed = TryReadTotal(WeightText, out var total) ? total : (double?)null;
        _syncingBar = true;
        IsPerSide = perSide;
        _syncingBar = false;
        if (typed is { } kg) WeightText = ShowWeight(kg);
        UpdateTotalHint();
        Validate();
        QueueBarSave();
    }

    // A new bar weight keeps the per side number, so the total changes with it
    partial void OnBarTextChanged(string value)
    {
        if (_syncingBar || IsBarLocked) return;
        BarError = string.IsNullOrWhiteSpace(value) || BarKg is not null ? null : $"Enter the bar in {Unit}, or leave it empty.";
        UpdateTotalHint();
        Validate();
        if (BarError is null) QueueBarSave();
    }

    private void UpdateTotalHint()
    {
        if (!IsPerSide || BarError is not null || !Units.TryParseLift(WeightText, _units, out var side)) { TotalHint = null; return; }
        var bar = BarKg ?? 0;
        TotalHint = $"= {Kg(BarWeight.Total(side, bar))} {Unit} ({Kg(side)} × 2{(bar > 0 ? $" + {Kg(bar)} bar" : "")})";
    }

    // Saves run one after another (typing the bar saves on each key), so the last value wins
    private void QueueBarSave()
    {
        if (_barExerciseId is not { } id) return;
        var setting = new BarSetting(IsPerSide, BarKg);
        _bars[id] = setting;
        var previous = _barSave;
        _barSave = SaveBarAsync(previous, id, setting);
    }

    private async Task SaveBarAsync(Task previous, int exerciseId, BarSetting setting)
    {
        try
        {
            await previous;
            var r = await _sets.SaveBarSettingAsync(_userId, exerciseId, setting);
            if (!r.Success) BarError = Units.AsUnit(r.Error, _units);
        }
        catch (Exception)
        {
            BarError = "Could not save the bar weight.";
        }
    }

    private void Validate()
    {
        UpdateWeightHint();
        IsValid = Input(SetKind.Working) is not null;
        UpdateBeat();
        EditChanged = IsEditing && _editOriginal is { } o && (!TryReadTotal(WeightText, out var kg)
            || Math.Abs(kg - o.WeightKg) > 0.001 || RepsText.Trim() != (IsOneSided ? o.Right ?? o.Reps : o.Reps).ToString(CultureInfo.InvariantCulture)
            || IsOneSided && LeftRepsText.Trim() != (o.Left ?? o.Reps).ToString(CultureInfo.InvariantCulture));
        EditUnchanged = IsEditing && !EditChanged;
        CanNext = IsValid && !IsSaving && ShowInputs && !IsEditing && !IsDropping;
        CanLogDrop = IsValid && !IsSaving && IsDropping;
        CanSave = IsValid && !IsSaving && IsEditing;
    }

    private void StartEdit(int index, SetEntry set)
    {
        IsDropping = false;
        EditingIndex = index;
        _editOriginal = set;
        Render(keepFields: true);
        WeightText = ShowWeight(set.WeightKg);
        RepsText = (IsOneSided ? set.Right ?? set.Reps : set.Reps).ToString(CultureInfo.InvariantCulture);
        LeftRepsText = (set.Left ?? set.Reps).ToString(CultureInfo.InvariantCulture);
        Error = null;
        Validate();
    }

    /// <summary>"Logged ✓" or Cancel: back to the set to do now.</summary>
    [RelayCommand]
    private void CancelEdit()
    {
        if (EditingIndex is null) return;
        EditingIndex = null;
        _editOriginal = null;
        Render();
    }

    [RelayCommand]
    private async Task NextAsync() => await SaveAsync(null);

    /// <summary>"↓ Drop" beside Next: logs the set on the card, then goes straight to the drop after it (going back to the
    /// exercise when that set filled it and moved the card on).</summary>
    [RelayCommand]
    private async Task LogAndDropAsync()
    {
        if (Current is not { } current) return;
        var id = current.ExerciseId;
        _dropFollows = true;
        try { if (!await SaveAsync(null)) return; }
        finally { _dropFollows = false; }
        await StartDropAsync(id);
        if (!IsDropping && _ringDeferred) RaiseSetLogged();   // the drop could not start: the ring must not stay held
    }

    /// <summary>"↓ Drop" while changing the exercise's last working set (a set logged with Next): saves the change, if
    /// any, then goes to the drop after it.</summary>
    [RelayCommand]
    private async Task EditAndDropAsync()
    {
        if (Current is not { } current || EditingIndex is not { } at) return;
        var id = current.ExerciseId;
        _dropFollows = true;
        try
        {
            if (EditChanged) { if (!await SaveAsync(at)) return; }
            else { EditingIndex = null; _editOriginal = null; }
        }
        finally { _dropFollows = false; }
        await StartDropAsync(id);
        if (!IsDropping && _ringDeferred) RaiseSetLogged();
    }

    [RelayCommand]
    private async Task SaveEditAsync() => await SaveAsync(EditingIndex);

    private async Task<bool> SaveAsync(int? replaceIndex)
    {
        if (Current is not { } current) return false;
        var kind = replaceIndex is null ? LiveWorkoutRules.NextSet(current)?.Kind : SetKind.Working;
        if (kind is not { } k) return false;
        if (Input(k) is not { } set)
        {
            Error = MissingInputText;
            return false;
        }

        IsSaving = true;
        Validate();
        try
        {
            var r = await _service.SaveSetAsync(_userId, current.ExerciseId, set, replaceIndex);
            if (!r.Success || r.Workout is null) { Error = Units.AsUnit(r.Error, _units) ?? "Could not save the set."; return false; }
            EditingIndex = null;
            _editOriginal = null;
            // This set finished its exercise (0.28.0): Home scrolls to the top first, then fills the ring
            if (r.Workout.Status.Filled > Info.Status.Filled) ExerciseCompleting?.Invoke(this, EventArgs.Empty);
            if (_dropFollows && r.Workout.Status.Filled > Info.Status.Filled) _ringDeferred = true;
            Apply(r.Workout);
            RaiseSetLogged();
            if (!Info.IsVerified) _ = CheckLocationAsync();
            return true;
        }
        catch (Exception)
        {
            Error = "Could not save the set.";
            return false;
        }
        finally
        {
            IsSaving = false;
            Validate();
        }
    }

    [RelayCommand]
    private async Task SkipAsync()
    {
        if (Current is not { } current) return;
        try
        {
            if (await _service.SkipAsync(_userId, current.ExerciseId) is { } info) { EditingIndex = null; Apply(info); }
        }
        catch (Exception) { Error = "Could not skip the exercise."; }
    }

    private async Task PickAsync(int exerciseId)
    {
        try
        {
            if (await _service.PickAsync(_userId, exerciseId) is { } info)
            {
                EditingIndex = null;
                _editOriginal = null;
                IsDropping = false;
                Apply(info);
            }
        }
        catch (Exception) { Error = "Could not open that exercise."; }
    }

    /// <summary>"Next: Leg press" after changing a finished exercise: back to the plan's order.</summary>
    [RelayCommand]
    private async Task BackToPlanAsync()
    {
        try
        {
            if (await _service.PickAsync(_userId, null) is { } info) { EditingIndex = null; IsDropping = false; Apply(info); }
        }
        catch (Exception) { Error = "Could not go on to the next exercise."; }
    }

    // ===== Drop sets =====

    /// <summary>The card logs drops after that exercise's last working set, going back to the exercise first when the
    /// last set already moved the card on.</summary>
    private async Task StartDropAsync(int id)
    {
        Error = null;
        if (Current?.ExerciseId == id)
        {
            EditingIndex = null;
            _editOriginal = null;
            IsDropping = true;
            Render();
            Validate();
            return;
        }
        try
        {
            if (await _service.PickAsync(_userId, id) is not { } info) return;
            EditingIndex = null;
            _editOriginal = null;
            IsDropping = true;
            Apply(info);
            Validate();
        }
        catch (Exception) { Error = "Could not open that exercise."; }
    }

    /// <summary>Home's refresh of the same session (the watcher): new numbers, keeping what's typed and the drop
    /// state. Ignored while a set is saving, whose own result follows. It doesn't report back to the watcher.</summary>
    public void Refresh(LiveWorkoutInfo info)
    {
        if (IsSaving || info.Id != Info.Id) return;
        // Not Apply: that reports the change to the watcher, which on the phones asks Home to refresh again (a loop)
        Info = info;
        Render(keepFields: true);
        _ = LoadOneSidedAsync();   // the switch may have changed on the exercise's page
    }

    /// <summary>Log drop: saves it and stays on drops (the next one lighter again) until Done or the third.</summary>
    [RelayCommand]
    private async Task LogDropAsync()
    {
        if (!IsDropping || Current is not { } current) return;
        if (Input(SetKind.Drop) is not { } set)
        {
            Error = MissingInputText;
            return;
        }

        IsSaving = true;
        Validate();
        try
        {
            var r = await _service.SaveSetAsync(_userId, current.ExerciseId, set);
            if (!r.Success || r.Workout is null) { Error = Units.AsUnit(r.Error, _units) ?? "Could not save the drop."; return; }
            Apply(r.Workout);
            RaiseSetLogged();
            if (!IsDropping) await EndDropAsync();   // the third drop: Render already ended the chain
        }
        catch (Exception)
        {
            Error = "Could not save the drop.";
        }
        finally
        {
            IsSaving = false;
            Validate();
        }
    }

    /// <summary>Cancel or Done: back to the set to do now, or on to the next exercise when this one has all its sets.</summary>
    [RelayCommand]
    private async Task EndDropAsync()
    {
        IsDropping = false;
        Error = null;
        if (Current is { IsFilled: true } && Info.CurrentExerciseId is not null) await BackToPlanAsync();
        else Render();
        if (_ringDeferred) RaiseSetLogged();   // the drops are done (or cancelled): now the ring moves
    }

    // ===== Finish and End =====

    [RelayCommand]
    private async Task OpenFinish()
    {
        SheetError = null;
        var left = Total - Filled;
        // Every exercise is done (0.27.1): nothing to confirm, so finish straight away
        if (left == 0) { await FinishAsync(); if (SheetError is null) return; }
        FinishPartial = left > 0;
        FinishTitle = left == 0 ? "Finish workout" : "Finish early?";
        FinishButtonText = left == 0 ? "Finish workout" : "Finish now";
        // Only a verified workout earns more for finishing it: the bar and the buttons say how much
        FinishText = left == 0 ? "Every exercise is done." : MoreText is not null ? null : LeftText(left);
        IsFinishOpen = true;
    }

    private static string LeftText(int left) => $"{left} exercise{(left == 1 ? "" : "s")} left";

    [RelayCommand] private void OpenEnd() => IsEndOpen = true;

    // ===== Start cardio from inside the workout (0.28.0, backlog 2k, option A2a) =====

    /// <summary>The finish sheet was opened by "Start cardio": finishing it starts the timer.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowFinishPoints))]
    public partial bool StartCardioAfter { get; set; }

    /// <summary>The workout just finished through "Start cardio"; Home reads it while the card is still open.</summary>
    public bool StartCardioWhenEnded { get; private set; }

    [ObservableProperty] public partial string FinishButtonText { get; set; } = "Finish workout";

    /// <summary>One live session at a time: cardio starts once the workout is finished, so the button needs a workout that
    /// can be finished, also on "Every exercise done".</summary>
    [ObservableProperty] public partial bool CanStartCardio { get; set; }

    [RelayCommand]
    private void OpenStartCardio()
    {
        SheetError = null;
        var left = Total - Filled;
        StartCardioAfter = true;
        FinishPartial = left > 0;
        FinishButtonText = "Finish + cardio";
        FinishTitle = $"Finish {Info.DayName}, then cardio?";
        FinishText = left == 0 ? null : LeftText(left);
        IsFinishOpen = true;
    }

    [RelayCommand]
    private void CloseSheet()
    {
        StartCardioAfter = false;
        FinishButtonText = "Finish workout";
        IsFinishOpen = false;
        IsEndOpen = false;
        SheetError = null;
    }

    [RelayCommand]
    private async Task FinishAsync()
    {
        IsSaving = true;
        try
        {
            // Cardio is timed after the workout (0.18.2): Home asks once it's finished
            var r = await _service.FinishAsync(_userId);
            if (!r.Success) { SheetError = Units.AsUnit(r.Error, _units); return; }
            StartCardioWhenEnded = StartCardioAfter;
            CloseSheet();
            await _ended(r);
        }
        catch (Exception)
        {
            SheetError = "Could not finish the workout.";
        }
        finally
        {
            IsSaving = false;
        }
    }

    /// <summary>End workout, below half: nothing is logged, the sets stay.</summary>
    [RelayCommand]
    private async Task EndAsync()
    {
        IsSaving = true;
        try
        {
            var r = await _service.EndAsync(_userId);
            if (!r.Success) { SheetError = Units.AsUnit(r.Error, _units); return; }
            CloseSheet();
            await _ended(r);
        }
        catch (Exception)
        {
            SheetError = "Could not end the workout.";
        }
        finally
        {
            IsSaving = false;
        }
    }

    private string Spoken => _units == UnitSystem.Metric ? "kilos" : "pounds";
    private string Kg(double kg) => Units.LiftNumber(kg, _units);

    private string MissingInputText => IsOneSided
        ? "Enter the weight (0 for bodyweight) and the reps for each side."
        : "Enter the weight (0 for bodyweight) and the reps.";
}
