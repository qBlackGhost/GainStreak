using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymApp.Core;
using GymApp.Services;
using GymApp.Social;

namespace GymApp.App.ViewModels;

public partial class HomeViewModel : ViewModelBase, IClosesOnBack
{
    /// <summary>Back closes the check-in, the live workout's sheets, the undo question or the points history first.</summary>
    public bool CloseOnBack()
    {
        if (IsCheckingIn) { CheckIn = null; return true; }
        if (Picker is not null) { Picker = null; return true; }
        if (IsLocationNoteOpen) { AnswerLocationNote(false); return true; }
        if (IsReturnOpen) { _ = ContinueWorkoutAsync(); return true; }
        if (Vacation.CloseOnBack()) return true;
        if (IsCardioPromptOpen) { SkipCardio(); return true; }
        if (Live?.CloseOnBack() == true) return true;
        if (IsConfirmingUndo) { IsConfirmingUndo = false; return true; }
        if (IsPointsHistoryOpen) { IsPointsHistoryOpen = false; return true; }
        return false;
    }

    private readonly bool _hasTips;   // the live card's "How to do it" link (0.28.0)
    private readonly SessionService _session;
    private readonly IPlatform _platform;   // the last week card's Share (0.28.0)
    private readonly Func<MainViewModel> _shell;
    private readonly WorkoutService _workouts;
    private readonly StreakService _streaks;
    private readonly CalorieService _calories;
    private readonly PointsService _points;
    private readonly GymService _gyms;
    private readonly ProfileService _profiles;
    private readonly ILeaderboardService _leaderboard;
    private readonly SetService _sets;
    private readonly WorkoutMenuService _menu;
    private readonly MissedDayService _missedDays;
    private readonly GymSummaryService _gymSummary;
    private readonly LiveWorkoutService _liveWorkouts;
    private readonly LiveWorkoutWatcher _watcher;
    private readonly INotificationScheduler _notifications;
    private readonly ILocationProvider _location;
    private readonly CardioService _cardio;
    private readonly VacationService _vacations;
    private readonly AwayWatcher _away;
    private readonly FoodService _food;

