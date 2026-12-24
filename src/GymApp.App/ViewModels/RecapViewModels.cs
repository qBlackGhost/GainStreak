using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymApp.App.Views;
using GymApp.Core;
using GymApp.Data;
using GymApp.Data.Models;
using GymApp.Services;
using GymApp.Social;
using Microsoft.EntityFrameworkCore;

namespace GymApp.App.ViewModels;

/// <summary>A day of the recap's strip (0.28.0). A day with something logged opens the day preview; rest, vacation and
/// missed days with nothing logged don't.</summary>
public partial class RecapDayViewModel(RecapDay day, Action<DateOnly>? open = null)
{
    public DateOnly Date { get; } = day.Date;
    public string Day { get; } = day.Date.ToString("ddd", CultureInfo.InvariantCulture);
    public bool CanOpen { get; } = day.CanOpen && open is not null;
    public bool IsToday { get; } = day.IsToday;
    /// <summary>Done on its date, or a rest day's own workout.</summary>
    public bool IsDone { get; } = day.Kind == WeekChipKind.Done || day.Kind == WeekChipKind.Rest && day.HasWorkout;
    public bool IsMadeUp { get; } = day.Kind == WeekChipKind.MadeUp;
    public bool IsMissed { get; } = day.Kind == WeekChipKind.Missed;
    public bool IsVacation { get; } = day.Kind == WeekChipKind.Vacation;
    public bool IsRest { get; } = day.Kind == WeekChipKind.Rest && !day.HasWorkout;
    public bool IsUpcoming { get; } = day.Kind == WeekChipKind.Upcoming;
    /// <summary>Today, as Home's This week (0.29.0): filled orange once done, outlined until then.</summary>
    public bool IsTodayDone { get; } = day.IsToday && day.Kind == WeekChipKind.Done;
    public bool IsTodayOpen { get; } = day.IsToday && day.Kind is not (WeekChipKind.Done or WeekChipKind.Vacation);
    /// <summary>The dash under a rest or upcoming day.</summary>
    public bool ShowsDash => IsRest || IsUpcoming && !IsToday;
    /// <summary>Today, not done yet: an open square.</summary>
    public bool ShowsOpen => IsToday && IsUpcoming;

    [RelayCommand] private void Open() { if (CanOpen) open!(Date); }
}

/// <summary>A muscle in the map's "All muscles" list: its count against its target.</summary>
public sealed class RecapMuscleRowViewModel(MuscleProgress m, ICommand? select = null)
{
    public Muscle Muscle { get; } = m.Muscle;
    /// <summary>Tapping the row opens the muscle's list on the map.</summary>
    public ICommand? SelectCommand { get; } = select;
    public string Name { get; } = m.Muscle.ToString();
    public string Count { get; } = m.Count.ToString(CultureInfo.InvariantCulture);
    public string Target { get; } = $"/{m.Target}";
    public bool IsNone { get; } = m.Level == MuscleLevel.None;
    public bool IsLevel1 { get; } = m.Level == MuscleLevel.UnderHalf;
    public bool IsLevel2 { get; } = m.Level == MuscleLevel.Half;
    public bool IsLevel3 { get; } = m.Level == MuscleLevel.OnTarget;
}

/// <summary>A muscle's chip under the map: the way to reach small muscles and untrained ones.</summary>
public sealed class RecapMuscleChipViewModel(Muscle muscle, bool selected, ICommand select)
{
    public string Name { get; } = muscle.ToString();
    public bool IsSelected { get; } = selected;
    public ICommand SelectCommand { get; } = new RelayCommand(() => select.Execute(muscle));
}

/// <summary>One exercise in a tapped muscle's list: its name, the day and whether the muscle is only its helper.</summary>
public sealed class RecapMuscleWorkViewModel(MuscleWork w)
{
    public string Name { get; } = w.Name;
    public string Day { get; } = w.Date.ToString("ddd", CultureInfo.InvariantCulture);
    public bool IsSecondary { get; } = w.Secondary;
    public string AlsoText { get; } = w.Secondary ? "  also works" : "";
}

/// <summary>A PR row: the exercise, the day and the set.</summary>
public static class RecapUnits
{
    public static UnitSystem Of(bool imperial) => imperial ? UnitSystem.Imperial : UnitSystem.Metric;
}

