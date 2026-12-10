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
using GymApp.Social;

namespace GymApp.App.ViewModels;

/// <summary>One line of "You vs alex": your value, the label, theirs. The higher number is green (AccentInk); a tie,
/// or a side that isn't known ("–"), stays plain. <see cref="YouNote"/> / <see cref="TheyNote"/>: the level's name in
/// small type after the number.</summary>
public sealed record FriendCompareLine(string Label, string You, string Them, bool YouAhead, bool TheyAhead,
    string? YouNote = null, string? TheyNote = null, bool IsStreak = false)
{
    public bool HasYouNote => YouNote is not null;
    public bool HasTheyNote => TheyNote is not null;
    public bool IsPlain => !IsStreak;

    public static FriendCompareLine Of(string label, long you, long? them, Func<long, string>? format = null,
        string? youNote = null, string? theyNote = null, bool isStreak = false)
    {
        format ??= n => n.ToString("N0", CultureInfo.InvariantCulture);
        return new FriendCompareLine(label, format(you), them is { } t ? format(t) : "–",
            them is { } a && you > a, them is { } b && b > you, youNote, theyNote, isStreak);
    }
}

/// <summary>A day and a gym: a day you trained together, or one of the friend's check-ins.</summary>
public sealed record FriendDayRow(string Day, string Gym);

/// <summary>
/// A friend's page (Phase 28, backlog 8; phones only): who they are, you and them side by side, the days in the last
/// 30 you trained at the same gym, the gyms they checked in at lately and their badges, with Remove friend and Report at
/// the bottom. Opened from the leaderboard and Your friends, in place of the friend badges screen, which stays one tap
/// away under "See all badges". Reads only what the app already has (<see cref="FriendPageService"/>); offline, the
/// cached copy under the usual line. Never a time of day.
/// </summary>
public partial class FriendPageViewModel : ViewModelBase, IClosesOnBack
{
    /// <summary>The badge tiles shown on the page: the grid's first row.</summary>
    public const int TileCount = 3;

    private readonly FriendPageService _pages;
    private readonly IBadgeShareService _share;
    private readonly BadgeService _badges;
    private readonly IFriendService _friends;
    private readonly SessionService _session;
    private readonly Func<MainViewModel> _shell;
    private string? _featuredRaw;

    public FriendPageViewModel(FriendPageService pages, IBadgeShareService share, BadgeService badges, IFriendService friends,
        SessionService session, Func<MainViewModel> shell, ReportUserDialogViewModel report)
    {
        _pages = pages;
        _share = share;
        _badges = badges;
        _friends = friends;
        _session = session;
        _shell = shell;
        Report = report;
    }

    /// <summary>Back closes the report popup first.</summary>
    public bool CloseOnBack()
    {
        if (!Report.IsOpen) return false;
        Report.IsOpen = false;
        return true;
    }

    public ReportUserDialogViewModel Report { get; }

    public int FriendId { get; private set; }