    public HomeViewModel(SessionService session, Func<MainViewModel> shell,
                         WorkoutService workouts, StreakService streaks, CalorieService calories,
                         PointsService points, GymService gyms, ProfileService profiles,
                         ILeaderboardService leaderboard,
                         SetService sets, WorkoutMenuService menu, MissedDayService missedDays,
                         GymSummaryService gymSummary, IAccountService accounts, PointsHistoryViewModel pointsHistory,
                         InboxService inbox, IPlatform platform, LiveWorkoutService liveWorkouts,
                         LiveWorkoutWatcher watcher, INotificationScheduler notifications, ILocationProvider location,
                         CardioService cardio, VacationService vacations, AwayWatcher away, FoodService food, RecapService recap)
    {
        _recap = recap;
        _platform = platform;
        HasRecap = platform.HasRecap;
        Week = new WeekCardViewModel { HasRecap = HasRecap, OpenRecap = () => shell().ShowRecap() };
        _food = food;
        _vacations = vacations;
        _away = away;
        Vacation = new VacationCardViewModel(vacations, () => _session.CurrentUser?.Id, VacationChangedAsync);
        _location = location;
        _cardio = cardio;
        _inbox = inbox;
        _liveWorkouts = liveWorkouts;
        _watcher = watcher;
        _notifications = notifications;
        // The return popup and the 4-hour / midnight stop (18b) come from the watcher, on any thread
        watcher.Listen(() => Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = RefreshAsync()));
        // The server check after startup found no connection (0.28.0): show the offline line
        session.ListenOffline(() => Avalonia.Threading.Dispatcher.UIThread.Post(() => OnPropertyChanged(nameof(OfflineNotice))));
        // Back from a locked phone: the cardio timer checks the gym straight away (0.18.2)
        watcher.ListenForeground(() => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (Cardio is { } c) _ = c.CheckNowAsync();
            _ = CheckAwayAsync();   // back in front: maybe on a trip now (19c)
        }));
        CardioNotificationActions.Listen(action => Avalonia.Threading.Dispatcher.UIThread.Post(() => OnCardioNotificationAction(action)));
        HasLiveWorkout = platform.HasLiveWorkout;
        _reduceMotion = () => platform.ReduceMotion;
        HasFoodLog = platform.HasFoodLog;
        _hasTips = platform.HasTips;
        PointsHistory = pointsHistory;
        _session = session;
        _accounts = accounts;
        _shell = shell;
        _workouts = workouts;
        _streaks = streaks;
        _calories = calories;
        _points = points;
        _gyms = gyms;
        _profiles = profiles;
        _leaderboard = leaderboard;
        _sets = sets;
        _menu = menu;
        _missedDays = missedDays;
        _gymSummary = gymSummary;
        TodayWorkout = new TodayWorkoutCardViewModel(shell, canVerify: HasLiveWorkout);
        StartupTrace.Mark("home view model");
        _loaded = RefreshAsync();   // also recalculates the streak and syncs points, so overnight changes show correctly
        StartupTrace.After(_loaded, "home data");
    }

    private readonly Task _loaded;

    /// <summary>The "Start workout" control (Phase 24): once Home has loaded, starts today's workout as the button would
    /// (a rest day opens the exercise picker). Does nothing when the button isn't offered (logged, live, a missed day).</summary>
    public async Task StartWhenLoadedAsync()
    {
        await _loaded;
        if (CanStart && !IsLive && !IsCardio) await StartAsync(null);
    }

    /// <summary>The Helper's "Start today only" (0.28.0, backlog 5d): the rest day's one-off workout of these exercises,
    /// started as the picker's Start does, once Home has loaded.</summary>
    public async Task StartPickedWhenLoadedAsync(IReadOnlyList<int> exerciseIds)
    {
        await _loaded;
        if (!IsLive && !IsCardio) await StartAsync(exerciseIds);
    }

    private readonly IAccountService _accounts;
    private readonly InboxService _inbox;

    public string Username => _session.CurrentUser?.Username ?? "";

    /// <summary>"You're offline. Last updated 14:05." under the friends card, when the board came from the cache.</summary>
    [ObservableProperty] public partial string? FriendsStale { get; set; }

    /// <summary>Signed in with the cached password: the server couldn't be reached.</summary>
    public string? OfflineNotice => _session.SignedInOffline ? "You're offline. Friends will update when you're back online." : null;
    public string Initials => UserInitials.Of(Username);

    // ===== Streak hero: the big number, and today's gauge (cold until checked in, then on fire) =====
    [ObservableProperty] public partial int StreakCurrent { get; set; }
    [ObservableProperty] public partial string BestStreakText { get; set; } = "";
    /// <summary>"day" or "days" beside the streak number ("1 day in a row").</summary>
    [ObservableProperty] public partial string StreakDaysWord { get; set; } = "days";
    [ObservableProperty] public partial string GymsThisMonth { get; set; } = "–";
    [ObservableProperty] public partial bool IsDone { get; set; }
    [ObservableProperty] public partial bool IsRestDay { get; set; }
    [ObservableProperty] public partial bool IsTrainingOpen { get; set; }
    [ObservableProperty] public partial bool IsRestOpen { get; set; }
    [ObservableProperty] public partial string GaugeKicker { get; set; } = "TODAY";
    [ObservableProperty] public partial bool IsMakeUpDay { get; set; }
    [ObservableProperty] public partial string GaugeTitle { get; set; } = "";
    [ObservableProperty] public partial string GaugeSub { get; set; } = "";
    /// <summary>The live workout's time left (0.28.0), a pill under the exercise count. The gauge grows to hold it.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasTimeLeft), nameof(GaugeHeight))]
    public partial string? GaugeTimeLeft { get; set; }
    public bool HasTimeLeft => GaugeTimeLeft is not null;
    public double GaugeHeight => HasTimeLeft ? 300 : 260;
    [ObservableProperty] public partial string StatusText { get; set; } = "";

    /// <summary>Sets were logged today, but no check-in yet.</summary>
    [ObservableProperty] public partial bool ShowSetsHint { get; set; }

    // ===== Live workout (Phase 18, phones): Start workout, the card under the streak card, focus mode =====

    /// <summary>The head logs through the live workout instead of "I went today" (phones; the TestBench can switch).</summary>
    public bool HasLiveWorkout { get; }
    public bool HasCheckIn => !HasLiveWorkout;

    /// <summary>The open session's card. While it's open Home is in focus mode: only the streak card and the card.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLive), nameof(ShowDashboard), nameof(ShowStreakNote), nameof(ShowStartCardio), nameof(ShowRecapCard))]
    public partial LiveWorkoutCardViewModel? Live { get; set; }

    /// <summary>The iPhone's Live Activity follows the card: shown while it's open, ended when it goes (0.20.0).</summary>
    partial void OnLiveChanged(LiveWorkoutCardViewModel? value)
    {
        if (value is null) _holdSweep = false;
        _watcher.ShowActivity(value?.Info);
    }

    public bool IsLive => Live is not null;
    /// <summary>The rest of Home (setup, week, today's workout, cards) shows only with no live workout and no cardio session
    /// open: both have their own screen, with the streak and the timer (0.28.0).</summary>
    public bool ShowDashboard => !IsLive && !IsCardio;

    // ===== Cardio after a workout (0.18.2, phones): the prompt after Finish, then the timer card =====

    /// <summary>The open cardio timer's card, under the streak card. Home stays as it is around it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCardio), nameof(ShowDashboard), nameof(ShowRecapCard), nameof(ShowEndedNoteCard), nameof(ShowStreakNote), nameof(ShowStartCardio), nameof(ShowGauge), nameof(GymPromptOnScreen), nameof(ShareQuestionOnScreen))]
    public partial CardioCardViewModel? Cardio { get; set; }

    public bool IsCardio => Cardio is not null;

    /// <summary>A cardio session is open (0.28.0): the streak card keeps its counter but not the gauge, and the timer screen
    /// follows it; the Start and Logged rows wait.</summary>
    partial void OnCardioChanged(CardioCardViewModel? value) => UpdateHero();

    /// <summary>The gauge on the streak card: not while a missed day needs a choice, nor while cardio is running.</summary>
    public bool ShowGauge => !HasMissedDay && !IsCardio;

    /// <summary>"Start cardio" on Home (0.28.0, backlog 2k): phones, with no workout, cardio or prompt open and no missed
    /// day waiting. It sits under Start workout, and under Logged after a workout; on a rest day it leads.</summary>
    public bool ShowStartCardio => HasLiveWorkout && !IsLive && !IsCardio && !IsCardioPromptOpen && !HasMissedDay;
    public bool StartCardioLeads => IsRestOpen;

    /// <summary>"Continue with a cardio session?", right after Finish.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(GymPromptOnScreen), nameof(ShareQuestionOnScreen), nameof(ShowStartCardio), nameof(CardioPromptOnScreen))]
    public partial bool IsCardioPromptOpen { get; set; }

    /// <summary>Badges wait while the cardio prompt is up (0.28.0): they come after the cardio, or when it is skipped.</summary>
    partial void OnIsCardioPromptOpenChanged(bool value) => HoldBadgeNews(value || GainHold);

    /// <summary>Popups wait for the points animation (0.28.0): while points were just earned and the level card has not played
    /// them yet, the cardio question, the gym and sharing questions and the badge news stay back, so Home is visible. The view
    /// clears it when the animation ends or is skipped; a timer clears it too, in case the card never plays.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(GymPromptOnScreen), nameof(ShareQuestionOnScreen), nameof(CardioPromptOnScreen))]
    public partial bool GainHold { get; set; }

    public bool CardioPromptOnScreen => IsCardioPromptOpen && !GainHold;

    /// <summary>After the cardio (done or skipped) the badge sheets come first, then the level card plays the points, then
    /// the gym and sharing questions: they all wait while this is set (0.28.0).</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(GymPromptOnScreen), nameof(ShareQuestionOnScreen))]
    public partial bool BadgesFirst { get; set; }

    /// <summary>The end of a workout and/or cardio (0.29.0): the badge sheets it earned come first (Next, Done), and once
    /// the last one is closed Home plays the finish: the page eases to the top, the arc catches fire, and the level card
    /// counts all the points the workout and the cardio earned in one go. Never throws: the points show whatever happens.</summary>
    private async Task BadgesThenPointsAsync(PointsSync? points)
    {
        BadgesFirst = true;   // the gym and sharing questions wait too
        try
        {
            var shell = _shell();
            await shell.PresentBadgeNewsAfterSessionAsync();
            await shell.WaitForBadgeSheetAsync();
        }
        catch (Exception) { /* no shell (tests): straight to the arc and the points */ }
        try
        {
            await ShowFinishArcAsync();
            ApplyPoints(points);
        }
        finally { BadgesFirst = false; }   // after the points, so GainHold takes over without a gap
    }

    /// <summary>The finished workout's fire arc was held back while the cardio question, the cardio or a popup covered Home:
    /// the view scrolls to the top and releases it (<see cref="ReleaseFill"/>), then it gets its 1.4 s to draw.</summary>
    private bool _holdFire;
    private TaskCompletionSource? _fireReleased;

    private async Task ShowFinishArcAsync()
    {
        if (!_holdFire) return;
        if (RingChanged is null) { _holdFire = false; UpdateHero(); return; }
        _holdSweep = true;
        _fireReleased = new TaskCompletionSource();
        RingChanged.Invoke(this, EventArgs.Empty);
        await Task.WhenAny(_fireReleased.Task, Task.Delay(1500));
        if (_holdFire) { _holdSweep = false; _holdFire = false; UpdateHero(); }
        await Task.Delay(1400);
    }

    /// <summary>"Start cardio" from inside the workout: the workout's points wait for the cardio, so both play together.</summary>
    private bool _deferPoints;
    private int _gainHoldRun;

    /// <summary>The safety release only counts while Home can show the card: a live workout (or the cardio screen) keeps the
    /// hold, so the animation still plays, and the popups wait for it, when the workout ends.</summary>
    private void ArmGainTimer(int run)
        => _ = Task.Delay(8000).ContinueWith(_ => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (run != _gainHoldRun) return;
            if (IsLive || IsCardio) ArmGainTimer(run); else GainHold = false;
        }));

    partial void OnGainHoldChanged(bool value)
    {
        if (value)
        {
            HoldBadgeNews(true);
            ArmGainTimer(++_gainHoldRun);
            return;
        }
        _gainHoldRun++;
        if (IsCardioPromptOpen) return;   // the cardio question still holds them
        HoldBadgeNews(false);
        _ = _shell().PresentBadgeNewsAfterSessionAsync();
    }

    private void HoldBadgeNews(bool held)
    {
        try { _shell().BadgeNewsHeld = held; } catch (Exception) { /* no shell (tests) */ }
    }
    [ObservableProperty] public partial string? CardioPromptError { get; set; }

    private CardioCardViewModel CardioCard(int userId, CardioInfo info) =>
        new(_cardio, _location, userId, info, CardioEndedAsync, activity: _watcher.ShowCardioActivity);

    [RelayCommand]
    private async Task StartCardioAsync()
    {
        if (_session.CurrentUser is not { } user) return;
        CardioPromptError = null;
        try
        {
            var (info, error) = await _cardio.StartAsync(user.Id);
            if (info is null) { ReportCardioError(error ?? "Could not start the timer."); return; }
            IsCardioPromptOpen = false;
            Cardio = CardioCard(user.Id, info);
            CanUndo = false;   // the minutes go onto today's log
        }
        catch (Exception)
        {
            ReportCardioError("Could not start the timer.");
        }
    }

    /// <summary>Pause, Resume or Finish cardio from the Android notification (0.28.0).</summary>
    private void OnCardioNotificationAction(string action)
    {
        if (Cardio is not { } card) { CardioNotificationActions.Clear(); return; }
        switch (action)
        {
            case CardioNotificationActions.Pause when card.IsRunning: card.PauseCommand.Execute(null); break;
            case CardioNotificationActions.Resume when !card.IsRunning && !card.HasLeftGym: card.ResumeCommand.Execute(null); break;
            case CardioNotificationActions.Finish: card.FinishCommand.Execute(null); break;
        }
    }

    /// <summary>The prompt shows the error under its chips; the buttons elsewhere on Home use the page's error line.</summary>
    private void ReportCardioError(string text)
    {
        if (IsCardioPromptOpen) CardioPromptError = text; else Error = text;
    }

    [RelayCommand]
    private void SkipCardio()
    {
        // Home comes back with the old level; the badges that waited show first, then the arc and the points play
        var pending = _pendingPoints;
        _pendingPoints = null;
        IsCardioPromptOpen = false;
        CardioPromptError = null;
        _ = BadgesThenPointsAsync(pending);
    }

    /// <summary>Finish cardio, or the timer stopped by itself: the card goes and Home shows the day's points with it.</summary>
    private async Task CardioEndedAsync(CardioEndResult? result)
    {
        if (Cardio is null) return;
        Cardio = null;
        _watcher.ShowCardioActivity(null);
        _deferPoints = false;
        var held = _pendingPoints;   // the workout's points waited for the cardio; this sync includes them
        _pendingPoints = null;
        // The arc and the points (the workout's and the cardio's together) play first, then the badges that waited
        _ = BadgesThenPointsAsync(result is { Log.Points: { } points } ? points : held);
        await RefreshAsync();
        RefreshAppBarStreak();   // cardio on its own can add a streak day
    }

    /// <summary>The arc fills with the share of exercises done (phones, during and after a live workout).</summary>
    [ObservableProperty] public partial bool ShowProgressArc { get; set; }
    [ObservableProperty] public partial double ProgressSweep { get; set; }
    /// <summary>Some of the arc is on fire: the cold dashes go and the day's name glows.</summary>
    [ObservableProperty] public partial bool IsArcHot { get; set; }

    /// <summary>The fire arc is in the tree for the whole live workout (0.28.0), but only drawn once it has a sweep: it is
    /// built, with its glow, before the first fill, so the first fill is animated instead of stalling while the arc is
    /// first created.</summary>
    [ObservableProperty] public partial bool ArcVisible { get; set; }
    [ObservableProperty] public partial double ArcOpacity { get; set; }
    [ObservableProperty] public partial bool ShowColdArc { get; set; }
    [ObservableProperty] public partial bool ShowFireArc { get; set; }
    [ObservableProperty] public partial bool IsTitleHot { get; set; }
    /// <summary>Today is a rest day that didn't add to the streak (0.18.1): the streak is kept but frozen, so the flame,
    /// the number and the arc turn to ice instead of fire. Not during a live workout.</summary>
    [ObservableProperty] public partial bool IsStreakStale { get; set; }
    [ObservableProperty] public partial bool ShowRestArc { get; set; }

    /// <summary>Phones before a workout: Start workout (or why it can't start yet), and after one: the result and Undo.</summary>
    [ObservableProperty] public partial bool ShowStartRow { get; set; }
    [ObservableProperty] public partial bool ShowDoneRow { get; set; }
    [ObservableProperty] public partial bool CanStart { get; set; }
    [ObservableProperty] public partial string StartLabel { get; set; } = "Start workout";
    [ObservableProperty] public partial bool ShowPickSplit { get; set; }
    [ObservableProperty] public partial bool ShowBuildWorkout { get; set; }
    [ObservableProperty] public partial string? ResultText { get; set; }

    /// <summary>"Workout not counted": after End workout below half, until the next workout starts.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowEndedNoteCard))] public partial bool ShowEndedNote { get; set; }
    /// <summary>The red "Workout not counted" note: not while a cardio session has the screen.</summary>
    public bool ShowEndedNoteCard => ShowEndedNote && !IsCardio;
    /// <summary>"Train today or tomorrow to keep your streak. Your sets are kept."</summary>
    public string EndedNoteText => MissedDayRules.RiskText(_risk) is { } risk ? $"{risk} Your sets are kept." : "Your sets are kept.";

    /// <summary>What the streak needs today when no workout is finished: the notes only say it when it is true.</summary>
    private StreakRisk _risk;

    /// <summary>"Continue your workout?" after 12 minutes or more away (18b).</summary>
    [ObservableProperty] public partial bool IsReturnOpen { get; set; }

    /// <summary>"Stopped after 4 hours · +2 pts": once, the next time Home shows after a session ended by itself.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasStopNote))] public partial string? StopNoteTitle { get; set; }
    [ObservableProperty] public partial string? StopNoteText { get; set; }
    [ObservableProperty] public partial bool IsStopNoteBad { get; set; }
    public bool HasStopNote => !string.IsNullOrEmpty(StopNoteTitle);
    private LiveStopNote? _stopNote;

    /// <summary>A rest day's Start workout anyway (0.18.1): the sheet to pick any exercises, while it's open.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPicking))]
    public partial RestDayPickerViewModel? Picker { get; set; }

    public bool IsPicking => Picker is not null;

    // ===== Level pill =====
    [ObservableProperty] public partial int LevelNumber { get; set; } = 1;

    // ===== Calories card =====
    [ObservableProperty] public partial string? CalorieGoalType { get; set; }
    [ObservableProperty] public partial string CaloriesCenter { get; set; } = "—";
    [ObservableProperty] public partial string CaloriesCenterSub { get; set; } = "not logged";
    [ObservableProperty] public partial double CaloriesSweep { get; set; }
    [ObservableProperty] public partial bool CaloriesHit { get; set; }
    [ObservableProperty] public partial string? CaloriesTip { get; set; }
    [ObservableProperty] public partial string CaloriesResult { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCaloriesForm), nameof(ShowCaloriesResult))]
    public partial bool IsCaloriesLogged { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCaloriesForm), nameof(ShowCaloriesResult))]
    public partial bool IsEditingCalories { get; set; }

    /// <summary>The desktop's one-box form. On the phones (Phase 26) food is logged on the Add food sheet instead.</summary>
    public bool ShowCaloriesForm => !HasFoodLog && (!IsCaloriesLogged || IsEditingCalories);

    /// <summary>The "On target · +10 pts" row: after logging; on the phones whenever there is something logged.</summary>
    public bool ShowCaloriesResult => HasFoodLog ? IsCaloriesLogged : !ShowCaloriesForm;

    /// <summary>Phones: the card's button is Add food, which opens the sheet.</summary>
    public bool HasFoodLog { get; }

    /// <summary>Phones (Phase 27): the same calories card as the Calories screen's: ring, Goal and Eaten, macro bars.</summary>
    public TodayCaloriesViewModel TodayCard { get; } = new();

    /// <summary>Phones (0.29 declutter H1): Home's one-row calories card, "1,200 kcal eaten · no goal yet" or
    /// "1,200 / 2,100 kcal · 900 left". The full card lives on the Calories tab.</summary>
    [ObservableProperty] public partial string CaloriesRowText { get; set; } = "0 kcal eaten · no goal yet";

    public static string CaloriesRowLine(int eaten, int? goal) => goal is not { } g
        ? $"{CalorieGoals.K(eaten)} kcal eaten · no goal yet"
        : g - eaten >= 0
            ? $"{CalorieGoals.K(eaten)} / {CalorieGoals.K(g)} kcal · {CalorieGoals.K(g - eaten)} left"
            : $"{CalorieGoals.K(eaten)} / {CalorieGoals.K(g)} kcal · {CalorieGoals.K(eaten - g)} over";

    // ===== Dashboard cards =====
    public TodayWorkoutCardViewModel TodayWorkout { get; }
    public WeekCardViewModel Week { get; }

    // ===== The weekly recap (0.28.0, phones): This week's link and line, and the Monday/Tuesday "last week" card =====
    private readonly RecapService _recap;
    public bool HasRecap { get; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasRecapCard), nameof(ShowRecapCard))]
    public partial RecapHomeCardViewModel? RecapCard { get; set; }
    public bool HasRecapCard => RecapCard is not null;
    public bool ShowRecapCard => HasRecapCard && ShowDashboard;

    /// <summary>Last week's card shows only when last week had training days (a vacation week still shows).</summary>
    public static bool ShowsLastWeekCard(WeekRing ring) => ring.Planned > 0 || ring.AllVacation;

    /// <summary>This week's line, and on Monday and Tuesday last week's card unless it was closed for that week.</summary>
    private async Task RefreshRecapAsync(int userId, DateOnly today)
    {
        try
        {
            var week = await _recap.GetWeekAsync(userId, today, today, withBadges: false);
            Week.RecapLine = WeeklyRecap.HomeLine(week.Ring, week.Prs.Count);
            var lastMonday = PointsCalculator.MondayOf(today).AddDays(-7);
            var last = WeeklyRecap.ShowsLastWeekCard(today, week.FirstMonday, await _recap.GetCardClosedWeekAsync(userId))
                ? await _recap.GetWeekAsync(userId, lastMonday, today, withBadges: false)
                : null;
            // 0.29 declutter H7: no card for a week without training days (nothing to see or share)
            RecapCard = last is not null && ShowsLastWeekCard(last.Ring)
                ? new RecapHomeCardViewModel(last,
                    () => _shell().ShowRecap(lastMonday), () => CloseRecapCardAsync(userId, lastMonday),
                    _platform.CanShareImage ? (png, name) => _platform.ShareImageAsync(png, name, null) : null,
                    _sets.UnitsFor(userId) == UnitSystem.Imperial)
                : null;
        }
        catch (Exception)
        {
            Week.RecapLine = null;   // the row still shows; the recap opens from the link
            RecapCard = null;
        }
    }

    private async Task CloseRecapCardAsync(int userId, DateOnly monday)
    {
        RecapCard = null;
        try { await _recap.CloseCardAsync(userId, monday); }
        catch (Exception) { /* it comes back next time Home loads */ }
    }
    public RecentPrsCardViewModel RecentPrs { get; } = new();

    /// <summary>Draws the PR card; the tests swap it for a fake (rendering needs the UI).</summary>
    public Func<PrShareImage, byte[]> RenderPrImage { get; set; } = Views.PrImageView.RenderPng;

    /// <summary>Shares the PR card for a recent PR through the phone's share sheet (0.28.0, backlog 10).</summary>
    private async Task SharePrAsync(RecentPr pr, UnitSystem units)
    {
        try
        {
            var image = PrShareImage.From(pr.ExerciseName, pr.Date, pr.WeightKg, pr.Reps, pr.PrevWeightKg, pr.PrevReps, pr.PrevDate,
                AppClock.Today, units, pr.Left, pr.Right, pr.PrevLeft, pr.PrevRight);
            await _platform.ShareImageAsync(RenderPrImage(image), image.FileName, null);
        }
        catch (Exception)
        {
            Error = "Could not share your PR.";
        }
    }

    [ObservableProperty] public partial string TodayTitle { get; set; } = "";
    [ObservableProperty] public partial string TodayHint { get; set; } = "";
    [ObservableProperty] public partial string LogLabel { get; set; } = "I went today";
    [ObservableProperty] public partial bool CanLog { get; set; }
    [ObservableProperty] public partial bool CanUndo { get; set; }
    [ObservableProperty] public partial bool IsConfirmingUndo { get; set; }

    /// <summary>The check-in popup while it's open.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCheckingIn))]
    public partial CheckInViewModel? CheckIn { get; set; }

    public bool IsCheckingIn => CheckIn is not null;

    /// <summary>What undoing takes away, e.g. "−5 Workout", "−50 Week complete", "Streak 13 → 12", and what stays: "Sets kept".</summary>
    [ObservableProperty] public partial IReadOnlyList<PopupTag> UndoTags { get; set; } = [];

    /// <summary>What the last undo took away, e.g. "−5 Workout · −50 Week complete".</summary>
    [ObservableProperty] public partial string? PointsLostNotice { get; set; }
    [ObservableProperty] public partial string StreakText { get; set; } = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowStreakNote))]
    public partial string StreakNote { get; set; } = "";

    /// <summary>The line under the streak (0.28.0): hidden while a live workout or a cardio session is open, where "log a
    /// workout to keep your streak" makes no sense, and while the missed-day card shows, which says it.
    /// The streak count stays; the line is back when the session ends.</summary>
    public bool ShowStreakNote => !string.IsNullOrEmpty(StreakNote) && !IsLive && !IsCardio && !HasMissedDay;

    /// <summary>Something is owed today (a workout, or a choice about a missed one): the note shows as a lime strip.</summary>
    [ObservableProperty] public partial bool StreakNoteIsUrgent { get; set; }

    /// <summary>The missed-day card, while yesterday's missed workout needs a choice. Check-in waits for it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMissedDay), nameof(ShowStartCardio), nameof(ShowGauge), nameof(ShowStreakNote))]
    public partial MissedDayViewModel? MissedDay { get; set; }

    public bool HasMissedDay => MissedDay is not null;

    /// <summary>"Your streak ended on Tuesday, 6 Oct." Shown once, on the first refresh after the streak broke.</summary>
    [ObservableProperty] public partial string? StreakEndedNotice { get; set; }
    [ObservableProperty] public partial string CaloriesTitle { get; set; } = "";
    [ObservableProperty] public partial string CaloriesHint { get; set; } = "";
    [ObservableProperty] public partial string? GoalReviewHint { get; set; }

    // ===== Get set up (design: FirstTime board); shown until all four steps are done =====
    [ObservableProperty] public partial IReadOnlyList<SetupStepViewModel> SetupSteps { get; set; } = [];
    [ObservableProperty] public partial bool ShowSetup { get; set; }
    [ObservableProperty] public partial string SetupDoneText { get; set; } = "";
    [ObservableProperty] public partial double SetupProgress { get; set; }
    [ObservableProperty] public partial string CaloriesInput { get; set; } = "";
    [ObservableProperty] public partial string LogCaloriesLabel { get; set; } = "Log";
    [ObservableProperty] public partial string? CaloriesError { get; set; }
    [ObservableProperty] public partial string? Error { get; set; }

    [ObservableProperty] public partial string LevelTitle { get; set; } = "";
    [ObservableProperty] public partial string PointsText { get; set; } = "";
    [ObservableProperty] public partial double LevelProgress { get; set; }
    [ObservableProperty] public partial string? PointsNotice { get; set; }

    /// <summary>Set each time points were just earned (0.28.0): the level card plays the fill, and the burn on a level-up.
    /// A new object each time, so the view sees every change. Null until then.</summary>
    [ObservableProperty] public partial PointsGainInfo? PointsGain { get; set; }
    private PointsSync? _pendingPoints;   // earned at the end of a workout, shown after the cardio question
    private int _shownTotal;       // the points total the level card shows
    private bool _levelShown;   // the card has shown a level before: the first sync only fills it in

    // ===== Gym (optional, after check-in; never affects points or the streak) =====
    [ObservableProperty, NotifyPropertyChangedFor(nameof(GymPromptOnScreen))]
    public partial bool ShowGymPrompt { get; set; }

    /// <summary>0.27.1: the toasts wait while "Continue with a cardio session?" covers Home, so they don't sit over it.</summary>
    public bool GymPromptOnScreen => ShowGymPrompt && !IsCardioPromptOpen && !IsCardio && !GainHold && !BadgesFirst;
    public bool ShareQuestionOnScreen => ShowShareQuestion && !IsCardioPromptOpen && !IsCardio && !GainHold && !BadgesFirst;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(LogGymLabel))] public partial bool HasLastGym { get; set; }

    /// <summary>The gym prompt's button: without a last gym it opens the picker, and says so.</summary>
    public string LogGymLabel => HasLastGym ? "Log gym" : "Pick a gym";
    [ObservableProperty] public partial string LastGymLabel { get; set; } = "";
    [ObservableProperty] public partial bool ShowGymLink { get; set; }
    [ObservableProperty] public partial string GymLinkText { get; set; } = "";
    [ObservableProperty] public partial string? GymNotice { get; set; }
    [ObservableProperty] public partial string? TodayGymName { get; set; }
    [ObservableProperty] public partial bool ShowAddGym { get; set; }
    [ObservableProperty] public partial bool DontAskForGym { get; set; }

    /// <summary>No gym of your own yet: the prompt offers to make today's gym yours (checked the first time).</summary>
    [ObservableProperty] public partial bool ShowMakeMyGym { get; set; }
    [ObservableProperty] public partial bool MakeMyGym { get; set; } = true;

    /// <summary>Asked once, after the first check-in with a gym: share check-ins with friends?</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShareQuestionOnScreen))]
    public partial bool ShowShareQuestion { get; set; }
    private bool? _shareGymCheckIns;

    // ===== Friends card =====
    [ObservableProperty] public partial string FriendsTitle { get; set; } = "Add friends";
    [ObservableProperty] public partial bool HasFriends { get; set; }
    [ObservableProperty] public partial IReadOnlyList<BoardRowViewModel> Board { get; set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsThisWeek))]
    public partial bool IsAllTime { get; set; }

    public bool IsThisWeek => !IsAllTime;

    /// <summary>Rows shown on the dashboard; the full board is one click away.</summary>
    private const int BoardRows = 3;

    /// <summary>The top 3 (0.29 declutter S5), plus your own row under them when you rank lower.</summary>
    public static IEnumerable<LeaderboardRow> TopRows(IReadOnlyList<LeaderboardRow> rows)
    {
        var top = rows.Take(BoardRows).ToList();
        if (!top.Any(r => r.IsYou) && rows.FirstOrDefault(r => r.IsYou) is { } you) top.Add(you);
        return top;
    }

    private GymChoice? _lastGym;
    private TodayInfo? _today;
    private StreakResult? _streak;
    private DateOnly? _makeUpFor;

    // ===== Vacation (0.19.0) =====

    /// <summary>Where vacation mode stands, I'm back and its question; in 19c also the away prompt.</summary>
    public VacationCardViewModel Vacation { get; }

    /// <summary>Today is a vacation day: the streak card says so (FROZEN, back on ...).</summary>
    [ObservableProperty] public partial bool IsOnVacation { get; set; }

    /// <summary>"I'm back" under the streak card: a vacation in progress or starting tomorrow, no live workout.</summary>
    [ObservableProperty] public partial bool ShowImBack { get; set; }

    /// <summary>"Welcome back!", "Vacation ended…" or "Vacation cancelled.", until dismissed.</summary>
    [ObservableProperty] public partial string? VacationNote { get; set; }

    [RelayCommand] private void DismissVacationNote() => VacationNote = null;

    /// <summary>On vacation, on phones: "Show me gyms near me" leads the streak card (19d, approved on the canvas).</summary>
    [ObservableProperty] public partial bool ShowNearbyGyms { get; set; }

    [RelayCommand] private void ShowGymsNearMe() => _shell().ShowGyms(nearMe: true);

    /// <summary>The home city, while Home asks "Away from …? On vacation?" (19c).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowAwayPrompt), nameof(AwayTitle))]
    public partial string? AwayCity { get; set; }

    public bool ShowAwayPrompt => AwayCity is not null && Live is null && !Vacation.HasVacation;
    public string AwayTitle => $"Away from {AwayCity}?";

    /// <summary>A missed day must be settled first: the card says so and offers only Not now.</summary>
    public bool IsAwayBlocked => Vacation.RefusalText is not null;

    /// <summary>Looks for a trip when it's due (at most every 6 hours, phones only) and shows the prompt.</summary>
    private async Task CheckAwayAsync()
    {
        if (_session.CurrentUser is not { } user) return;
        try
        {
            var city = await _away.CheckAsync(user.Id);
            if (city is not null) await Vacation.LoadAsync();   // whether it can start, or a missed day comes first
            ApplyAway(city);
        }
        catch (Exception) { /* no prompt this time */ }
    }

    private void ApplyAway(string? city)
    {
        AwayCity = city;
        OnPropertyChanged(nameof(IsAwayBlocked));
        OnPropertyChanged(nameof(ShowAwayPrompt));
    }

    [RelayCommand] private Task AwayYesAsync() => Vacation.PlanCommand.ExecuteAsync(null);

    [RelayCommand]
    private async Task AwayNoAsync()
    {
        if (_session.CurrentUser is not { } user) return;
        ApplyAway(null);
        await _away.DismissAsync(user.Id);
    }

    [RelayCommand]
    private void AwayNotNow()
    {
        if (_session.CurrentUser is { } user) _away.Clear(user.Id);
        ApplyAway(null);
    }

    private async Task VacationChangedAsync()
    {
        if (_session.CurrentUser is { } u && Vacation.HasVacation) { _away.Clear(u.Id); ApplyAway(null); }
        VacationNote = Vacation.LastChange;
        await RefreshAsync();
        RefreshAppBarStreak();
    }

    private async Task RefreshAsync()
    {
        if (_session.CurrentUser is not { } user) return;
        try
        {
            await Vacation.LoadAsync();
            ApplyAway(_away.Pending(user.Id));
            if (await _vacations.TakeWelcomeBackAsync(user.Id)) VacationNote = "Welcome back! Your streak counts again from today.";
            var cached = user.CurrentStreak;   // before the recalculation, to notice a streak that broke overnight
            var today = await _workouts.GetTodayAsync(user.Id);
            var streak = await _streaks.RecalculateAsync(user.Id);
            var points = await _points.SyncAsync(user.Id);   // catches a week that ended while the app was closed
            await RefreshMissedDayAsync(user.Id);
            _makeUpFor = await _streaks.MakeUpDayAsync(user.Id, today.Date);
            var live = HasLiveWorkout ? await _liveWorkouts.GetOpenAsync(user.Id) : null;
            // The same session (a refresh from the watcher, often while a set is saving): the card is updated in place,
            // so what's typed, the drop link and a drop being logged stay (0.28.0)
            if (live is not null && Live is { } same && same.Info.Id == live.Id) same.Refresh(live);
            else Live = live is null ? null : Card(user.Id, live);
            var cardio = HasLiveWorkout && live is null ? await _cardio.GetOpenAsync(user.Id) : null;
            Cardio = cardio is null ? null : CardioCard(user.Id, cardio);
            CardioNotificationActions.Drain();   // a button tapped while the app was closed
            // Logged silently at half: the streak card shows the streak without today's log until the workout ends
            Apply(today, live is { Logged: true } ? await _streaks.GetAsync(user.Id, today.Date, beforeTodaysLog: true) : streak);
            await RefreshStreakEndedAsync(user.Id, cached, streak);
            await RefreshDashboardAsync(user.Id);
            ApplyPoints(points);
            await RefreshGymAsync(user.Id);
            await RefreshCaloriesAsync(user.Id);
            await RefreshSetupAsync(user.Id);
            await RefreshStartAsync(user.Id);
            await RefreshStopNoteAsync(user.Id);
            ShowReturnIfPending();
        }
        catch (Exception)
        {
            Error = "Could not load today's workout.";
        }
        await RefreshFriendsAsync(user.Id);
        await CheckAwayAsync();
    }

    /// <summary>The one-time note about a session that stopped by itself.</summary>
    private async Task RefreshStopNoteAsync(int userId)
    {
        if (!HasLiveWorkout || await _liveWorkouts.GetStopNoteAsync(userId) is not { } note) return;
        _stopNote = note;
        ShowStopNote();
        await _liveWorkouts.MarkStopNoteSeenAsync(userId, note.Id);
    }

    private void ShowStopNote()
    {
        if (_stopNote is not { } note) { StopNoteTitle = StopNoteText = null; return; }
        var lead = note.AtMidnight ? "Stopped at midnight" : "Stopped after 4 hours";
        var done = $"{note.Filled} of {note.Total} exercise{(note.Total == 1 ? "" : "s")}";
        IsStopNoteBad = !note.Counted;
        StopNoteTitle = note.Counted ? $"{lead} · +{note.WorkoutPoints} pts" : $"{lead} · didn't count";
        StopNoteText = note.Counted ? done
            : $"{done}, {CheckInRule.RequiredFor(note.Total)} needed."
              + (MissedDayRules.RiskText(_risk) is { } risk ? $" {risk}" : "");
    }

    /// <summary>Works out again what the streak needs, for the notes and an open workout's End. The workout is judged on
    /// the day it started, the notes on today. A failure says nothing rather than something untrue.</summary>
    private async Task RefreshRiskAsync(int userId)
    {
        if (!HasLiveWorkout) return;
        try
        {
            _risk = await _missedDays.RiskAsync(userId, AppClock.Today);
            if (Live is { } live) live.StreakAtRisk = await _missedDays.RiskAsync(userId, live.Info.Date) != StreakRisk.None;
        }
        catch (Exception)
        {
            _risk = StreakRisk.None;
            if (Live is { } live) live.StreakAtRisk = false;
        }
        OnPropertyChanged(nameof(EndedNoteText));
        if (_stopNote is not null) ShowStopNote();
    }

    /// <summary>The return popup, when the watcher says the user was away 12 minutes or more.</summary>
    private void ShowReturnIfPending()
    {
        if (!_watcher.ReturnPending) return;
        if (Live is null) { _watcher.ClearReturn(); return; }
        IsReturnOpen = true;
    }

    [RelayCommand]
    private async Task ContinueWorkoutAsync()
    {
        IsReturnOpen = false;
        try { await _watcher.ContinueAsync(); }
        catch (Exception) { /* the clock restarts with the next set anyway */ }
    }

    /// <summary>Finish now, or End workout below half: with half or more, the Finish sheet (cardio, then the result); below
    /// half the session ends without logging, as the button said.</summary>
    [RelayCommand]
    private async Task FinishEarlyAsync()
    {
        IsReturnOpen = false;
        _watcher.ClearReturn();
        if (Live is not { } card) return;
        if (card.Info.Status.CanLog) card.OpenFinishCommand.Execute(null);
        else await card.EndCommand.ExecuteAsync(null);
    }

    private LiveWorkoutCardViewModel Card(int userId, LiveWorkoutInfo info)
    {
        var card = new LiveWorkoutCardViewModel(_liveWorkouts, _sets, _location, userId, info, changed =>
        {
            UpdateHero();
            _watcher.ShowActivity(changed);   // each set moves the island's percent
        }, LiveEndedAsync, () => _shell().ShowGyms(addGym: true), (id, name) => _ = OpenSwapAsync(userId, id, name),
            () => _ = OpenAddAsync(userId),
            _hasTips ? (info, reps) => _shell().OpenHowTo(info.ExerciseId, info.IsBuiltIn, info.Name, reps) : null);
        card.ExerciseCompleting += (_, _) => { if (RingChanged is not null) _holdSweep = true; };   // the view releases it
        card.SetLogged += (_, _) => { if (_holdSweep) RingChanged?.Invoke(this, EventArgs.Empty); };   // only an exercise completing moves the ring
        return card;
    }

    /// <summary>An exercise was just completed (0.28.0, backlog 2j): the view scrolls to the top, then releases the fill.</summary>
    public event EventHandler? RingChanged;

    /// <summary>An exercise was just completed (0.28.0): the ring keeps its old fill until the view has scrolled to the
    /// top and calls <see cref="ReleaseFill"/>, so the fill plays where it can be seen.</summary>
    private bool _holdSweep;
    public bool HoldingFill => _holdSweep;

    /// <summary>The page is at the top: the ring fills to its new value. When the arc wasn't showing yet (the first exercise
    /// of the workout), it is shown empty first and <see cref="FillPending"/> is true: the view calls
    /// <see cref="ApplyFill"/> a moment later, so there is a sweep to animate instead of the arc just appearing.</summary>
    public void ReleaseFill()
    {
        if (!_holdSweep) return;
        _holdSweep = false;
        var fire = _holdFire;
        _holdFire = false;
        UpdateHero();
        if (fire) _fireReleased?.TrySetResult();
    }

    private bool _stageFill;
    public bool FillPending => _stageFill;

    public void ApplyFill()
    {
        if (!_stageFill) return;
        _stageFill = false;
        UpdateHero();
    }

    /// <summary>The phone's reduce-motion setting: no scroll animation, the ring just updates.</summary>
    public bool ReduceMotion => _reduceMotion();
    private readonly Func<bool> _reduceMotion;

    /// <summary>Add to today (0.28.0, backlog 2e): the rest day's picker, several at a time; the picks join the end of
    /// the live workout.</summary>
    private async Task OpenAddAsync(int userId)
    {
        try
        {
            var choices = await _workouts.GetPickerChoicesAsync(userId);
            if (Live is not { } card) return;
            var inWorkout = card.Info.Exercises.Select(e => e.ExerciseId).ToHashSet();
            // 0.29.0: the picks go through the set-up pop-up first; closing it leaves the picker as it was
            Picker = RestDayPickerViewModel.ForAdd(choices, inWorkout, picks =>
                OpenSetupSheet(userId, choices, picks, async setup =>
                {
                    Picker = null;
                    if (Live is { } live) await live.AddExercisesAsync(picks, setup);
                }), () => Picker = null);
        }
        catch (Exception)
        {
            Error = "Could not open the exercises.";
        }
    }

    /// <summary>0.29.0: the set-up pop-up over the picker, for a rest day's workout and Add to today. Closing it leaves
    /// the picker as it was; <paramref name="done"/> runs after the last step.</summary>
    private Task OpenSetupSheet(int userId, IReadOnlyList<PickableExercise> choices, IReadOnlyList<int> picks,
        Func<IReadOnlyList<LiveSetupChoice>, Task> done, bool startsWorkout = false)
    {
        var targets = picks.Select(id => choices.First(c => c.ExerciseId == id))
            .Select(c => new LiveSetupTarget(c.ExerciseId, c.Name, c.Group != "Custom")).ToList();
        _shell().OpenSheet(new LiveSetupSheetViewModel(_liveWorkouts, _sets, userId, targets, null, null, async setup =>
        {
            _shell().ClosePopup();
            await done(setup);
        }, _shell().ClosePopup, startsWorkout));
        return Task.CompletedTask;
    }

    /// <summary>Quick swap (0.28.0, backlog 2d): the rest day's picker, one pick at a time, opened on the swapped
    /// exercise's muscle group; the pick replaces it on the card for today.</summary>
    private async Task OpenSwapAsync(int userId, int exerciseId, string name)
    {
        try
        {
            var choices = await _workouts.GetPickerChoicesAsync(userId);
            if (Live is not { } card) return;
            var inWorkout = card.Info.Exercises.Select(e => e.ExerciseId).ToHashSet();
            Picker = RestDayPickerViewModel.ForSwap(choices, name, choices.FirstOrDefault(c => c.ExerciseId == exerciseId)?.Group,
                inWorkout, pick =>
                {
                    var c = choices.First(x => x.ExerciseId == pick);
                    _shell().OpenSheet(new LiveSetupSheetViewModel(_liveWorkouts, _sets, userId,
                        [new LiveSetupTarget(c.ExerciseId, c.Name, c.Group != "Custom")], exerciseId, name, async setup =>
                    {
                        _shell().ClosePopup();
                        Picker = null;
                        if (Live is { } live) await live.SwapToAsync(exerciseId, pick, setup.Count == 1 ? (setup[0].WarmupSets, setup[0].WorkingSets) : null);
                    }, _shell().ClosePopup));
                    return Task.CompletedTask;
                }, () => Picker = null);
        }
        catch (Exception)
        {
            Error = "Could not open the exercises.";
        }
    }

    /// <summary>Phones: whether Start workout can start, and the result line after a workout. The same messages and
    /// buttons as the check-in when there's nothing to start.</summary>
    private async Task RefreshStartAsync(int userId)
    {
        if (!HasLiveWorkout || _today is not { } today) return;
        var c = await _workouts.GetCheckInAsync(userId);
        ShowPickSplit = !c.HasSplit;
        // A rest day needs nothing built: its workout is picked exercise by exercise
        ShowBuildWorkout = c.HasSplit && c.PlannedDay is not null && c.Exercises.Count == 0;
        CanStart = c.HasSplit && !ShowBuildWorkout && !HasMissedDay && !today.Logged;
        StartLabel = c.HasSplit && c.PlannedDay is null ? "Start workout anyway" : "Start workout";

        ResultText = null;
        if (today.Logged && !IsLive)
        {
            var lines = (await _points.GetAsync(userId))?.History
                .Where(l => l.Date == today.Date && l.Reason is PointsReason.Workout or PointsReason.Cardio).ToList() ?? [];
            var earned = lines.Sum(l => l.Amount);
            var record = new WorkoutRecord(today.Date, today.FilledExercises, today.TotalExercises, today.Verified);
            ResultText = today.Verified == false ? $"+{earned} pts · not verified"
                : PointsCalculator.IsComplete(record) || today is not { FilledExercises: { } f, TotalExercises: { } t }
                    ? $"+{earned} pts · full points"
                    : $"+{earned} pts · half points, {f} of {t} exercises";
        }
    }

    /// <summary>Start workout: today's planned day; on a rest day the user picks the exercises first.</summary>
    [RelayCommand]
    private Task StartWorkoutAsync() => StartAsync(null);

    /// <summary>A live workout just started (0.28.0): the view scrolls Home to the top, where its arc and card begin,
    /// instead of leaving the page wherever the Start button was.</summary>
    public event EventHandler? LiveStarted;

    private async Task StartAsync(IReadOnlyList<int>? exerciseIds, IReadOnlyList<LiveSetupChoice>? setup = null)
    {
        if (_session.CurrentUser is not { } user) return;
        try
        {
            Error = null;
            var r = await _liveWorkouts.StartAsync(user.Id, exerciseIds: exerciseIds, choices: setup);
            if (r.NeedsDay)
            {
                var choices = await _workouts.GetPickerChoicesAsync(user.Id);
                // 0.29.0: the picks go through the set-up pop-up before the workout starts
                Picker = new RestDayPickerViewModel(choices,
                    picks => OpenSetupSheet(user.Id, choices, picks, setup => StartAsync(picks, setup), startsWorkout: true),
                    () => Picker = null);
                return;
            }
            if (!r.Success || r.Workout is null)
            {
                if (Picker is not null) Picker.Error = r.Error; else Error = r.Error;
                return;
            }
            Picker = null;
            ShowEndedNote = false;
            _stopNote = null;
            ShowStopNote();
            PointsNotice = null;
            PointsLostNotice = null;
            // The first Start asks to notify, for "Continue your workout?" (18b), then for location (18c), before the
            // card reads it. Refused: no nudge, and the workout runs unverified ("Location is off")
            if (await _liveWorkouts.FirstStartAsync(user.Id))
            {
                if (_notifications.IsSupported) await _notifications.RequestPermissionAsync();
                if (_location.IsSupported && !_location.HasPermission && (!_location.NeedsNoteBeforePrompt || await AskLocationNoteAsync()))
                    await _location.RequestPermissionAsync();
            }
            Live = Card(user.Id, r.Workout);
            UpdateHero();
            LiveStarted?.Invoke(this, EventArgs.Empty);
            await RefreshRiskAsync(user.Id);
        }
        catch (Exception)
        {
            Error = "Could not start the workout.";
        }
    }


    // ===== Android's location prompt has no word from the app, so a note comes first (18c) =====
    [ObservableProperty] public partial bool IsLocationNoteOpen { get; set; }
    /// <summary>Why to say yes: "Verified workouts earn 5 pts, others 2".</summary>
    public static string LocationNotePointsText { get; } =
        $"Verified workouts earn {PointsCalculator.WorkoutPoints} pts, others {PointsCalculator.ReducedWorkoutPoints}";
    private TaskCompletionSource<bool>? _locationNote;

    /// <summary>Shows the note; true for Continue (then the system asks), false for Not now.</summary>
    private Task<bool> AskLocationNoteAsync()
    {
        _locationNote?.TrySetResult(false);
        _locationNote = new TaskCompletionSource<bool>();
        IsLocationNoteOpen = true;
        return _locationNote.Task;
    }

    [RelayCommand] private void LocationNoteContinue() => AnswerLocationNote(true);
    [RelayCommand] private void LocationNoteNotNow() => AnswerLocationNote(false);

    private void AnswerLocationNote(bool allow)
    {
        IsLocationNoteOpen = false;
        _locationNote?.TrySetResult(allow);
    }

    /// <summary>Finish or End: the card goes, and Home shows the result (the first place it appears) or, ended below
    /// half, the note that nothing was logged.</summary>
    private async Task LiveEndedAsync(LiveEndResult result)
    {
        // "Start cardio" from inside the workout (0.28.0): finish first, then the timer starts without the prompt
        var startCardio = Live?.StartCardioWhenEnded == true && result.Log is not null && result.Success;
        if (startCardio)
        {
            HoldBadgeNews(true);   // until the cardio is open, which holds them itself
            Live = null;
            _holdFire = true;       // the arc and the points wait for the cardio to end (0.29.0)
            _deferPoints = true;
            if (_session.CurrentUser is not null)
            {
                if (result.Log is { } l) await CheckedInAsync(l);
                await StartCardioAsync();
            }
            HoldBadgeNews(false);
            if (!IsCardio)
            {
                // The cardio could not start: play what the workout earned now
                _deferPoints = false;
                var waiting = _pendingPoints;
                _pendingPoints = null;
                _ = BadgesThenPointsAsync(waiting);
            }
            return;
        }
        if (result.Log is not null && result.Success)
        {
            // "Continue with a cardio session?" goes up before the card goes (0.27.1), so Home doesn't flash between
            CardioPromptError = null;
            _holdFire = true;   // the arc catches fire when Home is seen again, with the points (0.29.0)
            IsCardioPromptOpen = true;
        }
        Live = null;
        if (_session.CurrentUser is not { } user) return;
        if (result.Log is { } log)
        {
            await CheckedInAsync(log);
            await RefreshStartAsync(user.Id);
            // Badges earned during the workout wait for the cardio question: they show when it is skipped or the cardio ends
            if (!IsCardioPromptOpen) await _shell().PresentBadgeNewsAfterSessionAsync();
            return;
        }
        await RefreshRiskAsync(user.Id);
        ShowEndedNote = result.Outcome == LiveOutcome.NotCounted;
        await RefreshAsync();
        await _shell().PresentBadgeNewsAfterSessionAsync();
    }

    /// <summary>Today's workout, this week's row and recent PRs. They change with a check-in, an undo or a missed-day
    /// choice, so those refresh them too. A failure only empties the cards.</summary>
    private async Task RefreshDashboardAsync(int userId)
    {
        await RefreshRiskAsync(userId);   // first, and with its own catch: a card that fails must not hide "Streak at risk"
        try
        {
            var today = AppClock.Today;
            var units = (await _profiles.GetAsync(userId, today))?.Profile.Units ?? UnitSystem.Metric;
            TodayWorkout.Apply(await _workouts.GetTodayWorkoutAsync(userId, today), units);

            var chips = await _streaks.GetWeekAsync(userId, today);
            var names = new Dictionary<DateOnly, string>();
            foreach (var c in chips)
            {
                if (c.Kind == WeekChipKind.Rest) { names[c.Date] = "Rest"; continue; }
                var day = await _workouts.GetTodayAsync(userId, c.Date);
                if (day.HasSplit) names[c.Date] = day.IsTraining ? day.Title : "Rest";
            }
            Week.Apply(chips, names);
            if (HasRecap) await RefreshRecapAsync(userId, today);

            RecentPrs.Apply(await _sets.GetRecentPrsAsync(userId), units, _platform.CanShareImage ? pr => SharePrAsync(pr, units) : null);
            ShowSetsHint = HasCheckIn && _today is { Logged: false } && !HasMissedDay && await _sets.HasSetsTodayAsync(userId, today);
            GymsThisMonth = (await _gymSummary.GetMonthAsync(userId, today.Year, today.Month)).DistinctGyms
                .ToString(CultureInfo.InvariantCulture);
            UpdateHero();
        }
        catch (Exception)
        {
            Error = "Could not load your dashboard.";
        }
    }

    private async Task RefreshMissedDayAsync(int userId)
    {
        var prompt = await _missedDays.GetPromptAsync(userId);
        MissedDay = prompt is null ? null : new MissedDayViewModel(_missedDays, userId, prompt, ChoseAsync);
    }

    private async Task RefreshStreakEndedAsync(int userId, int cached, StreakResult streak)
    {
        StreakEndedNotice = null;
        if (cached == 0 || streak.Status != StreakStatus.Broken) return;
        var today = AppClock.Today;
        if (await _streaks.LastBreakAsync(userId, today) is { } missed)
            StreakEndedNotice = $"Your streak ended on {missed.ToString("dddd, d MMM", CultureInfo.InvariantCulture)}.";
    }

    /// <summary>After a missed-day choice: the card goes away and today's workout and the streak update.</summary>
    private async Task ChoseAsync(MissedDayResult result)
    {
        try
        {
            if (_session.CurrentUser is not { } user) return;
            MissedDay = null;
            Error = null;
            _makeUpFor = await _streaks.MakeUpDayAsync(user.Id, AppClock.Today);
            Apply(await _workouts.GetTodayAsync(user.Id), result.Streak!);
            ApplyPoints(result.Points);
            RefreshAppBarStreak();
            await RefreshDashboardAsync(user.Id);
            await RefreshFriendsAsync(user.Id);

        }
        catch (Exception)
        {
            Error = "Saved, but Home couldn't refresh. Reopen it.";
        }
    }

    /// <summary>"#2 of 5 this week" and the sidebar's inbox badge. Runs after the user's own sync, so their
    /// weekly points are already current. A failure only hides the card's details.</summary>
    private async Task RefreshFriendsAsync(int userId)
    {
        try
        {
            await _inbox.RefreshUnreadAsync(userId);

            var board = await _leaderboard.GetAsync(userId, IsAllTime ? LeaderboardPeriod.AllTime : LeaderboardPeriod.ThisWeek);
            HasFriends = board is { IsAlone: false };
            // 0.29 declutter H10: no "#3 of 3 this week" under the rows (your row is already highlighted)
            FriendsTitle = board is { IsAlone: false } ? ""
                : board is { IsStale: true } ? "Friends will show when you're back online."
                : "Add friends to compete.";
            FriendsStale = board is { IsStale: true, FetchedAt: not null } ? StaleText.For(board) : null;
            Board = board is { IsAlone: false } ? TopRows(board.Rows).Select(r => new BoardRowViewModel(r)).ToList() : [];
        }
        catch (Exception)
        {
            HasFriends = false;
            FriendsStale = null;
            FriendsTitle = "Could not load your friends.";
            Board = [];
        }
    }

    [RelayCommand]
    private async Task ShowBoardWeekAsync()
    {
        IsAllTime = false;
        if (_session.CurrentUser is { } user) await RefreshFriendsAsync(user.Id);
    }

    [RelayCommand]
    private async Task ShowBoardAllTimeAsync()
    {
        IsAllTime = true;
        if (_session.CurrentUser is { } user) await RefreshFriendsAsync(user.Id);
    }

    /// <summary>The four first-time steps: a split, exercises for every day of it (the split and today's exercises
    /// unlock check-in), body data and then a calorie goal, and a home city. Each one reads what the user already has,
    /// so the card fills itself in as they go.</summary>
    private async Task RefreshSetupAsync(int userId)
    {
        var checkIn = await _workouts.GetCheckInAsync(userId);
        var menu = checkIn.HasSplit ? await _menu.GetAsync(userId) : null;
        var calories = await _calories.GetAsync(userId);
        var profile = await _profiles.GetAsync(userId);
        var city = await _profiles.GetHomeCityAsync(userId);

        var splitResult = menu is null ? null
            : checkIn.PlannedDay is { } planned ? $"{menu.SplitName} · today: {planned.Name}" : $"{menu.SplitName} · rest today";
        var exercises = SetupPlan.Exercises(menu);
        var (body, opensPage) = SetupPlan.Calories(calories?.Goal, profile);

        var steps = new List<SetupStepViewModel>
        {
            new(1, "Pick your split",
                "PPL and Upper / Lower are good starts.",
                "Choose a split", splitResult, isLocked: false, () => _shell().ShowSplits()),
            new(2, exercises.Title, exercises.Text, exercises.Cta, exercises.Result,
                isLocked: !checkIn.HasSplit, () => _shell().ShowWorkouts()),
            new(3, body.Title, body.Text, body.Cta, body.Result, isLocked: false,
                opensPage is { } page ? () => _shell().ShowProfile(page) : () => _shell().ShowCalories()),
            new(4, "Choose your home city",
                "Shows gyms near you.",
                "Choose city", city?.Name, isLocked: false, () => _shell().ShowGyms(chooseCity: true)),
        };
        if (steps.FirstOrDefault(x => x.IsTodo) is { } next) next.IsNext = true;

        var done = steps.Count(x => x.IsDone);
        SetupSteps = steps;
        SetupDoneText = $"{done} / {steps.Count} done";
        SetupProgress = done / (double)steps.Count;
        ShowSetup = done < steps.Count;
    }

    private async Task RefreshCaloriesAsync(int userId)
    {
        var o = await _calories.GetAsync(userId);
        if (o is null) return;
        var g = o.Goal;

        var t = o.Today;
        var goal = t?.Goal ?? g.Goal;   // a logged day keeps the goal it was logged against
        CalorieGoalType = goal is null ? null : CalorieGoals.DisplayName(t?.GoalType ?? g.GoalType);

        IsCaloriesLogged = t is not null;
        CaloriesHit = t is { Hit: true };
        CaloriesCenter = t is null ? "—" : CalorieGoals.K(t.Consumed);
        CaloriesCenterSub = t is null ? "not logged" : "kcal eaten";
        CaloriesSweep = t is not null && goal is > 0 ? 360 * Math.Min(1, (double)t.Consumed / goal.Value) : 0;
        CaloriesTitle = t is null ? "Not logged yet" : CaloriesHit ? "On target" : "Logged";

        if (goal is { } gk)
        {
            var (lo, hi) = CalorieGoals.TargetRange(gk);
            CaloriesHint = $"Goal {CalorieGoals.K(gk)} kcal · on target between {CalorieGoals.K(lo)}–{CalorieGoals.K(hi)}";
            CaloriesTip = $"Log once, at the end of the day. Hitting the target gives +{PointsCalculator.CalorieTargetPoints} pts.";
            CaloriesResult = t is null ? ""
                : CaloriesHit ? $"On target · +{PointsCalculator.CalorieTargetPoints} pts"
                : t.Consumed < lo ? "Under the target range"
                : "Over the target range";
        }
        else
        {
            CaloriesHint = "No calorie goal yet. Set one on your profile.";
            CaloriesTip = null;
            CaloriesResult = t is null ? "" : $"{CalorieGoals.K(t.Consumed)} kcal logged";
        }
        GoalReviewHint = g.SuggestionChanged ? "Your suggested goal changed. Review it on your profile." : null;
        LogCaloriesLabel = t is null ? "Log" : "Update";

        TodayCard.Apply(o);
        CaloriesRowText = CaloriesRowLine(t?.Consumed ?? 0, goal);
        if (HasFoodLog)
        {
            var (protein, carbs, fat) = g.MacroTargets();   // 0.29.0: worked out from the calorie goal without macro goals
            TodayCard.ApplyFood(await _food.GetDayMacrosAsync(userId, AppClock.Today), protein, carbs, fat);
        }
    }

    /// <summary>Phones: Manage food opens the sheet for the meal that fits the time of day, at today's list when something is
    /// logged; the card reloads after each change.</summary>
    [RelayCommand]
    private void AddFood() => _shell().OpenAddFood(null, async result =>
    {
        if (_session.CurrentUser is not { } user) return;
        await RefreshCaloriesAsync(user.Id);
    }, scrollToLogged: TodayCard.HasItems);

    [RelayCommand]
    private async Task LogCaloriesAsync()
    {
        try
        {
            if (_session.CurrentUser is not { } user) return;
            CaloriesError = null;
            if (!NumberParsing.TryParseWhole(CaloriesInput, out var kcal))
            {
                CaloriesError = "Enter what you ate today as a whole number of kcal, e.g. 2100.";
                return;
            }

            var r = await _calories.LogTodayAsync(user.Id, kcal);
            if (!r.Success) { CaloriesError = r.Error; return; }

            CaloriesInput = "";
            IsEditingCalories = false;
            ApplyPoints(r.Points);
            await RefreshCaloriesAsync(user.Id);

        }
        catch (Exception)
        {
            CaloriesError = "Could not save your calories.";
        }
    }

    [RelayCommand]
    private void EditCalories()
    {
        CaloriesError = null;
        CaloriesInput = CaloriesCenter.Replace(",", "");
        IsEditingCalories = true;
    }

    [RelayCommand]
    private void CancelEditCalories()
    {
        CaloriesError = null;
        CaloriesInput = "";
        IsEditingCalories = false;
    }

    private void Apply(TodayInfo today, StreakResult streak)
    {
        _today = today;
        _streak = streak;
        TodayTitle = !today.HasSplit ? "No split selected" : today.Title;
        TodayHint = !today.HasSplit ? "Pick a split to get a weekly schedule."
                  : today.Logged ? "Workout logged ✓"
                  : HasMissedDay ? WorkoutService.NeedsChoiceError
                  : today.IsTraining ? "Workout still needed today."
                  : "Rest day. You can still log an extra workout.";
        LogLabel = today.Logged ? "Logged ✓" : today is { HasSplit: true, IsTraining: false } ? "Log extra workout" : "I went today";
        CanLog = !today.Logged && !HasMissedDay;
        CanUndo = today.Logged && !IsLive && !IsCardio;   // today only: after midnight yesterday's log is read-only
        if (!today.Logged) IsConfirmingUndo = false;

        StreakText = $"{streak.Current} day streak · best {streak.Longest}";
        StreakNote = streak.Status switch
        {
            StreakStatus.NotStarted => "Log your first workout to start a streak.",
            StreakStatus.Active when streak.VacationUntil is { } back =>
                $"On vacation until {back.ToString("ddd d MMM", CultureInfo.InvariantCulture)}: your streak is frozen.",
            StreakStatus.Active when streak.Stale => "On ice for your rest day. A gym workout adds a day.",
            StreakStatus.Active => "",   // 0.29 declutter H3: the number already says it
            StreakStatus.PendingToday => "Log today's workout to keep your streak.",
            StreakStatus.NeedsChoice => "You missed yesterday. Choose what to do to keep your streak.",
            StreakStatus.AtRisk => today.HasSplit ? $"Do {today.Title} today to keep your streak."
                                                  : "Work out today to keep your streak.",
            StreakStatus.Shifted => "One day behind: train tomorrow to keep your streak.",
            StreakStatus.Broken => "Streak broken. Log today's workout to start a new one.",
            _ => ""
        };

        StreakNoteIsUrgent = streak.Status is StreakStatus.PendingToday or StreakStatus.NeedsChoice or StreakStatus.AtRisk;
        StreakCurrent = streak.Current;
        StreakDaysWord = streak.Current == 1 ? "day" : "days";
        BestStreakText = streak.Longest == 1 ? "1 day" : $"{streak.Longest} days";
        if (today.Logged || HasLiveWorkout) ShowSetsHint = false;
        UpdateHero();

        // keep the in-memory session user in sync
        if (_session.CurrentUser is { } u)
        {
            u.CurrentStreak = streak.Current;
            u.LongestStreak = Math.Max(u.LongestStreak, streak.Longest);
        }
    }

    /// <summary>The app bar's streak, after something here changed it. Only after the user's own actions, never while
    /// Home loads: the shell may still be being built then.</summary>
    private void RefreshAppBarStreak()
    {
        try { _ = _shell().RefreshStreakAsync(); }
        catch (Exception) { /* no shell (tests) */ }
    }

    /// <summary>The gauge and the line under it, from today's plan, the streak and the make-up day.</summary>
    private void UpdateHero()
    {
        if (_today is not { } today || _streak is not { } streak) return;
        GaugeTimeLeft = Live?.TimeLeft;
        var rest = today is { HasSplit: true, IsTraining: false };
        var live = Live;
        var logged = today.Logged && live is null;   // logged silently during a live workout: not done yet on screen
        IsDone = logged;
        IsRestDay = rest;
        IsTrainingOpen = !logged && !rest && live is null;
        IsRestOpen = !logged && rest && live is null;

        // Phones: the arc shows the share of exercises done, live or after the workout (a log from before 0.18.0 is whole)
        var share = live is not null ? live.Progress
            : logged ? (today is { FilledExercises: { } f, TotalExercises: > 0 and var t } ? Math.Min(1, (double)f / t) : 1)
            : 0;
        ShowProgressArc = HasLiveWorkout && (live is not null || logged);
        if (!_holdSweep && !_stageFill) ProgressSweep = 180 * share;
        IsStreakStale = streak.Stale && live is null;
        var armed = ShowProgressArc && share > 0 && !IsStreakStale;
        IsArcHot = _holdSweep ? IsArcHot && armed : armed;   // held: the arc doesn't turn "hot" before the page is at the top
        ArcVisible = ShowProgressArc && !IsStreakStale;
        ArcOpacity = ProgressSweep > 0 ? 1 : 0;
        ShowRestArc = IsRestOpen && !IsStreakStale;
        ShowColdArc = !IsRestOpen && !IsArcHot && !IsStreakStale;
        ShowFireArc = HasCheckIn && logged && !IsStreakStale && !_holdFire;
        IsTitleHot = !IsStreakStale && (HasLiveWorkout ? IsArcHot : logged);
        ShowStartRow = HasLiveWorkout && live is null && !logged && !IsCardio;
        ShowDoneRow = HasLiveWorkout && live is null && logged && !IsCardio;
        OnPropertyChanged(nameof(StartCardioLeads));
        TodayWorkout.Collapsible = ShowDoneRow;
        if (live is not null)
        {
            IsMakeUpDay = false;
            IsOnVacation = false;
            ShowImBack = false;
            ShowNearbyGyms = false;
            GaugeKicker = "WORKOUT IN PROGRESS";
            GaugeTitle = live.Info.DayName.ToUpperInvariant();
            GaugeSub = live.ProgressText;
            return;
        }

        IsMakeUpDay = _makeUpFor is not null;
        GaugeKicker = _makeUpFor is { } owed
            ? $"MAKE-UP · FOR {owed.ToString("dddd", CultureInfo.InvariantCulture).ToUpperInvariant()}"
            : "TODAY";
        GaugeTitle = !today.HasSplit ? "WORKOUT"
                   : rest && !today.Logged ? "REST"
                   : rest ? "EXTRA"
                   : today.Title.ToUpperInvariant();

        var count = TodayWorkout.Exercises.Count;
        GaugeSub = !today.HasSplit ? "No split selected"
                 : HasLiveWorkout && today is { Logged: true, FilledExercises: { } done, TotalExercises: { } all }
                     ? $"{done} of {all} exercise{(all == 1 ? "" : "s")}"
                 : rest ? (today.Logged ? (streak.Stale ? "Extra workout · streak on ice" : "Extra workout logged")
                           : !streak.Stale ? "Enjoy the rest."
                           : HasLiveWorkout ? "On ice. A gym workout adds a day."
                           : "Rest up. Your streak is on ice.")
                 : today.Logged ? "Done for today"
                 : count > 0 ? $"{count} exercise{(count == 1 ? "" : "s")} planned"
                 : "No exercises built yet";

        StatusText = ShowEndedNote && !today.Logged ? ""   // the "Workout not counted" card says it
            : today.Logged
            ? (rest && streak.Stale ? "Extra workout logged. Streak kept."
               : rest ? $"Extra workout logged. Streak is now {streak.Current} day{(streak.Current == 1 ? "" : "s")}."
               : $"{Capitalize(today.Title)} done. Streak is now {streak.Current} day{(streak.Current == 1 ? "" : "s")}.")
            : !today.HasSplit ? "Pick a split to get a weekly schedule."
            : rest ? "Rest day. Feel like training anyway?"
            : _makeUpFor is { } d ? $"Train today to make up {d.ToString("dddd", CultureInfo.InvariantCulture)} and keep your streak."
            : streak.Status is StreakStatus.Broken or StreakStatus.NotStarted || streak.Current == 0
                ? "Today starts a new streak."
                : $"Not done yet. Go to reach {streak.Current + 1} days.";

        ApplyVacation(today, streak, logged);
    }

    /// <summary>A vacation day (0.19.0, the GainStreak Mobile canvas's Home on vacation): the card says FROZEN and when
    /// the user is back. A verified workout still adds a day, so after one the card reads as usual.</summary>
    private void ApplyVacation(TodayInfo today, StreakResult streak, bool logged)
    {
        ShowImBack = Vacation.CanEnd && Live is null;
        IsOnVacation = streak.VacationUntil is not null && Live is null;
        ShowNearbyGyms = IsOnVacation && _location.IsSupported;
        if (!IsOnVacation || streak.VacationUntil is not { } back) return;
        if (logged && !streak.Stale) return;                                   // a verified workout: it added a day

        IsMakeUpDay = false;
        GaugeKicker = "ON VACATION";
        GaugeTitle = "FROZEN";
        GaugeSub = "Back on " + back.ToString("dddd, d MMM", CultureInfo.InvariantCulture);
        StatusText = logged
            ? "Workout logged. Only a gym workout adds a day."
            : HasLiveWorkout ? "Streak frozen. A gym workout still adds a day."
            : "Your streak is frozen until you're back.";
    }

    private static string Capitalize(string s) =>
        s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>"I went today" opens the check-in popup; the popup saves the sets and logs the workout.</summary>
    [RelayCommand]
    private void LogToday()
    {
        if (!CanLog || _session.CurrentUser is not { } user) return;
        Error = null;
        CheckIn = new CheckInViewModel(_workouts, _sets, _menu, _shell, user.Id, r => _ = CheckedInAsync(r),
            () => CheckIn = null);
    }

    private async Task CheckedInAsync(LogResult result)
    {
        try
        {
            CheckIn = null;
            if (_session.CurrentUser is not { } user) return;
            Error = null;
            PointsLostNotice = null;
            Apply(await _workouts.GetTodayAsync(user.Id), result.Streak!);
            ApplyPoints(result.Points);
            RefreshAppBarStreak();

            // The workout is saved; now (optionally) ask for the gym
            var gym = await RefreshGymAsync(user.Id);
            ShowGymPrompt = gym is { LoggedToday: true, Gym: null, AskAfterCheckIn: true };
            // "Ask for gym" off: your gym was logged by itself, so the sharing question comes now
            ShowShareQuestion = gym is { Gym: not null, ShareGymCheckIns: null };
            await RefreshDashboardAsync(user.Id);
            await RefreshFriendsAsync(user.Id);

        }
        catch (Exception)
        {
            Error = "Your workout was saved, but Home couldn't refresh. Reopen Home to see it.";
        }
    }

    /// <summary>Tags for everything today's check-in earned (the +5, and a week bonus when it completed the week) and for
    /// the streak before and after. A streak that stays the same (an extra workout on a rest day) gets no tag.</summary>
    [RelayCommand]
    private async Task StartUndoAsync()
    {
        IReadOnlyList<string> points = [$"−{PointsCalculator.WorkoutPoints} Workout"];
        string? streakTag = "Streak goes back";
        if (_session.CurrentUser is { } user)
        {
            try
            {
                var today = AppClock.Today;
                var lines = (await _points.GetAsync(user.Id))?.History.Where(l => l.Date == today).ToList() ?? [];
                if (lines.Count > 0)
                {
                    // Calories stay logged, so their points aren't lost with the check-in
                    var groups = lines.Where(l => l.Reason != PointsReason.CalorieTarget).GroupBy(l => l.Reason).ToList();
                    if (groups.Count > 0)
                        points = groups.Select(g => $"−{N(g.Sum(l => l.Amount))} {PointsCalculator.DisplayName(g.Key)}").ToList();
                }
                var now = (await _streaks.GetAsync(user.Id, today)).Current;
                var before = (await _streaks.GetAsync(user.Id, today, beforeTodaysLog: true)).Current;
                streakTag = now == before ? null : $"Streak {now} → {before}";
            }
            catch (Exception)
            {
                // keep the generic tags
            }
        }
        var losses = streakTag is null ? points : points.Append(streakTag);
        UndoTags = [.. losses.Select(t => new PopupTag(t, IsLoss: true)), new PopupTag("Sets kept", IsLoss: false)];
        IsConfirmingUndo = true;
    }
    [RelayCommand] private void CancelUndo() => IsConfirmingUndo = false;

    [RelayCommand]
    private async Task ConfirmUndoAsync()
    {
        IsConfirmingUndo = false;
        if (_session.CurrentUser is not { } user) return;
        try
        {
            var result = await _workouts.UndoTodayAsync(user.Id);
            if (!result.Success) { Error = result.Error; return; }

            Error = null;
            PointsNotice = null;
            GymNotice = null;
            PointsLostNotice = result.Points is { Removed.Count: > 0 } sync
                ? string.Join(" · ", sync.Removed.GroupBy(a => a.Reason)
                    .Select(g => $"−{N(g.Sum(a => a.Amount))} {PointsCalculator.DisplayName(g.Key)}"))
                : null;
            ShowGymPrompt = false;
            Apply(await _workouts.GetTodayAsync(user.Id), result.Streak!);
            user.LongestStreak = result.Streak!.Longest;   // undo may lower the best streak
            ApplyPoints(result.Points);
            RefreshAppBarStreak();
            await RefreshGymAsync(user.Id);
            await RefreshDashboardAsync(user.Id);
            await RefreshStartAsync(user.Id);   // phones: Start workout comes back (0.28.0)
        }
        catch (Exception)
        {
            Error = "Could not undo today's check-in.";
        }
        await RefreshFriendsAsync(user.Id);
    }

    /// <summary>Updates the "Add gym" / "Change gym" link under today's log. Only today's log has it, so after
    /// midnight yesterday's log is read-only.</summary>
    private async Task<TodayGymInfo?> RefreshGymAsync(int userId)
    {
        try
        {
            var info = await _gyms.GetTodayAsync(userId);
            ShowGymLink = info.LoggedToday;
            GymLinkText = info.Gym is { } g ? $"Change gym: {g.Name}" : "Add gym";
            TodayGymName = info.Gym?.Name;
            ShowMakeMyGym = info.HomeGym is null && info.Suggested is not null;
            _shareGymCheckIns = info.ShareGymCheckIns;
            ShowAddGym = info is { LoggedToday: true, Gym: null };
            _lastGym = info.Suggested;   // your gym, else the last one used
            HasLastGym = info.Suggested is not null;
            LastGymLabel = info.Suggested is { } last ? last.Name : "";
            return info;
        }
        catch (Exception)
        {
            ShowGymLink = false;
            ShowAddGym = false;
            TodayGymName = null;
            return null;
        }
    }

    [RelayCommand]
    private async Task UseLastGymAsync()
    {
        try
        {
            if (_session.CurrentUser is not { } user || _lastGym is not { } gym) return;
            var r = await _gyms.SetGymForTodayAsync(user.Id, gym.Id);
            if (!r.Success) { Error = r.Error; return; }
            Error = null;
            ShowGymPrompt = false;
            if (ShowMakeMyGym && MakeMyGym) await _profiles.SetHomeGymAsync(user.Id, gym.Id);
            if (DontAskForGym) await NeverAskForGymAsync();
            await RefreshGymAsync(user.Id);
            ShowShareQuestion = _shareGymCheckIns is null;
            await RefreshDashboardAsync(user.Id);   // gyms this month

        }
        catch (Exception)
        {
            Error = "Could not save the gym.";
        }
    }

    [RelayCommand]
    private void ChooseGym() => _shell().ShowGyms(pickToday: true);

    /// <summary>The one-time sharing question: Share or Keep private. Either way it's never asked again.</summary>
    [RelayCommand] private Task ShareCheckInsAsync() => AnswerShareAsync(true);
    [RelayCommand] private Task DontShareCheckInsAsync() => AnswerShareAsync(false);

    private async Task AnswerShareAsync(bool share)
    {
        try
        {
            if (_session.CurrentUser is not { } user) return;
            ShowShareQuestion = false;
            var r = await _profiles.SetShareGymCheckInsAsync(user.Id, share);
            if (!r.Success) { Error = r.Error; return; }
            _shareGymCheckIns = share;
            GymNotice = share ? "Friends see your check-ins now. Change it on the Map."
                              : "Your check-ins stay private. Change it on the Map.";
        }
        catch (Exception)
        {
            Error = "Could not save that setting.";
        }
    }

    // Skip only hides it: the prompt appears right after "I went today", which can't happen twice in a day
    [RelayCommand]
    private async Task SkipGymPromptAsync()
    {
        ShowGymPrompt = false;
        if (DontAskForGym) await NeverAskForGymAsync();
    }

    /// <summary>"Log gym" in the prompt saves the last gym; without one the button is "Pick a gym" and opens the picker.</summary>
    [RelayCommand]
    private async Task LogGymAsync()
    {
        if (HasLastGym) { await UseLastGymAsync(); return; }
        if (DontAskForGym) await NeverAskForGymAsync();
        ChooseGym();
    }

    [RelayCommand]
    private async Task NeverAskForGymAsync()
    {
        try
        {
            if (_session.CurrentUser is not { } user) return;
            ShowGymPrompt = false;
            var r = await _profiles.SetAskForGymAfterCheckInAsync(user.Id, false);
            if (!r.Success) { Error = r.Error; return; }
            GymNotice = "Your gym is now logged by itself. Change it on the Map.";

        }
        catch (Exception)
        {
            Error = "Could not save that setting.";
        }
    }

    /// <summary>Updates the level card. A sync that added points shows a short notice (and "Level up" when the
    /// level rose); a drop only updates the card, without a message.</summary>
    private void ApplyPoints(PointsSync? sync, bool force = false)
    {
        if (sync is null) return;
        // While "Continue with a cardio session?" is up the level card keeps its old value: the points show once the
        // cardio is done (CardioEndedAsync) or skipped (SkipCardio), so the animation plays on Home, after the question
        if ((IsCardioPromptOpen || _deferPoints) && !force) { _pendingPoints = sync; return; }
        var level = sync.NewLevel;
        // Points earned while Home was not looking (the live workout logs at half, then the finish adds nothing new) still
        // count: the card compares with the total it shows, not only with what this sync added
        var earned = _levelShown ? Math.Max(sync.Added.Sum(a => a.Amount), sync.NewTotal - _shownTotal) : 0;
        var gain = earned > 0 ? PointsGainInfo.From(LevelNumber, LevelProgress, level.Number, level.Progress, earned) : null;
        _levelShown = true;
        _shownTotal = sync.NewTotal;
        if (earned > 0 && gain is null) GainHold = false;   // nothing to play: popups needn't wait

        LevelNumber = level.Number;
        LevelTitle = level.Name;
        PointsText = level.NextFrom is { } nextFrom ? $"{N(sync.NewTotal)} / {N(nextFrom)} pts" : $"{N(sync.NewTotal)} pts";   // 2 / 100 pts; the top level has no goal
        LevelProgress = level.Progress;

        if (sync.Added.Count > 0)
        {
            var parts = sync.Added.GroupBy(a => a.Reason)
                .Select(g => $"+{N(g.Sum(a => a.Amount))} {PointsCalculator.DisplayName(g.Key)}")
                .ToList();
            if (sync.LeveledUp) parts.Add($"Level up: {level.Name}");
            PointsNotice = string.Join(" · ", parts);
        }
        if (gain is not null) { GainHold = true; PointsGain = gain; }

        if (_session.CurrentUser is { } u) u.Points = sync.NewTotal;   // keep the in-memory session user in sync
    }

    private static string N(int n) => n.ToString("N0", CultureInfo.InvariantCulture);

    // ===== Points history popup =====
    public PointsHistoryViewModel PointsHistory { get; }
    [ObservableProperty] public partial bool IsPointsHistoryOpen { get; set; }

    [RelayCommand]
    private void ShowPointsHistory()
    {
        _ = PointsHistory.Open(() => IsPointsHistoryOpen = false);
        IsPointsHistoryOpen = true;
    }
    [RelayCommand]
    private Task Logout() => _accounts.LogOutAsync();
    [RelayCommand]
    private void ShowSplits() => _shell().ShowSplits();
    [RelayCommand]
    private void ShowWorkouts() => _shell().ShowWorkouts();
    [RelayCommand]
    private void ShowProfile() => _shell().ShowProfile();
    [RelayCommand]
    private void ShowCalories() => _shell().ShowCalories();
    [RelayCommand]
    private void ShowGymSummary() => _shell().ShowGyms();
    [RelayCommand]
    private void ShowFriends() => _shell().ShowFriends();
    [RelayCommand]
    private void ShowLeaderboard() => _shell().ShowFriends();   // the leaderboard is on the friends screen
}

/// <summary>What the level card animates after points were earned (0.28.0, draft PHASE_28_points_animation.html): the bar
/// runs from where it was to where it is now, and on a level-up it runs to full first, the level square burns and turns
/// into the next number, then the bar fills to the remainder. Pure, so it can be tested.</summary>
public sealed record PointsGainInfo(int FromLevel, double FromProgress, int ToLevel, double ToProgress, int Added)
{
    public bool LeveledUp => ToLevel > FromLevel;

    /// <summary>Null when the card shows nothing new (no points, or the level went down).</summary>
    public static PointsGainInfo? From(int fromLevel, double fromProgress, int toLevel, double toProgress, int added)
        => added <= 0 || toLevel < fromLevel
            ? null
            : new PointsGainInfo(fromLevel, Math.Clamp(fromProgress, 0, 1), toLevel, Math.Clamp(toProgress, 0, 1), added);
}