public sealed class RecapPrRowViewModel(RecapPr pr, bool imperial = false)
{
    public string Exercise { get; } = pr.ExerciseName;
    public string DateText { get; } = pr.Date.ToString("ddd d MMM", CultureInfo.InvariantCulture);
    public string Value { get; } = WeeklyRecap.SetText(pr.WeightKg, pr.Reps, RecapUnits.Of(imperial), pr.Left, pr.Right);
    public string SpokenValue { get; } = pr.Left is { } l && pr.Right is { } r ? $"{Units.LiftText(pr.WeightKg, RecapUnits.Of(imperial))}, left {l}, right {r}"
        : WeeklyRecap.SetText(pr.WeightKg, pr.Reps, RecapUnits.Of(imperial));
    /// <summary>"beat 97.5 kg × 8" in the day preview; empty when there was nothing to beat.</summary>
    public string Beat { get; } = pr.BeatWeightKg is { } kg && pr.BeatReps is { } reps ? $"beat {WeeklyRecap.SetText(kg, reps, RecapUnits.Of(imperial), pr.BeatLeft, pr.BeatRight)}" : "";
    public bool HasBeat => Beat.Length > 0;
}

/// <summary>A badge reached in the period: the badge's look, its name, the tier or rule, and the day.</summary>
public sealed class RecapBadgeRowViewModel
{
    public RecapBadgeRowViewModel(BadgeDefinition badge, int tier, DateOnly? on, bool imperial, bool masked = false, string? detail = null)
    {
        var item = new BadgeItemViewModel(badge, new BadgeProgress(badge.Id, true, tier, on, 0, null), imperial, masked);
        Id = badge.Id;
        Glyph = item.Glyph;
        Text = item.Text;
        Look = item.Look;
        Name = masked ? "Hidden badge" : badge.Name;
        Detail = masked ? "Earn it to see what it is"
               : detail ?? (badge.IsTiered ? item.Status : item.Rule);
        DateText = on?.ToString("ddd d", CultureInfo.InvariantCulture) ?? "";
    }

    public string Id { get; }
    public string Glyph { get; }
    public string? Text { get; }
    public BadgeLook Look { get; }
    public string Name { get; }
    public string Detail { get; }
    public string DateText { get; }
}

/// <summary>A row of the Friends card's points and badges: rank, who, their badges in the period and their points.</summary>
public sealed partial class RecapFriendRowViewModel(LeaderboardRow row, string badgesText, IReadOnlyList<SharedBadge>? badges,
    Action<RecapFriendRowViewModel>? open)
{
    public LeaderboardRow Row { get; } = row;
    public string Rank { get; } = row.Rank.ToString(CultureInfo.InvariantCulture);
    /// <summary>Gold, silver and bronze for ranks 1 to 3, once there are points to rank by.</summary>
    public bool IsGold { get; } = row.Rank == 1 && row.Points > 0;
    public bool IsSilver { get; } = row.Rank == 2 && row.Points > 0;
    public bool IsBronze { get; } = row.Rank == 3 && row.Points > 0;
    public string Name { get; } = row.IsYou ? "You" : row.Username;
    public string Initials { get; } = ViewModels.Initials.Of(row.Username);
    public string? Avatar { get; } = row.Avatar;
    public bool IsYou { get; } = row.IsYou;
    public string BadgesText { get; } = badgesText;
    public string PointsText { get; } = $"{row.Points.ToString("N0", CultureInfo.InvariantCulture)} pts";
    /// <summary>The friend's badges reached in the period (null when not shown).</summary>
    public IReadOnlyList<SharedBadge>? Badges { get; } = badges;
    public bool CanOpen => !IsYou && open is not null;

    [RelayCommand] private void Open() { if (CanOpen) open!(this); }
}

/// <summary>
/// The weekly recap (0.28.0, docs/mockups/PHASE_28_recap.html section 2): the muscle map, the workouts ring with its day
/// strip, PRs and one Friends card, for one week at a time with arrows back to the first week. Phones only,
/// from Home's "Recap ›" and the Monday card. Share (section 7) makes the 1080 × 1350 image; monthly recap and insights
/// come later.
/// </summary>
public partial class RecapViewModel : ViewModelBase
{
    private readonly RecapService _recap;
    private readonly SessionService _session;
    private readonly BadgeService _badges;
    private readonly ILeaderboardService _board;
    private readonly IBadgeShareService _share;
    private readonly Func<MainViewModel> _shell;
    private readonly IPlatform _platform;
    private int _version;   // a newer load wins when the arrows are tapped quickly
    private RecapWeek? _week;
    private HashSet<string> _earnedEver = [];
    private bool _imperial;
    private readonly SocialCacheStore _store;

    public RecapViewModel(RecapService recap, SessionService session, BadgeService badges, ILeaderboardService board,
        IBadgeShareService share, Func<MainViewModel> shell, IPlatform platform, IDbContextFactory<AppDbContext> db)
    {
        _store = new SocialCacheStore(db);
        _platform = platform;
        _recap = recap;
        _session = session;
        _badges = badges;
        _board = board;
        _share = share;
        _shell = shell;
    }

