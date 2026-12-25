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

/// <summary>One row of today's sets. Weight and reps are text so half-typed values never break anything.</summary>
public partial class SetRowViewModel : ObservableObject
{
    private readonly ExerciseViewModel _owner;

    public SetRowViewModel(ExerciseViewModel owner, int number, SetKind kind, string weightText, string repsText,
        string leftRepsText = "")
    {
        _owner = owner;
        Number = number;
        IsOneSided = owner.IsOneSided;
        LeftRepsText = leftRepsText;
        IsWarmup = kind == SetKind.Warmup;
        IsDrop = kind == SetKind.Drop;
        WeightText = weightText;
        RepsText = repsText;
    }

    [ObservableProperty] public partial int Number { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(KindLabel), nameof(KindIndex), nameof(IsWorking))]
    public partial bool IsWarmup { get; set; }

    /// <summary>For the Warm-up / Working pill: 0 = warm-up, 1 = working.</summary>
    public int KindIndex => IsWarmup ? 0 : 1;
    public bool IsWorking => !IsWarmup && !IsDrop;

    /// <summary>A drop set (0.28.0, logged in the live workout): it keeps its kind, so its row shows "↓ Drop" instead of
    /// the Warm-up / Working pill.</summary>
    public bool IsDrop { get; }
    public bool ShowKindPill => !IsDrop;
    public SetKind Kind => IsDrop ? SetKind.Drop : IsWarmup ? SetKind.Warmup : SetKind.Working;

    // Last session's matching set (same kind, same order), shown as placeholders
    [ObservableProperty] public partial string WeightPlaceholder { get; set; } = "kg";
    [ObservableProperty] public partial string RepsPlaceholder { get; set; } = "reps";

    [ObservableProperty] public partial string WeightText { get; set; } = "";
    [ObservableProperty] public partial string RepsText { get; set; } = "";

    /// <summary>One side at a time (0.28.0): <see cref="RepsText"/> is then the right side, this the left.</summary>
    [ObservableProperty] public partial bool IsOneSided { get; set; }
    [ObservableProperty] public partial string LeftRepsText { get; set; } = "";
    [ObservableProperty] public partial string LeftRepsPlaceholder { get; set; } = "";
    partial void OnLeftRepsTextChanged(string value) => _owner.RowChanged();

    /// <summary>The reps that count: the better side for one side at a time; null when not valid yet.</summary>
    public int? CountedReps => !IsOneSided
        ? NumberParsing.TryParseReps(RepsText, out var reps) ? reps : null
        : ExerciseViewModel.TryParseSide(LeftRepsText, out var l) && ExerciseViewModel.TryParseSide(RepsText, out var r) && Math.Max(l, r) > 0
            ? Math.Max(l, r) : null;

    public bool IsEmpty => string.IsNullOrWhiteSpace(WeightText) && string.IsNullOrWhiteSpace(RepsText)
                           && (!IsOneSided || string.IsNullOrWhiteSpace(LeftRepsText));

    /// <summary>A working set that beats the PR: its boxes turn lime.</summary>
    [ObservableProperty] public partial bool IsNewPr { get; set; }

    // Per side mode: what the row adds up to, e.g. "140 kg" and "(60 × 2 + 20 bar)"
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTotalHint))]
    public partial string TotalHint { get; set; } = "";
    [ObservableProperty] public partial string TotalDetail { get; set; } = "";
    public bool HasTotalHint => TotalHint.Length > 0;

    public string KindLabel => IsDrop ? "Drop" : IsWarmup ? "Warm-up" : "Working";

    partial void OnIsWarmupChanged(bool value) => _owner.RowChanged();
    partial void OnWeightTextChanged(string value) => _owner.RowChanged();
    partial void OnRepsTextChanged(string value) => _owner.RowChanged();

    public DraftSet ToDraft() => new(
        Kind,
        _owner.TryReadTotal(WeightText, out var kg) ? kg : (double?)null,
        CountedReps,
        IsOneSided && ExerciseViewModel.TryParseSide(LeftRepsText, out var l) ? l : null,
        IsOneSided && ExerciseViewModel.TryParseSide(RepsText, out var r) ? r : null);

    [RelayCommand] private void ToggleKind() => IsWarmup = !IsWarmup;
    [RelayCommand] private void SetWarmup() => IsWarmup = true;
    [RelayCommand] private void SetWorking() => IsWarmup = false;
    [RelayCommand] private void Remove() => _owner.RemoveRow(this);
}

/// <summary>One set of the "Last time" card.</summary>
/// <summary>One day in the History tab (phones, 0.28.0): its date and the sets, "60 × 10 · 70 × 8".</summary>
public record HistoryDay(DateOnly Day, string Date, string Sets, string Spoken);

public record LastSetRow(string Number, string Kind, string Set, bool IsWarmup);

/// <summary>One bar of "Top set per session": the heaviest working set that day. Height is in chart pixels.</summary>
public record TopSetBar(string Date, string Weight, double Height, bool IsPr);

public partial class ExerciseViewModel : ViewModelBase
{
    /// <summary>The "Top set per session" chart's bar area, in pixels, and how many sessions it shows.</summary>
    public const double ChartHeight = 100;
    private const int ChartSessions = 6;
    private record RowData(SetKind Kind, string Weight, string Reps, string Left = "");

    /// <summary>A saved set as a row: one side at a time shows right in the reps box and left beside it.</summary>
    private RowData ToRow(SetEntry s) => IsOneSided
        ? new(s.Kind, ShowWeight(s.WeightKg), (s.Right ?? s.Reps).ToString(CultureInfo.InvariantCulture),
            (s.Left ?? s.Reps).ToString(CultureInfo.InvariantCulture))
        : new(s.Kind, ShowWeight(s.WeightKg), s.Reps.ToString(CultureInfo.InvariantCulture));