    // ===== The header =====

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Initials), nameof(VsTitle), nameof(VisitsNote))]
    public partial string Username { get; private set; } = "";

    public string Initials => ViewModels.Initials.Of(Username);
    [ObservableProperty] public partial string? Avatar { get; private set; }
    [ObservableProperty] public partial int Level { get; private set; }
    [ObservableProperty] public partial string LevelName { get; private set; } = "";
    /// <summary>"Friends since Oct 2026"; null when the friend list couldn't be read.</summary>
    [ObservableProperty] public partial string? SinceText { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFeatured))]
    public partial FeaturedLook? Featured { get; private set; }

    public bool HasFeatured => Featured is not null;

    // ===== You vs them =====

    public string VsTitle => $"You vs {Username}";
    [ObservableProperty] public partial string YouInitials { get; private set; } = "";
    [ObservableProperty] public partial string? YouAvatar { get; private set; }
    [ObservableProperty] public partial int YouLevel { get; private set; }
    public ObservableCollection<FriendCompareLine> Lines { get; } = [];

    // ===== Trained together and Gyms lately =====

    public ObservableCollection<FriendDayRow> Together { get; } = [];
    public ObservableCollection<FriendDayRow> Visits { get; } = [];

    /// <summary>The friend shares check-ins and has some in the last 30 days: "Trained together" and "Gyms lately". Not
    /// sharing and no check-ins look the same from here, so one card says both (<see cref="NoCheckInsText"/>).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoCheckIns), nameof(HasNoTogether))]
    public partial bool HasCheckIns { get; private set; }

    public bool HasNoCheckIns => IsLoaded && !HasCheckIns;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoTogether))]
    public partial bool HasTogether { get; private set; }

    /// <summary>They share check-ins, but no day at the same gym yet.</summary>
    public bool HasNoTogether => HasCheckIns && !HasTogether;

    [ObservableProperty] public partial string TogetherCountText { get; private set; } = "";
    [ObservableProperty] public partial string TogetherNote { get; private set; } = "";
    public string NoTogetherText => $"When you and {Username} check in at the same gym on the same day, it shows up here.";
    public string NoCheckInsText =>
        $"Days you train at the same gym, and the gyms {Username} visits, show up here when {Username} shares gym check-ins and has trained in the last 30 days.";
    public string VisitsNote => $"{Username}'s check-ins";

    // ===== Badges =====

    public ObservableCollection<FriendBadgeTile> BadgeTiles { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoBadges))]
    public partial bool HasBadges { get; private set; }

    public bool HasNoBadges => IsLoaded && !HasBadges;
    [ObservableProperty] public partial string BadgeCountText { get; private set; } = "";
    [ObservableProperty] public partial string BadgeCommonText { get; private set; } = "";
    /// <summary>Why there are no tiles: "dan's badges aren't shown: none yet, or not shared.", or that they couldn't load.</summary>
    [ObservableProperty] public partial string BadgesNote { get; private set; } = "";
    /// <summary>"See all badges": only when there's more than the first row.</summary>
    [ObservableProperty] public partial bool CanSeeAllBadges { get; private set; }

    // ===== State =====

    [ObservableProperty] public partial bool IsLoading { get; private set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoCheckIns), nameof(HasNoBadges))]
    public partial bool IsLoaded { get; private set; }

    /// <summary>Nothing to show: not on your board (no longer a friend) or nothing saved while offline.</summary>
    [ObservableProperty] public partial bool IsMissing { get; private set; }
    [ObservableProperty] public partial string MissingText { get; private set; } = "";

    /// <summary>"You're offline. Last updated 14:05."</summary>
    [ObservableProperty] public partial string? StaleNotice { get; private set; }
    [ObservableProperty] public partial string? Notice { get; private set; }
    [ObservableProperty] public partial string? Error { get; private set; }

    // ===== Loading =====

    public async Task LoadAsync(int friendId, string username)
    {
        FriendId = friendId;
        Username = username;
        OnPropertyChanged(nameof(NoTogetherText));
        OnPropertyChanged(nameof(NoCheckInsText));
        if (_session.CurrentUser is not { } user) { IsLoading = false; return; }
        YouInitials = ViewModels.Initials.Of(user.Username);
        try
        {
            var today = AppClock.Today;
            FriendPage? page;
            try { page = await _pages.GetAsync(user.Id, friendId, today); }
            catch (Exception) { page = null; }
            if (page is null)
            {
                IsMissing = true;
                MissingText = $"Nothing to show for {username}. They may not be your friend any more, or their page hasn't been saved yet: it shows when you're online.";
                return;
            }

            StaleNotice = StaleText.For(page);
            var friendAll = page.FriendAllTime;
            Avatar = friendAll.Avatar ?? page.FriendThisWeek.Avatar;
            Level = friendAll.Level.Number;
            LevelName = friendAll.Level.Name;
            _featuredRaw = friendAll.FeaturedBadge ?? page.FriendThisWeek.FeaturedBadge;
            YouAvatar = page.YouAllTime.Avatar ?? page.YouThisWeek.Avatar;
            YouLevel = page.YouAllTime.Level.Number;

            ShowGyms(page, today);
            await LoadSinceAsync(user.Id, friendId);
            var (yourBadges, theirBadges) = await LoadBadgesAsync(user.Id, friendId, username, today);

            Lines.Clear();
            Lines.Add(FriendCompareLine.Of("Points this week", page.YouThisWeek.Points, page.FriendThisWeek.Points));
            Lines.Add(FriendCompareLine.Of("Total points", page.YouAllTime.Points, friendAll.Points));
            Lines.Add(FriendCompareLine.Of("Level", page.YouAllTime.Level.Number, friendAll.Level.Number,
                n => n.ToString(CultureInfo.InvariantCulture), page.YouAllTime.Level.Name, friendAll.Level.Name));
            Lines.Add(FriendCompareLine.Of("Streak", page.YouThisWeek.CurrentStreak, page.FriendThisWeek.CurrentStreak,
                n => n.ToString(CultureInfo.InvariantCulture), isStreak: true));
            Lines.Add(FriendCompareLine.Of("Badges", yourBadges, theirBadges, n => n.ToString(CultureInfo.InvariantCulture)));
            IsLoaded = true;
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void ShowGyms(FriendPage page, DateOnly today)
    {
        Together.Clear();
        foreach (var s in page.Together) Together.Add(new FriendDayRow(DayText(s.Date, today), s.GymName));
        Visits.Clear();
        foreach (var c in page.Visits) Visits.Add(new FriendDayRow(DayText(c.Date, today), c.GymName));
        HasCheckIns = Visits.Count > 0 || Together.Count > 0;
        HasTogether = Together.Count > 0;
        TogetherCountText = Together.Count.ToString(CultureInfo.InvariantCulture);
        TogetherNote = Together.Count == 1 ? "day at the same gym" : "days at the same gym";
    }

    /// <summary>"Today", else "Mon 7 Dec" (the mockup's day; never a time).</summary>
    public static string DayText(DateOnly date, DateOnly today) =>
        date == today ? "Today" : date.ToString("ddd d MMM", CultureInfo.InvariantCulture);

    private async Task LoadSinceAsync(int me, int friendId)
    {
        try
        {
            var friend = (await _friends.GetFriendsAsync(me)).FirstOrDefault(f => f.UserId == friendId);
            SinceText = friend is null ? null
                : $"Friends since {friend.Since.ToLocalTime().ToString("MMM yyyy", CultureInfo.InvariantCulture)}";
        }
        catch (Exception)
        {
            SinceText = null;   // a nicety: the page works without it
        }
    }

    /// <summary>The badge card and the featured badge. Returns your count and theirs (null when not known: "–").</summary>
    private async Task<(long Yours, long? Theirs)> LoadBadgesAsync(int me, int friendId, string username, DateOnly today)
    {
        Dictionary<string, BadgeProgress> mine = [];
        long yours = 0;
        FriendBadges? theirs = null;
        var imperial = false;
        try
        {
            imperial = (await _badges.GetSettingsAsync(me)).Imperial;
            var progress = await _badges.GetProgressAsync(me, today);
            mine = progress.ToDictionary(p => p.Id);
            yours = BadgeItems.From(progress, imperial, today).Count(i => i.IsEarned);
            theirs = await _share.GetFriendBadgesAsync(me, friendId);
        }
        catch (Exception)
        {
            theirs = null;
        }

        Featured = FriendBadgesViewModel.FeaturedOf(_featuredRaw, theirs, mine);
        BadgeTiles.Clear();
        List<FriendBadgeTile> tiles = theirs is null ? [] : FriendBadgesViewModel.Tiles(theirs, mine, imperial, today);
        HasBadges = tiles.Count > 0;
        CanSeeAllBadges = tiles.Count > TileCount;
        foreach (var t in tiles.Take(TileCount)) BadgeTiles.Add(t);
        BadgeCountText = tiles.Count.ToString(CultureInfo.InvariantCulture);
        BadgeCommonText = $" · {tiles.Count(t => t.Both)} in common";
        BadgesNote = theirs is null
            ? $"Couldn't load {username}'s badges. Check your connection and try again."
            : $"{username}'s badges aren't shown: none yet, or not shared.";
        return (yours, HasBadges ? tiles.Count : null);
    }

    // ===== Actions =====

    [RelayCommand] private void Back() => _shell()?.GoBack();

    /// <summary>Today's friend badges screen: the grid with All / Both have / Only alex.</summary>
    [RelayCommand]
    private void SeeAllBadges() => _shell()?.ShowFriendBadges(FriendId, Username, Avatar, Level, _featuredRaw);

    [RelayCommand] private void OpenBadge(FriendBadgeTile tile) => _shell()?.OpenBadgeDetail(tile.Item);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RemoveLabel))]
    public partial bool IsConfirmingRemove { get; set; }

    public string RemoveLabel => IsConfirmingRemove ? "Confirm remove" : "Remove friend";

    /// <summary>Set once the friend is removed (the page is about to close).</summary>
    public bool IsRemoved { get; private set; }

    /// <summary>Tap once: "Confirm remove". Tap again: removed, and back to Friends, which loads again and says so.</summary>
    [RelayCommand]
    private async Task RemoveAsync()
    {
        if (!IsConfirmingRemove) { IsConfirmingRemove = true; return; }
        if (_session.CurrentUser?.Id is not { } me) return;
        try
        {
            var r = await _friends.RemoveAsync(me, FriendId);
            if (!r.Success)
            {
                Error = r.Error ?? "Something went wrong. Try again.";
                IsConfirmingRemove = false;
                return;
            }
        }
        catch (Exception)
        {
            Error = "Something went wrong. Try again.";
            IsConfirmingRemove = false;
            return;
        }
        IsRemoved = true;
        _shell()?.ShowFriends($"{Username} was removed from your friends.");
    }

    [RelayCommand] private void CancelRemove() => IsConfirmingRemove = false;

    /// <summary>The report popup, over this page. Blocking them closes the page: back to Friends with the notice.</summary>
    [RelayCommand]
    private void OpenReport() => Report.Open(FriendId, Username, async notice =>
    {
        var stillFriends = true;
        if (_session.CurrentUser?.Id is { } me)
        {
            try { stillFriends = (await _friends.GetFriendsAsync(me)).Any(f => f.UserId == FriendId); }
            catch (Exception) { }
        }
        if (stillFriends)
        {
            Error = null;
            Notice = notice;
        }
        else _shell()?.ShowFriends(notice);
    });
}