    [ObservableProperty] public partial bool IsLoading { get; set; } = true;
    [ObservableProperty] public partial string? Error { get; set; }
    [ObservableProperty] public partial string RangeText { get; set; } = "";
    [ObservableProperty] public partial string? WhenText { get; set; }
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(OlderCommand))] public partial bool CanGoOlder { get; set; }
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(NewerCommand))] public partial bool CanGoNewer { get; set; }

    // ===== Muscle map =====
    public const string PremiumLabel = "✦ PREMIUM · FREE FOR NOW";
    /// <summary>Whether the user has the muscle map: Premium after launch, free for everyone until then. The share image
    /// follows it (the map version, or the plain one).</summary>
    public static bool HasMuscleMap => true;
    [ObservableProperty] public partial MuscleSummary? Muscles { get; set; }
    [ObservableProperty] public partial bool HasMap { get; set; }
    [ObservableProperty] public partial string MapEmptyText { get; set; } = "";
    [ObservableProperty] public partial string ExercisesText { get; set; } = "";
    /// <summary>" exercise done · " or " exercises done · ", after <see cref="ExercisesText"/>.</summary>
    [ObservableProperty] public partial string ExercisesDoneText { get; set; } = " exercises done · ";
    [ObservableProperty] public partial string TrainedText { get; set; } = "";
    [ObservableProperty] public partial string MusclesOfText { get; set; } = "";
    [ObservableProperty] public partial string MapNote { get; set; } = "";
    [ObservableProperty] public partial string AllMusclesTitle { get; set; } = "";
    [ObservableProperty] public partial IReadOnlyList<RecapMuscleRowViewModel> MuscleRows { get; set; } = [];
    [ObservableProperty] public partial bool IsAllMusclesOpen { get; set; }

    [RelayCommand] private void ToggleAllMuscles() => IsAllMusclesOpen = !IsAllMusclesOpen;

    // Tapping a muscle (backlog 12): the figures, the chips and the rows all set SelectedMuscle; tapping it again closes it
    [ObservableProperty] public partial Muscle? SelectedMuscle { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowsTapHint))] public partial bool IsMuscleOpen { get; set; }
    /// <summary>Set once the user has tapped a muscle (0.29.0): kept on this phone, per user.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ShowsTapHint))] public partial bool HasTappedMuscle { get; set; }
    /// <summary>"Tap a muscle to see what trained it." only until the first tap.</summary>
    public bool ShowsTapHint => !HasTappedMuscle && !IsMuscleOpen;
    [ObservableProperty] public partial string MuscleTitle { get; set; } = "";
    [ObservableProperty] public partial string MuscleCountText { get; set; } = "";
    [ObservableProperty] public partial IReadOnlyList<RecapMuscleWorkViewModel> MuscleWorkRows { get; set; } = [];
    [ObservableProperty] public partial bool MuscleHasWork { get; set; }
    [ObservableProperty] public partial IReadOnlyList<RecapMuscleChipViewModel> MuscleChips { get; set; } = [];

    [RelayCommand] private void SelectMuscle(Muscle muscle) => SelectedMuscle = SelectedMuscle == muscle ? null : muscle;
    [RelayCommand] private void CloseMuscle() => SelectedMuscle = null;

    partial void OnSelectedMuscleChanged(Muscle? value)
    {
        ShowMuscle(value);
        if (value is null || HasTappedMuscle) return;
        HasTappedMuscle = true;
        if (_session.CurrentUser is { } user) _ = SaveTappedAsync(user.Id);
    }

    private async Task SaveTappedAsync(int userId)
    {
        try { await _store.SaveAsync(userId, SocialCacheKeys.RecapMuscleTapped, true); }
        catch (Exception) { /* the hint just shows again next time */ }
    }

    private void ShowMuscle(Muscle? muscle)
    {
        MuscleChips = MuscleMap.All.Select(x => new RecapMuscleChipViewModel(x, x == muscle, SelectMuscleCommand)).ToList();
        var progress = muscle is { } m ? Muscles?.Of(m) : null;
        IsMuscleOpen = progress is not null;
        if (progress is null) return;
        MuscleTitle = progress.Muscle.ToString();
        MuscleCountText = $"{progress.Count.ToString(CultureInfo.InvariantCulture)}/{progress.Target} exercises";
        MuscleWorkRows = progress.Work.Select(w => new RecapMuscleWorkViewModel(w)).ToList();
        MuscleHasWork = progress.Work.Count > 0;
    }

    // ===== Workouts ring =====
    [ObservableProperty] public partial string RingText { get; set; } = "";
    [ObservableProperty] public partial string RingCaption { get; set; } = "";
    [ObservableProperty] public partial int RingDone { get; set; }
    [ObservableProperty] public partial int RingPlanned { get; set; }
    [ObservableProperty] public partial string Headline { get; set; } = "";
    [ObservableProperty] public partial bool HasStreak { get; set; }
    [ObservableProperty] public partial string StreakText { get; set; } = "";
    [ObservableProperty] public partial string? StreakExtra { get; set; }
    [ObservableProperty] public partial string PrCountText { get; set; } = "";
    [ObservableProperty] public partial string PrLabel { get; set; } = "";
    [ObservableProperty] public partial IReadOnlyList<RecapDayViewModel> Days { get; set; } = [];
    [ObservableProperty] public partial string? VolumeText { get; set; }
    [ObservableProperty] public partial string? BaselineNote { get; set; }

    // ===== PRs =====
    [ObservableProperty] public partial IReadOnlyList<RecapPrRowViewModel> Prs { get; set; } = [];
    [ObservableProperty] public partial bool HasPrs { get; set; }
    /// <summary>The PRs that always show, and the rest behind "Show more".</summary>
    [ObservableProperty] public partial IReadOnlyList<RecapPrRowViewModel> TopPrs { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<RecapPrRowViewModel> MorePrs { get; set; } = [];
    [ObservableProperty] public partial bool HasMorePrs { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(MorePrsTitle))] public partial bool IsMorePrsOpen { get; set; }
    public string MorePrsTitle => IsMorePrsOpen ? "Show less" : $"Show more ({MorePrs.Count})";

    /// <summary>Up to this many PRs all show; with more, the first <see cref="ShownPrs"/> do (never one alone behind the list).</summary>
    public const int ShownPrsWithoutList = 4;
    public const int ShownPrs = 3;

    [RelayCommand] private void ToggleMorePrs() => IsMorePrsOpen = !IsMorePrsOpen;

    // ===== Friends =====
    [ObservableProperty] public partial bool ShowFriendsCard { get; set; }
    [ObservableProperty] public partial string FriendsTitle { get; set; } = "Friends";
    [ObservableProperty] public partial string FriendsWhen { get; set; } = "";
    [ObservableProperty] public partial IReadOnlyList<RecapBadgeRowViewModel> OwnBadges { get; set; } = [];
    [ObservableProperty] public partial bool HasOwnBadges { get; set; }
    [ObservableProperty] public partial string? NoBadgesText { get; set; }
    [ObservableProperty] public partial IReadOnlyList<RecapFriendRowViewModel> FriendRows { get; set; } = [];
    [ObservableProperty] public partial bool HasFriendRows { get; set; }
    [ObservableProperty] public partial bool IsFriendsLoading { get; set; }
    [ObservableProperty] public partial bool HasNoFriends { get; set; }
    [ObservableProperty] public partial string? FriendsNote { get; set; }
    [ObservableProperty] public partial string? NotShownNote { get; set; }

    public const string OfflineNote = "Offline: showing what was last fetched.";
    public const string NotShownText = "\"badges not shown\": none yet, or not shared. Friends on an older app may be missing newer badges.";
    public const string OlderWeekNote = "Friends are compared for this week and last week.";
    public const string NoBoardNote = "Friends couldn't be loaded. Check your connection and try again.";

    public DateOnly Monday => _week?.Monday ?? PointsCalculator.MondayOf(AppClock.Today);

    [RelayCommand] private void Back() => _shell().GoBack();

    [RelayCommand(CanExecute = nameof(CanGoOlder))]
    private Task OlderAsync() => LoadAsync(Monday.AddDays(-7));

    [RelayCommand(CanExecute = nameof(CanGoNewer))]
    private Task NewerAsync() => LoadAsync(Monday.AddDays(7));

    [RelayCommand] private void ShowFriends() => _shell().ShowFriends();

    // ===== Share (section 7) =====
    /// <summary>The Share button shows where the phone can share a picture, once a week is loaded.</summary>
    [ObservableProperty] public partial bool CanShareImage { get; set; }
    /// <summary>"Share recap", or "Share so far" for this week.</summary>
    [ObservableProperty] public partial string ShareLabel { get; set; } = "Share recap";
    [ObservableProperty] public partial bool IsSharing { get; set; }

    /// <summary>Draws the image; the tests swap it for a fake (rendering needs the UI).</summary>
    public Func<RecapShareImage, byte[]> RenderImage { get; set; } = RecapImageView.RenderPng;

    [RelayCommand]
    private async Task ShareAsync()
    {
        if (_week is not { } week || IsSharing) return;
        IsSharing = true;
        try
        {
            var image = RecapShareImage.From(week, HasMuscleMap, _imperial);
            await _platform.ShareImageAsync(RenderImage(image), image.FileName, null);
            Error = null;
        }
        catch (Exception)
        {
            Error = "Could not share your recap.";
        }
        finally
        {
            IsSharing = false;
        }
    }

    /// <summary>Loads the week containing <paramref name="anyDay"/> (this week when null), then its friends.</summary>
    public async Task LoadAsync(DateOnly? anyDay)
    {
        if (_session.CurrentUser is not { } user) return;
        var version = ++_version;
        var today = AppClock.Today;
        var target = anyDay ?? today;
        if (target > today) target = today;
        try
        {
            var week = await _recap.GetWeekAsync(user.Id, target, today);
            if (version != _version) return;
            if (week.Monday < week.FirstMonday) week = await _recap.GetWeekAsync(user.Id, week.FirstMonday, today);
            if (version != _version) return;
            _imperial = (await _badges.GetSettingsAsync(user.Id)).Imperial;
            if (!HasTappedMuscle)
                HasTappedMuscle = await _store.GetAsync<bool>(user.Id, SocialCacheKeys.RecapMuscleTapped) is { Value: true };
            if (version != _version) return;
            Apply(week);
            Error = null;
        }
        catch (Exception)
        {
            if (version == _version) Error = "Could not load your recap.";
            return;
        }
        finally
        {
            if (version == _version) IsLoading = false;
        }
        await LoadFriendsAsync(user.Id, version);
    }

    /// <summary>Fills the page from a week (no friends yet: they load after it).</summary>
    public void Apply(RecapWeek week)
    {
        _week = week;
        IsLoading = false;
        OnPropertyChanged(nameof(Monday));
        var today = week.Today;
        RangeText = WeeklyRecap.RangeText(week.Monday);
        WhenText = WeeklyRecap.WhenText(week.Monday, today, week.FirstMonday);
        CanGoOlder = week.Monday > week.FirstMonday;
        CanGoNewer = week.Monday < PointsCalculator.MondayOf(today);
        CanShareImage = _platform.CanShareImage;
        ShareLabel = week.IsCurrent ? "Share so far" : "Share recap";

        // Muscle map
        Muscles = week.Muscles;
        SelectedMuscle = null;
        ShowMuscle(null);
        HasMap = !week.Muscles.IsEmpty;
        MapEmptyText = week.Ring.AllVacation ? "On vacation: nothing to map this week." : "No exercises logged this week.";
        ExercisesText = week.Muscles.Exercises.ToString(CultureInfo.InvariantCulture);
        ExercisesDoneText = week.Muscles.Exercises == 1 ? " exercise done · " : " exercises done · ";
        TrainedText = week.Muscles.Trained.ToString(CultureInfo.InvariantCulture);
        MusclesOfText = $"of {week.Muscles.Total} muscles";
        MapNote = week.IsFirstWeek && week.IsCurrent
            ? "Your first week: the map fills in as you train. Each exercise counts once per day, and half for its helper muscles; warm-ups don't count."
            : "Each exercise counts once per day you train it, and half for its helper muscles. Warm-ups don't count.";
        AllMusclesTitle = $"All muscles · {week.Muscles.OnTarget} on target";
        MuscleRows = week.Muscles.Muscles.Select(m => new RecapMuscleRowViewModel(m, SelectMuscleCommand)).ToList();

        // Ring
        RingText = WeeklyRecap.RingText(week.Ring);
        RingCaption = WeeklyRecap.RingCaption(week.Ring, week.IsCurrent);
        RingDone = week.Ring.Done;
        RingPlanned = week.Ring.Planned;
        Headline = week.Headline;
        HasStreak = week.Streak > 0;
        StreakText = week.Streak.ToString(CultureInfo.InvariantCulture);
        StreakExtra = week.Ring.AllVacation ? "frozen"
                    : week.StartedOn is { } started && week.IsFirstWeek ? $"started {started.ToString("ddd", CultureInfo.InvariantCulture)}"
                    : week.StreakGain > 0 ? $"+{week.StreakGain}" : null;
        PrCountText = week.Prs.Count.ToString(CultureInfo.InvariantCulture);
        PrLabel = week.Prs.Count == 1 ? "new PR" : "new PRs";
        Days = week.Days.Select(d => new RecapDayViewModel(d, OpenDay)).ToList();
        VolumeText = WeeklyRecap.VolumeText(week.VolumeKg, week.Sets, RecapUnits.Of(_imperial));
        BaselineNote = week.IsFirstWeek && week.Prs.Count == 0 && week.Sets > 0
            ? "Your first session of each exercise sets its baseline. Beat it next time for your first PR."
            : null;

        // PRs
        Prs = week.Prs.Select(p => new RecapPrRowViewModel(p, _imperial)).ToList();
        HasPrs = Prs.Count > 0;
        var shown = Prs.Count > ShownPrsWithoutList ? ShownPrs : Prs.Count;
        TopPrs = Prs.Take(shown).ToList();
        MorePrs = Prs.Skip(shown).ToList();
        HasMorePrs = MorePrs.Count > 0;
        IsMorePrsOpen = false;
        OnPropertyChanged(nameof(MorePrsTitle));

        // Your badges show at once; friends come after
        OwnBadges = week.Badges.Select(b => BadgeCatalog.Find(b.Id) is { } def ? new RecapBadgeRowViewModel(def, b.Tier, b.On, _imperial) : null)
            .OfType<RecapBadgeRowViewModel>().ToList();
        HasOwnBadges = OwnBadges.Count > 0;
        FriendRows = [];
        HasFriendRows = false;
        HasNoFriends = false;
        FriendsNote = null;
        NotShownNote = null;
        NoBadgesText = null;
        FriendsTitle = "Friends";
        var compared = IsComparedWeek(week);
        FriendsWhen = week.IsCurrent ? "this week" : compared ? "last week" : "your new badges";
        IsFriendsLoading = compared;
        ShowFriendsCard = compared || HasOwnBadges;
        if (!compared && HasOwnBadges) FriendsNote = OlderWeekNote;
    }

    /// <summary>Friends are compared for this week and last week only: the board keeps no older weeks.</summary>
    private static bool IsComparedWeek(RecapWeek week) =>
        week.IsCurrent || week.Monday == PointsCalculator.MondayOf(week.Today).AddDays(-7);

    /// <summary>The Friends card: the board for the week (cached when offline), each friend's badges reached in it.</summary>
    private async Task LoadFriendsAsync(int userId, int version)
    {
        if (_week is not { } week || !IsComparedWeek(week)) return;
        try
        {
            _earnedEver = (await _badges.GetProgressAsync(userId, week.Today)).Where(p => p.Earned).Select(p => p.Id).ToHashSet();
            var board = await _board.GetAsync(userId, week.IsCurrent ? LeaderboardPeriod.ThisWeek : LeaderboardPeriod.LastWeek, week.Today);
            if (version != _version) return;
            if (board is null)
            {
                FriendsNote = NoBoardNote;
                ShowFriendsCard = true;
                return;
            }
            var stale = board.IsStale;
            if (board.IsAlone)
            {
                HasNoFriends = true;
                if (!HasOwnBadges)
                {
                    FriendsTitle = "Your badges";
                    FriendsWhen = week.IsCurrent ? "none this week" : "none last week";
                    NoBadgesText = week.IsCurrent ? "No new badges this week yet." : "No new badges that week.";
                }
                return;
            }

            var rows = new List<RecapFriendRowViewModel>();
            var anyNotShown = false;
            foreach (var r in board.Rows)
            {
                if (r.IsYou)
                {
                    rows.Add(new RecapFriendRowViewModel(r, BadgeCount(week.Badges.Count), null, null));
                    continue;
                }
                var theirs = await _share.GetFriendBadgesAsync(userId, r.UserId);
                if (version != _version) return;
                stale |= theirs?.IsStale == true;
                if (theirs is null || theirs.Badges.Count == 0)
                {
                    anyNotShown = true;
                    rows.Add(new RecapFriendRowViewModel(r, "badges not shown", null, OpenCompare));
                    continue;
                }
                var inWeek = theirs.Badges.Where(b => b.EarnedOn >= week.Monday && b.EarnedOn <= week.Sunday && BadgeCatalog.Find(b.Id) is not null)
                    .ToList();
                rows.Add(new RecapFriendRowViewModel(r, BadgeCount(inWeek.Count), inWeek, OpenCompare));
            }
            FriendRows = rows;
            HasFriendRows = true;
            FriendsWhen = stale ? $"offline · {FriendsWhen}" : FriendsWhen;
            FriendsNote = stale ? OfflineNote : null;
            NotShownNote = anyNotShown ? NotShownText : null;
        }
        catch (Exception)
        {
            if (version == _version) FriendsNote = NoBoardNote;
        }
        finally
        {
            if (version == _version) IsFriendsLoading = false;
        }
    }

    private static string BadgeCount(int n) => n == 0 ? "no new badges" : WeeklyRecap.Plural(n, "badge", "badges");

    /// <summary>The compare sheet for a friend's row: both, only you, only them, for this period.</summary>
    private void OpenCompare(RecapFriendRowViewModel row)
    {
        if (_week is not { } week) return;
        var shell = _shell();
        shell.OpenSheet(new RecapCompareViewModel(row.Row, week.Monday, week.Badges, row.Badges, _earnedEver, _imperial,
            () => { shell.ClosePopup(); shell.ShowFriendBadges(row.Row.UserId, row.Row.Username, row.Row.Avatar, row.Row.Level.Number, row.Row.FeaturedBadge); },
            shell.ClosePopup));
    }

    /// <summary>The day preview popup for a day of the strip.</summary>
    private void OpenDay(DateOnly date) => _ = OpenDayAsync(date);

    private async Task OpenDayAsync(DateOnly date)
    {
        if (_session.CurrentUser is not { } user) return;
        try
        {
            if (await _recap.GetDayAsync(user.Id, date) is { } detail)
            {
                var shell = _shell();
                shell.OpenSheet(new RecapDayPreviewViewModel(detail, shell.ClosePopup, _imperial));
            }
        }
        catch (Exception) { /* the strip stays as it is */ }
    }
}