    internal static bool TryParseSide(string text, out int reps) =>
        int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out reps) && reps <= SetService.MaxReps;

    // ===== One side at a time (0.28.0) =====

    /// <summary>"One side at a time": each set has left and right reps. Saved for this user only.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RepsHeader))]
    public partial bool IsOneSided { get; set; }
    public string RepsHeader => IsOneSided ? "LEFT" : "REPS";

    // The Edit PR form is a grid of six columns: weight, reps and 1RM in one line; one side at a time, weight,
    // then left and right, then 1RM
    public string PrRepsLabel => IsOneSided ? "Right reps" : "Reps";
    public int PrWeightSpan => IsOneSided ? 6 : 2;
    public int PrRepsRow => IsOneSided ? 1 : 0;
    public int PrRepsColumn => IsOneSided ? 3 : 2;
    public int PrRepsSpan => IsOneSided ? 3 : 2;
    public int PrOneRmRow => IsOneSided ? 2 : 0;
    public int PrOneRmColumn => IsOneSided ? 0 : 4;
    public int PrOneRmSpan => IsOneSided ? 6 : 2;

    partial void OnIsOneSidedChanged(bool value)
    {
        foreach (var name in (string[])[nameof(PrRepsLabel), nameof(PrWeightSpan), nameof(PrRepsRow), nameof(PrRepsColumn),
                     nameof(PrRepsSpan), nameof(PrOneRmRow), nameof(PrOneRmColumn), nameof(PrOneRmSpan)])
            OnPropertyChanged(name);
        // What's typed keeps its meaning: both sides start as the reps, and switching off keeps the better side
        foreach (var r in Rows)
        {
            if (value && string.IsNullOrWhiteSpace(r.LeftRepsText)) r.LeftRepsText = r.RepsText;
            if (!value && r.CountedReps is { } best) r.RepsText = best.ToString(CultureInfo.InvariantCulture);
            r.IsOneSided = value;
            if (!value) r.LeftRepsText = "";
        }
        ApplyPlaceholders();
        ShowRepRange();
        if (_loading) return;
        _ = SaveOneSidedAsync(value);
    }

    private async Task SaveOneSidedAsync(bool value)
    {
        try
        {
            var r = await _sets.SaveOneSidedAsync(UserId, _exerciseId, value);
            if (!r.Success) Error = Units.AsUnit(r.Error, _units);
        }
        catch (Exception) { Error = "Could not save the setting."; }
    }

    private readonly SetService _sets;
    private readonly DayExerciseService _days;
    private readonly SessionService _session;
    private readonly Func<MainViewModel> _shell;

    private MenuDay _day = null!;
    private string _splitName = "";
    private int _exerciseId;
    private DateOnly _today;
    private ExerciseHistory _history = new([], []);
    private bool _loading;

    public ObservableCollection<SetRowViewModel> Rows { get; } = new();

    [ObservableProperty] public partial string Title { get; set; } = "";
    [ObservableProperty] public partial string Subtitle { get; set; } = "";
    [ObservableProperty] public partial string MuscleText { get; set; } = "";
    [ObservableProperty] public partial string DayText { get; set; } = "";
    [ObservableProperty] public partial string PositionText { get; set; } = "";
    public string DateText => DateTime.Now.ToString("dddd, d MMMM", CultureInfo.InvariantCulture);

    /// <summary>Phones (0.29.0, E1): the day this page logs for, only when it isn't today (the page stayed open past
    /// midnight); null otherwise.</summary>
    public string? PageDateText => PageDate(_today, AppClock.Today);

    /// <summary>"Monday, 14 December" when <paramref name="page"/> isn't <paramref name="today"/>, else null.</summary>
    public static string? PageDate(DateOnly page, DateOnly today) =>
        page == today || page == default ? null : page.ToString("dddd, d MMMM", CultureInfo.InvariantCulture);
    public string BackLabel => _day?.Name ?? "Back";

    /// <summary>Opened from the day's Add exercises list (0.27.1): the button reads "Add exercise", and saving goes
    /// back to that list for the next one. Opened any other way it's "Save sets" and stays here.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(SaveLabel))]
    public partial bool JustAdded { get; set; }

    partial void OnJustAddedChanged(bool value)
    {
        if (value && HasLiveWorkout) PhoneTab = 2;
        RaiseTabs();
    }
    public string SaveLabel => JustAdded ? "Add exercise" : "Save sets";

    // PR card
    [ObservableProperty] public partial bool HasPr { get; set; }
    [ObservableProperty] public partial string PrWeight { get; set; } = "";
    [ObservableProperty] public partial string PrReps { get; set; } = "";
    /// <summary>The record for a screen reader ("left 8, right 9").</summary>
    [ObservableProperty] public partial string PrSpoken { get; set; } = "";
    [ObservableProperty] public partial string PrOneRm { get; set; } = "";
    [ObservableProperty] public partial string PrDateText { get; set; } = "";

    /// <summary>A save just set a new PR: the card glows until the next change.</summary>
    [ObservableProperty] public partial bool IsPrFresh { get; set; }

    // Last time and the top-set chart
    [ObservableProperty] public partial bool HasLast { get; set; }
    [ObservableProperty] public partial string LastDateText { get; set; } = "";
    [ObservableProperty] public partial IReadOnlyList<LastSetRow> LastSets { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<TopSetBar> TopSets { get; set; } = [];
    [ObservableProperty] public partial bool HasTopSets { get; set; }

    private IReadOnlyList<SetEntry> _last = [];
    // The counters always show today's rows by kind; editing the rows (or the counters) also saves them as the plan
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlanSummary))]
    public partial int WarmupSets { get; set; }
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlanSummary))]
    public partial int WorkingSets { get; set; } = 3;

    /// <summary>Phones (0.28.0): the line under ＋ Warm-up and ＋ Set that took over from the counters,
    /// e.g. "1 warm-up · 3 working sets".</summary>
    public string PlanSummary =>
        (WarmupSets > 0 ? $"{WarmupSets} warm-up · " : "") + (WorkingSets == 1 ? "1 working set" : $"{WorkingSets} working sets");
    private int _planWarmup, _planWorking;   // what the day's plan holds in the database

    [ObservableProperty] public partial string BestText { get; set; } = "No PR yet";
    [ObservableProperty] public partial string OneRmText { get; set; } = "";
    [ObservableProperty] public partial string BestNote { get; set; } = "";
    /// <summary>The PR that stands is one the user edited, so the PR card offers to undo it.</summary>
    [ObservableProperty] public partial bool CanUndoPrEdit { get; set; }

    // Weekly stats: the best set of each week, a page of weeks at a time (0 ends with this week)
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowPrLegend))]
    public partial IReadOnlyList<WeekBar> WeekBars { get; set; } = [];

    /// <summary>The "PR week" legend, only when the chart has both colours (0.29.0, E2).</summary>
    public bool ShowPrLegend => ShowsPrLegend(WeekBars);

    /// <summary>True when the bars with a set include both a PR week and a week without one.</summary>
    public static bool ShowsPrLegend(IEnumerable<WeekBar> bars)
    {
        var shown = bars.Where(b => b.HasSet).ToList();
        return shown.Any(b => b.IsPr) && shown.Any(b => !b.IsPr);
    }
    [ObservableProperty] public partial string WeekRangeText { get; set; } = "";
    [ObservableProperty] public partial bool HasWeeks { get; set; }
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OlderWeeksCommand))]
    public partial bool HasOlderWeeks { get; set; }
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NewerWeeksCommand))]
    public partial bool HasNewerWeeks { get; set; }
    private int _weekPage;

    [ObservableProperty] public partial bool IsEditingPr { get; set; }
    [ObservableProperty] public partial string PrWeightText { get; set; } = "";
    [ObservableProperty] public partial string PrRepsText { get; set; } = "";
    /// <summary>One side at a time: the left side; <see cref="PrRepsText"/> is then the right one.</summary>
    [ObservableProperty] public partial string PrLeftText { get; set; } = "";
    [ObservableProperty] public partial string PrOneRmInput { get; set; } = "";
    [ObservableProperty] public partial string? PrWeightError { get; set; }
    [ObservableProperty] public partial string? PrRepsError { get; set; }
    [ObservableProperty] public partial string? PrOneRmError { get; set; }

    private void ClearPrErrors() => PrWeightError = PrRepsError = PrOneRmError = null;

    [ObservableProperty] public partial string? Error { get; set; }
    [ObservableProperty] public partial string? Info { get; set; }

    // Bar exercises: the weight is typed as the total, or per side plus an optional bar. Sets always save the total.
    [ObservableProperty] public partial bool UsesBar { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WeightModeIndex), nameof(IsTotalMode), nameof(WeightHeader))]
    public partial bool IsPerSide { get; set; }

    /// <summary>For the Total / Per side pill: 0 = total, 1 = per side.</summary>
    public int WeightModeIndex => IsPerSide ? 1 : 0;
    public bool IsTotalMode => !IsPerSide;
    public string WeightHeader => IsPerSide ? $"{WeightUnitText.ToUpperInvariant()} / SIDE" : WeightUnitText.ToUpperInvariant();

    [ObservableProperty] public partial string BarText { get; set; } = "";
    [ObservableProperty] public partial string? BarError { get; set; }

    /// <summary>The bar in kg; null when the field is empty (or not a number, which BarError reports).</summary>
    private double? BarKg => Units.TryParseLift(BarText, _units, out var kg) ? kg : null;

    /// <summary>The user's unit for lifting weights (backlog 11), read when the page opens: typed and shown in it, stored in kg.</summary>
    private UnitSystem _units = UnitSystem.Metric;
    private string Unit => Units.WeightUnit(_units);
    /// <summary>"kg" or "lb": the heading and hints of the weight column.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WeightHeader), nameof(WeightUnitTimes), nameof(WeightLabel), nameof(WeightHelp))]
    public partial string WeightUnitText { get; set; } = "kg";
    public string WeightUnitTimes => $" {WeightUnitText} × ";
    public string WeightLabel => $"Weight ({WeightUnitText})";
    public string WeightHelp => $"Weight in {WeightUnitText}. Warm-up sets never count toward your PR.";
    private string W(double kg) => Units.LiftNumber(kg, _units);

    private int UserId => _session.CurrentUser!.Id;
    private readonly IPlatform? _platform;

    // ===== Share the PR card (0.28.0, backlog 10; phones that can share a picture) =====
    /// <summary>The Share button beside Edit PR, once the exercise has a PR.</summary>
    public bool CanSharePr => HasPr && _platform?.CanShareImage == true;
    partial void OnHasPrChanged(bool value) => OnPropertyChanged(nameof(CanSharePr));

    /// <summary>Draws the PR card; the tests swap it for a fake (rendering needs the UI).</summary>
    public Func<PrShareImage, byte[]> RenderPrImage { get; set; } = Views.PrImageView.RenderPng;

    [RelayCommand]
    private async Task SharePrAsync()
    {
        if (_platform is null || _history.Pr.Current is not { } cur) return;
        try
        {
            // The record it beat: the entry before the current one (a first PR has none)
            var entries = _history.Pr.Entries;
            var prev = entries.Count > 1 ? entries[^2] : null;
            var image = PrShareImage.From(Title, cur.Date, cur.WeightKg, cur.Reps, prev?.WeightKg, prev?.Reps, prev?.Date, _today, _units,
                cur.Left, cur.Right, prev?.Left, prev?.Right);
            await _platform.ShareImageAsync(RenderPrImage(image), image.FileName, null);
        }
        catch (Exception)
        {
            Error = "Could not share your PR.";
        }
    }

    public ExerciseViewModel(SetService sets, DayExerciseService days, SessionService session, Func<MainViewModel> shell,
        IPlatform? platform = null, IExerciseUsageService? usage = null)
    {
        _usage = usage;
        _sets = sets; _days = days; _session = session; _shell = shell;
        _platform = platform;
        _hasTips = platform?.HasTips == true;
        HasLiveWorkout = platform?.HasLiveWorkout == true;
    }

    // ===== Phones (0.28.0, backlog 16): no sets form; Overview, History and Settings tabs =====
    /// <summary>Phones: weight and reps are entered in the live workout only, so the page has no sets form. Desktop
    /// (frozen, no live workout) keeps the form.</summary>
    public bool HasLiveWorkout { get; }
    public bool ShowSetsForm => !HasLiveWorkout;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOverviewTab), nameof(IsHistoryTab), nameof(IsSettingsTab), nameof(TabIndex))]
    public partial int PhoneTab { get; set; }
    public bool IsOverviewTab => PhoneTab == 0;
    public bool IsHistoryTab => PhoneTab == 1;
    public bool IsSettingsTab => PhoneTab == 2;
    public int TabIndex => PhoneTab;
    partial void OnPhoneTabChanged(int value) => RaiseTabs();
    partial void OnHasLastChanged(bool value) => RaiseTabs();
    partial void OnNextTimeTextChanged(string? value) => RaiseTabs();

    /// <summary>What each tab shows. Without a live workout (desktop) the page is one piece: all of these are true.</summary>
    public bool ShowOverview => !HasLiveWorkout || PhoneTab == 0;
    public bool ShowSettings => !HasLiveWorkout || PhoneTab == 2;
    public bool ShowHistory => HasLiveWorkout && PhoneTab == 1;
    public bool ShowNextTime => HasNextTime && ShowOverview;
    public bool ShowLast => HasLast && ShowOverview;
    public bool ShowFirstTime => !HasLast && ShowOverview;
    public bool ShowAddExercise => HasLiveWorkout && JustAdded && ShowSettings;
    public string FirstTimeText => HasLiveWorkout
        ? "After your first workout with it, the sets show here next time."
        : "After you save today's sets, they show here next time as placeholders, and “Fill from last time” copies them.";

    private void RaiseTabs() => OnPropertyChanged(string.Empty);
    [RelayCommand] private void ShowOverviewTab() => PhoneTab = 0;
    [RelayCommand] private void ShowHistoryTab() => PhoneTab = 1;
    [RelayCommand] private void ShowSettingsTab() => PhoneTab = 2;

    [ObservableProperty] public partial IReadOnlyList<HistoryDay> HistoryDays { get; set; } = [];
    [ObservableProperty] public partial bool HasHistory { get; set; }

    /// <summary>The days with sets for this exercise, newest first (the last 30), as "60 × 10 · 70 × 8".</summary>
    private async Task LoadHistoryAsync()
    {
        var history = await _sets.GetHistoryAsync(UserId, _exerciseId);
        HistoryDays = history.Sets.GroupBy(x => x.Date).OrderByDescending(g => g.Key).Take(30)
            .Select(g => new HistoryDay(g.Key,
                g.Key == _today ? "Today" : g.Key.ToString("ddd d MMM", CultureInfo.InvariantCulture),
                string.Join(" · ", g.OrderBy(x => x.SetNumber)
                    .Select(x => PerHand.Set(W(x.WeightKg), x.Reps, x.Left, x.Right, Unit))),
                string.Join(", ", g.OrderBy(x => x.SetNumber)
                    .Select(x => PerHand.Spoken(W(x.WeightKg), x.Reps, x.Left, x.Right, Unit)))))
            .ToList();
        HasHistory = HistoryDays.Count > 0;
    }

    /// <summary>A day in History was tapped: its sets open for fixing (weight, reps, delete).</summary>
    [RelayCommand]
    private void OpenHistoryDay(HistoryDay day)
    {
        var logged = _history.Sets.Where(x => x.Date == day.Day).ToList();
        if (logged.Count == 0) return;
        Info = Error = null;
        var shell = _shell();
        shell.OpenSheet(new FixSetsSheetViewModel(_sets, UserId, _exerciseId, Title, day.Day, _today, logged, _units,
            IsPerSide, BarKg, SetsFixedAsync, shell.ClosePopup));
    }

    /// <summary>The PR, "last time", the charts and the history follow the corrected sets.</summary>
    internal async Task SetsFixedAsync()
    {
        _history = await _sets.GetHistoryAsync(UserId, _exerciseId);
        await LoadLastAsync();
        await LoadHistoryAsync();
        await RebuildFromSavedAsync();
        ShowPr();
        IsPrFresh = false;
        Info = "Saved.";
    }

    // ===== Who uses it (0.29.0): the split page's ring, one segment per exercise of the muscle group, phones only =====
    /// <summary>With fewer lifters than this the card stays hidden.</summary>
    public const int MinLifters = 10;

    private readonly IExerciseUsageService? _usage;
    [ObservableProperty] public partial IReadOnlyList<SplitUsageSlice> UsageSlices { get; set; } = [];
    [ObservableProperty] public partial string MinePercent { get; set; } = "";
    [ObservableProperty] public partial string UsageNote { get; set; } = "";
    public bool HasUsage => UsageSlices.Count > 0;
    partial void OnUsageSlicesChanged(IReadOnlyList<SplitUsageSlice> value) => OnPropertyChanged(nameof(HasUsage));

    private async Task LoadUsageAsync()
    {
        UsageSlices = [];
        if (_usage is null || !HasLiveWorkout || !_isBuiltIn) return;
        var exerciseId = _exerciseId;
        try
        {
            var group = await _usage.GetGroupAsync(UserId, exerciseId);
            if (group is null || exerciseId != _exerciseId) return;
            var lifters = group.Sum(e => e.Users);
            if (lifters < MinLifters) return;

            var slices = SplitUsageChart.Build(group.Select(e => (e.Name, e.Users, e.IsThis)), lifters);
            MinePercent = slices.First(s => s.IsThis).PercentText;
            var other = slices.FirstOrDefault(s => s.HasDetail);
            var count = $"From {lifters} lifters.";
            UsageNote = other is null ? count : $"Other: {other.Detail}\n{count}";
            UsageSlices = slices;
        }
        catch (Exception)
        {
            // Numbers about other people only: the page works without them
        }
    }

    // ===== How to do it (0.28.0, backlog 5b): a small link beside the muscle pill, built-ins only, phones only =====
    private readonly bool _hasTips;
    private bool _isBuiltIn;
    [ObservableProperty] public partial bool HasHowTo { get; set; }
    [ObservableProperty] public partial bool IsRecommended { get; set; }

    [RelayCommand]
    private void OpenHowTo()
    {
        if (HasHowTo) _shell().OpenHowTo(_exerciseId, _isBuiltIn, Title, _repSetting.InUse);
    }

    // ===== Rep range and "Next time try" (0.28.0, backlog 5c): a row under "One side at a time", phones only =====
    private RepSetting _repSetting = RepSetting.None;
    private IReadOnlyList<SetEntry> _todaySaved = [];

    /// <summary>The "Rep range" row: where the head has the beginner help (the phones).</summary>
    public bool HasRepRange => _hasTips;
    /// <summary>"Increase mass", "Your own range" or "Off", under "Rep range".</summary>
    [ObservableProperty] public partial string RepRangeName { get; set; } = "Off";
    /// <summary>"8–12" on the right of the row; empty when off.</summary>
    [ObservableProperty] public partial string RepRangeText { get; set; } = "";
    /// <summary>"↑ Next time try 62.5 kg" above Today's sets: from today's saved sets, else last time's; null inside the
    /// range or with no range.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNextTime))]
    public partial string? NextTimeText { get; set; }
    public bool HasNextTime => NextTimeText is not null;

    [RelayCommand]
    private async Task OpenRepRangeAsync()
    {
        if (!HasRepRange || Title == "") return;
        RepSetting current;
        try { current = await _sets.GetRepSettingAsync(UserId, _exerciseId); }
        catch (Exception) { current = _repSetting; }
        var shell = _shell();
        shell.OpenSheet(new RepRangeSheetViewModel(_sets, UserId, _exerciseId, _isBuiltIn, Title, current, saved =>
        {
            _repSetting = saved;
            ShowRepRange();
        }, shell.ClosePopup));
    }

    private void ShowRepRange()
    {
        if (!HasRepRange) return;
        var range = _repSetting.InUse;
        RepRangeName = RepRangeLine(_repSetting, RepRangeSheetViewModel.Compound(_exerciseId, _isBuiltIn));
        RepRangeText = range?.Text ?? "";
        var advice = range is { } on && Title != ""
            ? WeightHint.After(WeightHint.ForNextTime(_todaySaved, _last), on,
                WeightHint.StepInUnit(_repSetting.StepKg ?? WeightHint.DefaultStepKg(_exerciseId, _isBuiltIn, Title), _units))
            : null;
        NextTimeText = advice is null ? null
            : WeightHint.Text(advice, RepRangeSheetViewModel.PerDumbbell(_exerciseId, _isBuiltIn, Title), nextTime: true, units: _units);
    }

    /// <summary>The line under "Rep range": the range's name, or with a profile default where the range comes from.</summary>
    public static string RepRangeLine(RepSetting setting, bool? compound)
    {
        if (setting.Default is not { } usual) return setting.InUse is { } r ? RepRanges.Name(r, compound) : "Off";
        if (setting.Off) return "Off for this exercise";
        if (setting.Range is not null) return "Only this exercise";
        if (setting.StrengthKeptAtMass) return "Your default · strength keeps this at mass";
        return RepRanges.Match(usual, compound) is { } goal ? $"Your default · {goal.Name}" : "Your default";
    }

    internal static string FormatDate(DateOnly date) =>
        date.ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>Call right after resolving from DI.</summary>
    public void Load(MenuDay day, string splitName, int exerciseId)
    {
        _day = day;
        _weekPage = 0;
        _splitName = splitName;
        _exerciseId = exerciseId;
        _today = AppClock.Today;
        OnPropertyChanged(nameof(PageDateText));
        _units = _sets.UnitsFor(UserId);
        WeightUnitText = Unit;
        _ = LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            var list = await _days.GetListAsync(UserId, _day.SplitDayId);
            var row = list.FirstOrDefault(x => x.ExerciseId == _exerciseId);
            if (row is null) { Error = "That exercise is not in this day anymore."; return; }

            Title = row.Exercise.Name;
            Subtitle = $"{row.Exercise.MuscleGroup} · {_day.Name}";
            MuscleText = row.Exercise.OwnerUserId is null ? row.Exercise.MuscleGroup.ToString() : "Custom";
            _isBuiltIn = row.Exercise.OwnerUserId is null;
            HasHowTo = _hasTips && ExerciseGuide.For(_exerciseId, _isBuiltIn) is not null;
            IsRecommended = _isBuiltIn && RecommendedExercises.Contains(_exerciseId);
            DayText = _day.Weekdays.Length > 0 ? $"{_day.Name} · {_day.Weekdays}" : _day.Name;
            PositionText = $"Exercise {list.IndexOf(row) + 1} of {list.Count}";
            OnPropertyChanged(nameof(BackLabel));
            WarmupSets = _planWarmup = row.WarmupSets;
            WorkingSets = _planWorking = row.WorkingSets;

            UsesBar = BarWeight.UsesBar(row.Exercise.Name);
            var bar = UsesBar ? await _sets.GetBarSettingAsync(UserId, _exerciseId) : BarSetting.Total;
            _loading = true;
            IsPerSide = bar.PerSide;
            BarText = bar.BarKg is { } barKg ? Units.BarNumber(barKg, _units) : "";
            IsOneSided = await _sets.IsOneSidedAsync(UserId, _exerciseId);
            _loading = false;
            _repSetting = HasRepRange ? await _sets.GetRepSettingAsync(UserId, _exerciseId) : RepSetting.None;

            _history = await _sets.GetHistoryAsync(UserId, _exerciseId);
            await LoadLastAsync();
            await LoadHistoryAsync();
            await RebuildFromSavedAsync();
            ShowPr();
            _ = LoadUsageAsync();   // may wait for the network, so nothing waits for it
        }
        catch (Exception)
        {
            Error = "Could not load this exercise.";
        }
    }

    /// <summary>The last session before today: the "Last time" card and the rows' placeholders.</summary>
    private async Task LoadLastAsync()
    {
        _last = await _sets.GetLastSessionAsync(UserId, _exerciseId, _today, _day.SplitDayId);
        HasLast = _last.Count > 0;
        LastDateText = HasLast ? _last[0].Date.ToString("ddd d MMM", CultureInfo.InvariantCulture) : "";
        LastSets = _last.Select((x, i) => new LastSetRow((i + 1).ToString(CultureInfo.InvariantCulture),
            x.Kind switch { SetKind.Warmup => "Warm-up", SetKind.Drop => "↓ Drop", _ => "Working" },
            PerHand.Set(W(x.WeightKg), x.Reps, x.Left, x.Right, Unit), x.Kind != SetKind.Working)).ToList();
    }

    /// <summary>Each row's placeholders are the last session's set of the same kind and position.</summary>
    private void ApplyPlaceholders()
    {
        int warm = 0, work = 0;
        var lastWarm = _last.Where(x => x.Kind == SetKind.Warmup).ToList();
        var lastWork = _last.Where(x => x.Kind == SetKind.Working).ToList();
        foreach (var r in Rows)
        {
            var match = r.IsDrop ? null : r.IsWarmup ? lastWarm.ElementAtOrDefault(warm++) : lastWork.ElementAtOrDefault(work++);
            // One side at a time: the boxes carry KG, L and R labels inside, so an empty box needs no placeholder
            r.WeightPlaceholder = match is null ? (IsOneSided ? "" : Unit) : ShowWeight(match.WeightKg);
            r.RepsPlaceholder = match is null ? (IsOneSided ? "" : "reps")
                : (IsOneSided ? match.Right ?? match.Reps : match.Reps).ToString(CultureInfo.InvariantCulture);
            r.LeftRepsPlaceholder = match is null ? "" : (match.Left ?? match.Reps).ToString(CultureInfo.InvariantCulture);
        }
    }

    // ---------- today's sets ----------

    private IEnumerable<RowData> PlanRows() =>
        Enumerable.Repeat(new RowData(SetKind.Warmup, "", ""), WarmupSets)
            .Concat(Enumerable.Repeat(new RowData(SetKind.Working, "", ""), WorkingSets));

    // Sets saved today, or empty rows following the plan when nothing is saved yet
    private async Task RebuildFromSavedAsync()
    {
        try
        {
            var saved = await _sets.GetDayAsync(UserId, _exerciseId, _today);
            _todaySaved = saved;
            RebuildRows(saved.Count > 0
                ? saved.Select(ToRow)
                : PlanRows());
            ShowRepRange();

        }
        catch (Exception)
        {
            Error = "Could not load today's sets.";
        }
    }

    private void RebuildRows(IEnumerable<RowData> data)
    {
        _loading = true;
        Rows.Clear();
        var n = 0;
        foreach (var d in data) Rows.Add(new SetRowViewModel(this, ++n, d.Kind, d.Weight, d.Reps, d.Left));
        _loading = false;
        RowsReshaped();   // today's saved sets set the plan too, so the day list says what the counters say
        RefreshPrompts();
    }

    internal void RowChanged()
    {
        if (_loading) return;
        Info = null;
        IsPrFresh = false;
        RowsReshaped();
        RefreshPrompts();
    }

    private void CountRows()
    {
        WarmupSets = Rows.Count(r => r.IsWarmup);
        WorkingSets = Rows.Count(r => r.IsWorking);   // drops aren't planned sets
    }

    /// <summary>After you add, remove or switch a row: update the counters and save them as the plan.</summary>
    private void RowsReshaped()
    {
        CountRows();
        _planSave = SavePlanAsync();
    }

    private Task _planSave = Task.CompletedTask;

    // The plan keeps the service's limits (at least one working set); the rows themselves can go beyond them
    private async Task SavePlanAsync()
    {
        var warmup = Math.Clamp(WarmupSets, 0, DayExerciseService.MaxWarmupSets);
        var working = Math.Clamp(WorkingSets, 1, DayExerciseService.MaxWorkingSets);
        if (warmup == _planWarmup && working == _planWorking) return;
        _planWarmup = warmup;
        _planWorking = working;
        try
        {
            var r = await _days.SetPlannedSetsAsync(UserId, _day.SplitDayId, _exerciseId, warmup, working);
            if (!r.Success) Error = Units.AsUnit(r.Error, _units);
        }
        catch (Exception)
        {
            Error = "Could not save the planned sets.";
        }
    }

    private void RefreshPrompts()
    {
        ApplyPlaceholders();
        var prRow = PrPrompts.NewPrRow(Rows.Select(r => r.ToDraft()).ToList(), _history.Sets, _history.Adjustments, _today);
        for (var i = 0; i < Rows.Count; i++)
        {
            Rows[i].IsNewPr = i == prRow;
            ApplyTotalHint(Rows[i]);
        }
    }

    // ---------- total / per side ----------

    /// <summary>A saved total as the weight field shows it: the total, or what goes on each side.</summary>
    private string ShowWeight(double totalKg) =>
        W(IsPerSide ? BarWeight.PerSide(totalKg, BarKg) : totalKg);

    /// <summary>The total a weight field stands for, whichever way it is typed.</summary>
    internal bool TryReadTotal(string text, out double totalKg)
    {
        if (!Units.TryParseLift(text, _units, out totalKg)) return false;
        if (IsPerSide) totalKg = BarWeight.Total(totalKg, BarKg);
        return true;
    }

    private void ApplyTotalHint(SetRowViewModel row)
    {
        if (!IsPerSide || !Units.TryParseLift(row.WeightText, _units, out var side))
        {
            row.TotalHint = row.TotalDetail = "";
            return;
        }
        var bar = BarKg ?? 0;
        row.TotalHint = $"{W(BarWeight.Total(side, bar))} {Unit}";
        row.TotalDetail = bar > 0 ? $"({W(side)} × 2 + {W(bar)} bar)" : "(× 2)";
    }

    [RelayCommand] private void SetTotalMode() => SwitchWeightMode(perSide: false);
    [RelayCommand] private void SetPerSideMode() => SwitchWeightMode(perSide: true);

    // What you typed keeps its meaning: 140 total becomes 60 per side on a 20 kg bar, and back
    private void SwitchWeightMode(bool perSide)
    {
        if (IsPerSide == perSide) return;
        var totals = Rows.Select(r => TryReadTotal(r.WeightText, out var kg) ? kg : (double?)null).ToList();
        _loading = true;
        IsPerSide = perSide;
        for (var i = 0; i < Rows.Count; i++)
            if (totals[i] is { } kg) Rows[i].WeightText = ShowWeight(kg);
        _loading = false;
        RefreshPrompts();
        QueueBarSave();
    }

    // A new bar weight keeps the per side numbers, so the totals change with it
    partial void OnBarTextChanged(string value)
    {
        if (_loading) return;
        BarError = string.IsNullOrWhiteSpace(value) || BarKg is not null ? null : $"Enter the bar in {Unit}, or leave it empty.";
        RefreshPrompts();
        if (BarError is null) QueueBarSave();
    }

    private Task _barSave = Task.CompletedTask;

    // Saves run one after another (typing the bar saves on each key), so the last value wins
    private void QueueBarSave() => _barSave = SaveBarAsync(_barSave);

    private async Task SaveBarAsync(Task previous)
    {
        if (!UsesBar) return;
        try
        {
            await previous;
            var r = await _sets.SaveBarSettingAsync(UserId, _exerciseId, new BarSetting(IsPerSide, BarKg));
            if (!r.Success)
            {
                if (r.Field == FormField.Weight) BarError = Units.AsUnit(r.Error, _units);
                else Error = Units.AsUnit(r.Error, _units);
            }
        }
        catch (Exception)
        {
            Error = "Could not save the bar weight.";
        }
    }

    internal void RemoveRow(SetRowViewModel row)
    {
        // A working set takes its drops with it, so a drop never ends up after a warm-up
        var at = Rows.IndexOf(row);
        if (row.IsWorking)
            while (at + 1 < Rows.Count && Rows[at + 1].IsDrop) Rows.RemoveAt(at + 1);
        Rows.Remove(row);
        for (var i = 0; i < Rows.Count; i++) Rows[i].Number = i + 1;
        Info = null;
        RowsReshaped();
        RefreshPrompts();
    }

    // A new row starts as a copy of the last working row, since most sets repeat the same weight
    [RelayCommand]
    private void AddRow()
    {
        if (!HasRoomForARow()) return;
        var last = Rows.LastOrDefault(r => r.IsWorking);
        InsertRow(Rows.Count, SetKind.Working, last?.WeightText ?? "", last?.RepsText ?? "");
    }

    private bool HasRoomForARow()
    {
        if (Rows.Count < SetService.MaxSetsPerExercisePerDay) return true;
        Error = $"At most {SetService.MaxSetsPerExercisePerDay} sets per exercise per day.";
        return false;
    }

    private void InsertRow(int index, SetKind kind, string weight, string reps)
    {
        _loading = true;
        Rows.Insert(index, new SetRowViewModel(this, index + 1, kind, weight, reps));
        for (var i = 0; i < Rows.Count; i++) Rows[i].Number = i + 1;
        _loading = false;
        Error = null;
        Info = null;
        RowsReshaped();
        RefreshPrompts();
    }

    [RelayCommand]
    private async Task PrefillAsync()
    {
        try
        {
            var last = await _sets.GetLastSessionAsync(UserId, _exerciseId, _today, _day.SplitDayId);
            if (last.Count == 0) { Error = null; Info = "No earlier session to copy yet."; return; }

            RebuildRows(last.Select(ToRow));
            Error = null;
            Info = $"Filled from {FormatDate(last[0].Date)}. Change anything, then save.";

        }
        catch (Exception)
        {
            Error = "Could not load your last session.";
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (IsPerSide && BarError is not null)
        {
            Error = BarError;
            Info = null;
            return;
        }

        var inputs = new List<SetInput>();
        for (var i = 0; i < Rows.Count; i++)
        {
            var row = Rows[i];
            if (row.IsEmpty) continue;   // empty rows are ignored

            if (!TryReadTotal(row.WeightText, out var kg) || row.CountedReps is not { } reps)
            {
                Error = IsOneSided
                    ? $"Set {i + 1}: enter the weight (0 for bodyweight) and the reps for each side."
                    : $"Set {i + 1}: enter the weight (0 for bodyweight) and the number of reps.";
                Info = null;
                return;
            }
            inputs.Add(IsOneSided
                ? new SetInput(row.Kind, reps, kg, int.Parse(row.LeftRepsText.Trim(), CultureInfo.InvariantCulture),
                    int.Parse(row.RepsText.Trim(), CultureInfo.InvariantCulture))
                : new SetInput(row.Kind, reps, kg));
        }

        var before = _history.Pr.Current;
        var hadPrToday = _history.Pr.Entries.Any(e => e.Date == _today && e.Kind == PrEntryKind.Pr);
        var result = await _sets.SaveDayAsync(UserId, _exerciseId, inputs);
        if (!result.Success) { Error = Units.AsUnit(result.Error, _units); Info = null; return; }

        _history = await _sets.GetHistoryAsync(UserId, _exerciseId);
        await RebuildFromSavedAsync();
        ShowPr();

        var after = _history.Pr.Current;
        var improved = after is not null && after.Kind != PrEntryKind.Manual
                       && PrCalculator.Beats(after.WeightKg, after.Reps, before, after.Left, after.Right);
        Error = null;
        IsPrFresh = improved;
        Info = inputs.Count == 0 ? "Cleared today's sets."
             : improved ? after!.Kind == PrEntryKind.Baseline ? $"Saved. First PR: {BestText}."
                          : hadPrToday ? $"Saved. Today’s PR is now {BestText}." : $"Saved. New PR: {BestText}!"
             : "Saved.";
        if (JustAdded && _day is not null) _shell().ShowDay(_day, _splitName, openAdd: true);
    }

    // ---------- planned sets ----------

    // + adds a row of that kind (warm-ups go after the last warm-up, working sets at the end);
    // − removes the last row of that kind, an empty one first so nothing you typed is lost
    [RelayCommand]
    private void MoreWarmup()
    {
        if (WarmupSets >= DayExerciseService.MaxWarmupSets)
        {
            Error = $"Warmup sets must be 0 to {DayExerciseService.MaxWarmupSets}.";
            return;
        }
        if (!HasRoomForARow()) return;
        var lastWarmup = Rows.LastOrDefault(r => r.IsWarmup);
        InsertRow(lastWarmup is null ? 0 : Rows.IndexOf(lastWarmup) + 1, SetKind.Warmup, "", "");
    }

    [RelayCommand]
    private void MoreWorking()
    {
        if (WorkingSets >= DayExerciseService.MaxWorkingSets)
        {
            Error = $"Working sets must be 1 to {DayExerciseService.MaxWorkingSets}.";
            return;
        }
        AddRow();
    }

    [RelayCommand] private void FewerWarmup() => RemoveLastOfKind(warmup: true);

    [RelayCommand]
    private void FewerWorking()
    {
        if (WorkingSets <= 1)
        {
            Error = $"Working sets must be 1 to {DayExerciseService.MaxWorkingSets}.";
            return;
        }
        RemoveLastOfKind(warmup: false);
    }

    private void RemoveLastOfKind(bool warmup)
    {
        var ofKind = Rows.Where(r => warmup ? r.IsWarmup : r.IsWorking).ToList();
        var row = ofKind.LastOrDefault(r => string.IsNullOrWhiteSpace(r.WeightText) && string.IsNullOrWhiteSpace(r.RepsText))
                  ?? ofKind.LastOrDefault();
        if (row is null) return;
        Error = null;
        RemoveRow(row);
    }

    // ---------- PR ----------

    private void ShowPr()
    {
        var pr = _history.Pr;
        if (pr.Current is not { } cur)
        {
            BestText = "No PR yet";
            OneRmText = "";
            BestNote = "Your first working set sets it.";
        }
        else
        {
            BestText = $"{Units.LiftText(cur.WeightKg, _units)} × {PerHand.Reps(cur.Reps, cur.Left, cur.Right)}";
            OneRmText = $"≈ {Units.LiftText(Math.Round(cur.OneRepMaxKg, 1), _units)} est. 1RM";
            BestNote = cur.Kind == PrEntryKind.Manual ? "Edited by you" : $"Set on {FormatDate(cur.Date)}";
        }

        CanUndoPrEdit = pr.Current is { Kind: PrEntryKind.Manual };

        HasPr = pr.Current is not null;
        if (pr.Current is { } c)
        {
            PrWeight = W(c.WeightKg);
            PrReps = PerHand.Reps(c.Reps, c.Left, c.Right);
            PrSpoken = PerHand.Spoken(W(c.WeightKg), c.Reps, c.Left, c.Right, Unit);
            PrOneRm = Units.LiftText(Math.Round(c.OneRepMaxKg, 1), _units);
            PrDateText = c.Kind == PrEntryKind.Manual ? $"Edited {FormatShort(c.Date)}"
                       : c.Date == _today ? "Today" : c.Date.ToString("ddd d MMM", CultureInfo.InvariantCulture);
        }
        ShowTopSets();
        ShowWeeks();
    }

    private void ShowWeeks()
    {
        HasWeeks = _history.Sets.Any(s => s.Kind == SetKind.Working);
        var page = WeeklyStats.Build(_history.Sets, _history.Pr.Entries, _today, _weekPage, ChartHeight, _units);
        WeekBars = page.Bars;
        WeekRangeText = page.RangeText;
        HasOlderWeeks = page.HasOlder;
        HasNewerWeeks = page.HasNewer;
    }

    /// <summary>The six weeks before the ones shown (a swipe to the right, or the ‹ button).</summary>
    [RelayCommand(CanExecute = nameof(HasOlderWeeks))]
    private void OlderWeeks() { _weekPage++; ShowWeeks(); }

    /// <summary>The six weeks after the ones shown (a swipe to the left, or the › button).</summary>
    [RelayCommand(CanExecute = nameof(HasNewerWeeks))]
    private void NewerWeeks() { _weekPage--; ShowWeeks(); }

    [RelayCommand]
    private Task UndoPrEdit() => _history.Pr.Current is { Kind: PrEntryKind.Manual } c ? RemoveAdjustmentAsync(c.Date) : Task.CompletedTask;

    private string FormatShort(DateOnly d) => d == _today ? "today" : d.ToString("d MMM", CultureInfo.InvariantCulture);

    /// <summary>The heaviest working set of each of the last sessions (today included), oldest first.</summary>
    private void ShowTopSets()
    {
        var tops = _history.Sets
            .Where(x => x.Kind == SetKind.Working)
            .GroupBy(x => x.Date)
            .Select(g => PrCalculator.BestFirst(g).First())
            .OrderByDescending(x => x.Date).Take(ChartSessions).Reverse().ToList();
        HasTopSets = tops.Count > 1;
        if (!HasTopSets) { TopSets = []; return; }

        // Bars start a little under the lightest so the differences show; the PR day is highlighted
        var lo = tops.Min(x => x.WeightKg) * 0.8;
        var hi = Math.Max(tops.Max(x => x.WeightKg), lo + 1);
        var prDate = _history.Pr.Current is { Kind: not PrEntryKind.Manual } p ? p.Date : (DateOnly?)null;
        TopSets = tops.Select(x => new TopSetBar(
            x.Date.ToString("d MMM", CultureInfo.InvariantCulture),
            W(x.WeightKg),
            Math.Max(6, Math.Round((x.WeightKg - lo) / (hi - lo) * ChartHeight)),
            x.Date == prDate)).ToList();
    }

    [RelayCommand]
    private void StartEditPr()
    {
        var cur = _history.Pr.Current;
        PrWeightText = cur is null ? "" : W(cur.WeightKg);
        PrRepsText = cur is null ? "" : (IsOneSided ? cur.Right ?? cur.Reps : cur.Reps).ToString(CultureInfo.InvariantCulture);
        PrLeftText = cur is null || !IsOneSided ? "" : (cur.Left ?? cur.Reps).ToString(CultureInfo.InvariantCulture);
        PrOneRmInput = "";      // empty = estimate from weight and reps
        Error = null;
        ClearPrErrors();
        Info = null;
        IsEditingPr = true;
    }

    [RelayCommand] private void CancelEditPr() { IsEditingPr = false; Error = null; ClearPrErrors(); }

    [RelayCommand]
    private async Task SavePrAsync()
    {
        try
        {
            ClearPrErrors();
            Error = null;
            if (!Units.TryParseLift(PrWeightText, _units, out var kg)) PrWeightError = _units == UnitSystem.Metric ? "Enter the weight in kg, e.g. 100 or 82.5." : "Enter the weight in lb, e.g. 225 or 182.5.";
            int reps;
            int? left = null, right = null;
            if (!IsOneSided)
            {
                if (!NumberParsing.TryParseReps(PrRepsText, out reps)) PrRepsError = "Enter the number of reps.";
            }
            else if (TryParseSide(PrLeftText, out var l) && TryParseSide(PrRepsText, out var r) && Math.Max(l, r) > 0)
                (left, right, reps) = (l, r, Math.Max(l, r));
            else
            {
                reps = 0;
                PrRepsError = "Enter the reps for both sides.";
            }
            if (PrWeightError is not null || PrRepsError is not null) return;

            double? oneRm = null;
            if (!string.IsNullOrWhiteSpace(PrOneRmInput))
            {
                if (!Units.TryParseLift(PrOneRmInput, _units, out var rm))
                {
                    PrOneRmError = "The 1RM must be a number, or leave it empty.";
                    return;
                }
                oneRm = rm;
            }

            var result = await _sets.SetPrAsync(UserId, _exerciseId, kg, reps, oneRm, left: left, right: right);
            if (!result.Success)
            {
                switch (result.Field)
                {
                    case FormField.Weight: PrWeightError = Units.AsUnit(result.Error, _units); break;
                    case FormField.Reps: PrRepsError = Units.AsUnit(result.Error, _units); break;
                    case FormField.OneRepMax: PrOneRmError = Units.AsUnit(result.Error, _units); break;
                    default: Error = Units.AsUnit(result.Error, _units); break;
                }
                return;
            }

            _history = await _sets.GetHistoryAsync(UserId, _exerciseId);
            ShowPr();
            RefreshPrompts();
            IsEditingPr = false;

            // Sets logged today are applied after today's edit, so a heavier one today wins
            var cur = _history.Pr.Current;
            if (cur is null || cur.WeightKg != Math.Round(kg, 2) || cur.Reps != reps || cur.Left != left || cur.Right != right)
            {
                Info = null;
                Error = "Sets you logged today are heavier than that, so the PR stays. Edit those sets to lower it today.";
            }
            else
            {
                Error = null;
                Info = "PR updated.";
            }

        }
        catch (Exception)
        {
            Error = "Could not save the PR.";
        }
    }

    internal async Task RemoveAdjustmentAsync(DateOnly date)
    {
        try
        {
            if (!await _sets.RemovePrAdjustmentAsync(UserId, _exerciseId, date))
            {
                Error = "Could not undo that edit.";
                return;
            }

            _history = await _sets.GetHistoryAsync(UserId, _exerciseId);
            ShowPr();
            RefreshPrompts();
            Error = null;
            Info = "Edit undone. The PR follows your logged sets again.";

        }
        catch (Exception)
        {
            Error = "Could not undo that edit.";
        }
    }

    // Waits for a plan save still in flight, so the day list shows the new set counts
    [RelayCommand]
    private async Task BackAsync()
    {
        await _planSave;
        await _barSave;
        _shell().ShowDay(_day, _splitName);
    }
    [RelayCommand] private void ShowDashboard() => _shell().ShowHome();
}