/// <summary>
/// You and a friend for one period (0.28.0): the badges you both reached, only you and only them. A hidden badge of
/// theirs you have never earned stays a "?" (the masked rule). "&lt;name&gt;'s badges ›" opens their badges screen.
/// </summary>
public partial class RecapCompareViewModel : ViewModelBase
{
    private readonly Action _openAll;
    private readonly Action _close;

    public RecapCompareViewModel(LeaderboardRow friend, DateOnly monday, IReadOnlyList<ReachedBadge> mine,
        IReadOnlyList<SharedBadge>? theirs, IReadOnlySet<string> earnedEver, bool imperial, Action openAll, Action close)
    {
        _openAll = openAll;
        _close = close;
        Username = friend.Username;
        Title = $"You and {friend.Username}";
        Subtitle = $"Badges reached {WeeklyRecap.RangeText(monday)[..^5]}";
        var their = (theirs ?? []).Where(b => BadgeCatalog.Find(b.Id) is not null).ToList();
        var my = mine.Where(b => BadgeCatalog.Find(b.Id) is not null).ToList();
        YouCount = my.Count.ToString(CultureInfo.InvariantCulture);
        ThemCount = their.Count.ToString(CultureInfo.InvariantCulture);
        IsNotShown = theirs is null;

        string TierOf(BadgeDefinition d, int tier) => d.IsTiered ? BadgeCatalog.TierName(d, tier) ?? "" : "Earned";
        Both = my.Where(m => their.Any(t => t.Id == m.Id))
            .Select(m =>
            {
                var d = BadgeCatalog.Find(m.Id)!;
                var t = their.First(x => x.Id == m.Id);
                return new RecapBadgeRowViewModel(d, m.Tier, null, imperial,
                    detail: d.IsTiered ? $"You: {TierOf(d, m.Tier)} · {friend.Username}: {TierOf(d, t.Tier)}" : "You both earned it");
            }).ToList();
        OnlyYou = my.Where(m => their.All(t => t.Id != m.Id))
            .Select(m => new RecapBadgeRowViewModel(BadgeCatalog.Find(m.Id)!, m.Tier, m.On, imperial)).ToList();
        OnlyThem = their.Where(t => my.All(m => m.Id != t.Id))
            .Select(t =>
            {
                var d = BadgeCatalog.Find(t.Id)!;
                return new RecapBadgeRowViewModel(d, t.Tier, t.EarnedOn, imperial, masked: d.Hidden && !earnedEver.Contains(t.Id));
            }).ToList();
        OnlyThemTitle = $"ONLY {friend.Username.ToUpperInvariant()}";
        AllLabel = $"{friend.Username}'s badges ›";
    }

    public string Username { get; }
    public string Title { get; }
    public string Subtitle { get; }
    public string YouCount { get; }
    public string ThemCount { get; }
    /// <summary>The friend's badges couldn't be read or aren't shared.</summary>
    public bool IsNotShown { get; }
    public IReadOnlyList<RecapBadgeRowViewModel> Both { get; }
    public IReadOnlyList<RecapBadgeRowViewModel> OnlyYou { get; }
    public IReadOnlyList<RecapBadgeRowViewModel> OnlyThem { get; }
    public bool HasBoth => Both.Count > 0;
    public bool HasOnlyYou => OnlyYou.Count > 0;
    public bool HasOnlyThem => OnlyThem.Count > 0;
    public bool IsEmpty => !HasBoth && !HasOnlyYou && !HasOnlyThem;
    public string EmptyText => IsNotShown ? $"{Username}'s badges aren't shown: none yet, or not shared." : "No badges reached this week.";
    public string OnlyThemTitle { get; }
    public string AllLabel { get; }

    [RelayCommand] private void OpenAll() => _openAll();
    [RelayCommand] private void Close() => _close();
}

/// <summary>One exercise row of the day preview.</summary>
public sealed class RecapDayExerciseRowViewModel(RecapDayExercise e, bool imperial = false)
{
    public string Name { get; } = e.Name;
    public string Sets { get; } = RecapDayText.SetsText(e.WorkingSets, e.DropSets);
    public string Best { get; } = WeeklyRecap.SetText(e.BestKg, e.BestReps, RecapUnits.Of(imperial), e.BestLeft, e.BestRight);
}

/// <summary>
/// A day of the recap's strip (0.28.0, section 6 of the mockup): a centred card over the dimmed page with the day, the
/// workout's name, PRs first, each exercise with its sets and best set, and the volume. Read-only; X, a tap outside,
/// Escape or Android's Back closes it.
/// </summary>
public partial class RecapDayPreviewViewModel(RecapDayDetail day, Action close, bool imperial = false) : ViewModelBase
{
    public string Title { get; } = day.Date.ToString("ddd d MMM", CultureInfo.InvariantCulture);
    public string Subtitle { get; } = day.Subtitle;
    public IReadOnlyList<RecapPrRowViewModel> Prs { get; } = day.Prs.Select(p => new RecapPrRowViewModel(p, imperial)).ToList();
    public bool HasPrs => Prs.Count > 0;
    public IReadOnlyList<RecapDayExerciseRowViewModel> Exercises { get; } = day.Exercises.Select(e => new RecapDayExerciseRowViewModel(e, imperial)).ToList();
    public bool HasExercises => Exercises.Count > 0;
    public string? CardioText { get; } = day.CardioMinutes is > 0 and var m ? $"Cardio · {m} min" : null;
    public bool HasVolume => day.Sets > 0;
    public string VolumeLine { get; } = RecapDayText.VolumeLine(day.Sets, day.Warmups);
    public string VolumeKg { get; } = Units.LiftVolume(day.VolumeKg, RecapUnits.Of(imperial));

    [RelayCommand] private void Close() => close();
}

/// <summary>
/// Home's "last week" card (0.28.0), on Monday and Tuesday: last week's headline, workouts, PRs and streak, with "See
/// recap" and, where the phone can share a picture, "Share" (the recap's share image). Closing it keeps it closed for
/// that week.
/// </summary>
public partial class RecapHomeCardViewModel(RecapWeek week, Action open, Func<Task> close,
    Func<byte[], string, Task>? share = null, bool imperial = false) : ObservableObject
{
    public string Kicker { get; } = $"LAST WEEK · {WeeklyRecap.ShortRangeText(week.Monday)}";
    /// <summary>Last week's headline: "this week" reads "last week" here (0.29 declutter H7).</summary>
    public string Headline { get; } = week.Headline.Replace("this week", "last week", StringComparison.Ordinal);
    public string Workouts { get; } = WeeklyRecap.RingText(week.Ring);
    public string WorkoutsLabel { get; } = week.Ring.AllVacation ? "on vacation" : "workouts";
    public string PrsText { get; } = week.Prs.Count.ToString(CultureInfo.InvariantCulture);
    public string PrsLabel { get; } = week.Prs.Count == 1 ? "PR" : "PRs";
    public string StreakText { get; } = week.Streak.ToString(CultureInfo.InvariantCulture);
    public bool HasStreak { get; } = week.Streak > 0;
    public bool CanShare { get; } = share is not null;

    [ObservableProperty] public partial string? ShareError { get; set; }

    /// <summary>Draws the image; the tests swap it for a fake (rendering needs the UI).</summary>
    public Func<RecapShareImage, byte[]> RenderImage { get; set; } = RecapImageView.RenderPng;

    [RelayCommand] private void Open() => open();
    [RelayCommand] private Task CloseAsync() => close();

    [RelayCommand]
    private async Task ShareAsync()
    {
        if (share is null) return;
        try
        {
            var image = RecapShareImage.From(week, RecapViewModel.HasMuscleMap, imperial);
            await share(RenderImage(image), image.FileName);
            ShareError = null;
        }
        catch (Exception)
        {
            ShareError = "Could not share your recap.";
        }
    }
}
