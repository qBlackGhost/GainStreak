using GymApp.App;
using GymApp.App.ViewModels;
using GymApp.Core;
using GymApp.Data.Models;
using GymApp.Services;
using GymApp.Social;
using Microsoft.Extensions.DependencyInjection;

namespace GymApp.Tests;

/// <summary>Phase 28: the friend page's view model, with the board, check-ins and badges faked and your own workouts
/// and badges in a test database.</summary>
public class FriendPageViewModelTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly BadgeService _badges;
    private readonly FriendService _friends;
    private readonly SessionService _session = new();
    private readonly int _me, _ana, _gym, _otherGym;
    private readonly DateOnly _today = AppClock.Today;

    private LeaderboardView? _week, _all;
    private readonly List<FriendCheckIn> _checkIns = [];
    private FriendBadges? _theirBadges;

    public FriendPageViewModelTests()
    {
        _badges = new BadgeService(_db);
        _friends = new FriendService(new LocalSocialStore(_db));
        _me = _db.AddUser("alice");
        _ana = _db.AddUser("ana");
        using (var db = _db.CreateDbContext())
        {
            _session.SignIn(db.Users.Single(u => u.Id == _me));
            db.Friendships.Add(new Friendship
            {
                UserAId = Math.Min(_me, _ana), UserBId = Math.Max(_me, _ana), RequestedById = _me,
                Status = FriendshipStatus.Accepted, CreatedAt = new DateTime(2026, 10, 12, 12, 0, 0, DateTimeKind.Utc),
            });
            var city = new City { OsmType = OsmElementType.Relation, OsmId = 1, Name = "Timișoara", DisplayName = "Timișoara" };
            db.Cities.Add(city);
            db.SaveChanges();
            var gym = new Gym { CityId = city.Id, Name = "World Class", OsmType = OsmElementType.Node, OsmId = 11 };
            var other = new Gym { CityId = city.Id, Name = "18GYM", OsmType = OsmElementType.Node, OsmId = 12 };
            db.Gyms.AddRange(gym, other);
            db.SaveChanges();
            (_gym, _otherGym) = (gym.Id, other.Id);
        }
        Board(you: (240, 1820, 9), ana: (310, 2960, 6));
        _theirBadges = new FriendBadges(_ana, [], null);
    }

    public void Dispose() => _db.Dispose();

    private sealed class FakeBoard(FriendPageViewModelTests t) : ILeaderboardService
    {
        public Task<LeaderboardView?> GetAsync(int userId, LeaderboardPeriod period, DateOnly? today = null) =>
            Task.FromResult(period == LeaderboardPeriod.AllTime ? t._all : t._week);
    }

    private sealed class FakeCheckIns(FriendPageViewModelTests t) : IFriendCheckInSource
    {
        public Task<IReadOnlyList<FriendCheckIn>> GetFriendGymCheckInsAsync(int userId, DateOnly since) =>
            Task.FromResult<IReadOnlyList<FriendCheckIn>>(t._checkIns.Where(c => c.Date >= since).ToList());
    }

    private sealed class FakeShare(FriendPageViewModelTests t) : IBadgeShareService
    {
        public Task<FriendBadges?> GetFriendBadgesAsync(int userId, int friendId) => Task.FromResult(t._theirBadges);
        public Task<int?> GetAcceptedInvitesAsync(int userId) => Task.FromResult<int?>(0);
    }

    /// <summary>The board: (points this week, total points, streak) for you and ana.</summary>
    private void Board((int Week, int Total, int Streak) you, (int Week, int Total, int Streak) ana, bool stale = false)
    {
        LeaderboardRow Row(int id, string name, int points, int total, int streak, bool isYou) =>
            new(1, id, name, points, LevelCalculator.For(total), streak, isYou);
        _week = new LeaderboardView(LeaderboardPeriod.ThisWeek, _today, _today,
            [Row(_ana, "ana", ana.Week, ana.Total, ana.Streak, false), Row(_me, "alice", you.Week, you.Total, you.Streak, true)])
            { IsStale = stale, FetchedAt = stale ? DateTime.UtcNow.AddHours(-1) : DateTime.UtcNow };
        _all = new LeaderboardView(LeaderboardPeriod.AllTime, _today, _today,
            [Row(_ana, "ana", ana.Total, ana.Total, ana.Streak, false), Row(_me, "alice", you.Total, you.Total, you.Streak, true)])
            { IsStale = stale, FetchedAt = _week.FetchedAt };
    }

    private void CheckIn(int daysAgo, int gymId, string name) =>
        _checkIns.Add(new FriendCheckIn(_ana, "ana", gymId, name, null, null, null, null, null, false, _today.AddDays(-daysAgo)));

    private void Workout(int daysAgo, int gymId)
    {
        using var db = _db.CreateDbContext();
        db.WorkoutLogs.Add(new WorkoutLog { UserId = _me, Date = _today.AddDays(-daysAgo), GymId = gymId });
        db.SaveChanges();
    }

    private FriendPageViewModel New() =>
        new(new FriendPageService(new FakeBoard(this), new FakeCheckIns(this), _db), new FakeShare(this), _badges, _friends,
            _session, () => null!, new ReportUserDialogViewModel(_friends, new LocalUserReportService(), _session));

    private async Task<FriendPageViewModel> OpenAsync()
    {
        var vm = New();
        await vm.LoadAsync(_ana, "ana");
        return vm;
    }

    private static SharedBadge Earned(string id, int tier = 0) => new(id, tier, new(2026, 10, 1));

    [Fact] public async Task YouVsThem_TheHigherNumberIsAhead_AndATieIsPlain()
    {
        await _badges.AwardAsync(_me, "explorer", 0);
        _theirBadges = new FriendBadges(_ana, [Earned("explorer"), Earned("century", 1), Earned("streak", 2)], null);
        var vm = await OpenAsync();

        Assert.True(vm.IsLoaded);
        Assert.Equal(new[] { "Points this week", "Total points", "Level", "Streak", "Badges" }, vm.Lines.Select(l => l.Label));
        var week = vm.Lines[0];
        Assert.Equal(("240", "310"), (week.You, week.Them));
        Assert.True(week.TheyAhead);
        Assert.False(week.YouAhead);
        Assert.Equal(("1,820", "2,960"), (vm.Lines[1].You, vm.Lines[1].Them));
        Assert.True(vm.Lines[1].TheyAhead);

        var level = vm.Lines[2];
        Assert.Equal(LevelCalculator.For(1820).Number == LevelCalculator.For(2960).Number,
            !level.YouAhead && !level.TheyAhead);
        Assert.Equal(LevelCalculator.For(1820).Name, level.YouNote);
        Assert.Equal(LevelCalculator.For(2960).Name, level.TheyNote);

        var streak = vm.Lines[3];
        Assert.True(streak.IsStreak);
        Assert.True(streak.YouAhead);
        Assert.False(streak.TheyAhead);

        var badges = vm.Lines[4];
        Assert.Equal(("1", "3"), (badges.You, badges.Them));
        Assert.True(badges.TheyAhead);
        Assert.Equal("You vs ana", vm.VsTitle);
    }

    [Fact] public void ACompareLine_WithATie_OrAnUnknownSide_HighlightsNothing()
    {
        var tie = FriendCompareLine.Of("Level", 5, 5);
        Assert.False(tie.YouAhead || tie.TheyAhead);
        var unknown = FriendCompareLine.Of("Badges", 19, null);
        Assert.Equal("–", unknown.Them);
        Assert.False(unknown.YouAhead || unknown.TheyAhead);
    }

    [Fact] public async Task TheHeader_HasLevelSinceAndTheFeaturedBadge()
    {
        _theirBadges = new FriendBadges(_ana, [Earned("streak", 2)], "streak");
        var vm = await OpenAsync();

        Assert.Equal("ana", vm.Username);
        Assert.Equal(LevelCalculator.For(2960).Number, vm.Level);
        Assert.Equal(LevelCalculator.For(2960).Name, vm.LevelName);
        Assert.StartsWith("Friends since ", vm.SinceText);
        Assert.Equal("streak", vm.Featured!.Id);
        Assert.Null(vm.StaleNotice);
    }

    [Fact] public async Task NoCheckIns_OneCardSaysSo_InsteadOfTheTwoGymSections()
    {
        var vm = await OpenAsync();

        Assert.True(vm.HasNoCheckIns);
        Assert.False(vm.HasCheckIns);
        Assert.False(vm.HasNoTogether);
        Assert.Contains("shares gym check-ins", vm.NoCheckInsText);
        Assert.Contains("last 30 days", vm.NoCheckInsText);
    }

    [Fact] public async Task SharesCheckIns_ButNoSharedDay_SaysWhatWillAppear_AndListsTheirGyms()
    {
        CheckIn(1, _gym, "World Class");
        Workout(2, _gym);   // a different day
        var vm = await OpenAsync();

        Assert.True(vm.HasCheckIns);
        Assert.False(vm.HasTogether);
        Assert.True(vm.HasNoTogether);
        Assert.False(vm.HasNoCheckIns);
        Assert.Single(vm.Visits);
        Assert.Equal("ana's check-ins", vm.VisitsNote);
    }

    [Fact] public async Task TrainedTogether_CountsDays_NewestFirst_WithTheDayOnly()
    {
        CheckIn(0, _gym, "World Class");
        CheckIn(2, _otherGym, "18GYM");
        CheckIn(5, _gym, "World Class");
        Workout(0, _gym);
        Workout(2, _otherGym);
        Workout(5, _otherGym);   // not the same gym that day
        var vm = await OpenAsync();

        Assert.True(vm.HasTogether);
        Assert.Equal("2", vm.TogetherCountText);
        Assert.Equal("days at the same gym", vm.TogetherNote);
        Assert.Equal(new[] { new FriendDayRow("Today", "World Class"), new FriendDayRow(FriendPageViewModel.DayText(_today.AddDays(-2), _today), "18GYM") },
            vm.Together);
        Assert.Equal(3, vm.Visits.Count);
        Assert.Equal("Today", vm.Visits[0].Day);
    }

    [Fact] public void TheDay_IsTodayOrTheWeekdayAndDate_NeverATime()
    {
        var today = new DateOnly(2026, 12, 9);
        Assert.Equal("Today", FriendPageViewModel.DayText(today, today));
        Assert.Equal("Mon 7 Dec", FriendPageViewModel.DayText(new(2026, 12, 7), today));
        Assert.Equal("Sat 21 Nov", FriendPageViewModel.DayText(new(2026, 11, 21), today));
    }

    [Fact] public async Task BadgesNotShared_ShowADash_AndNoSeeAll()
    {
        await _badges.AwardAsync(_me, "explorer", 0);
        var vm = await OpenAsync();

        Assert.Equal("–", vm.Lines[4].Them);
        Assert.False(vm.Lines[4].YouAhead);
        Assert.False(vm.HasBadges);
        Assert.True(vm.HasNoBadges);
        Assert.False(vm.CanSeeAllBadges);
        Assert.Equal("ana's badges aren't shown: none yet, or not shared.", vm.BadgesNote);
        Assert.Null(vm.Featured);
    }

    [Fact] public async Task Badges_ShowTheFirstRow_InCommon_AndSeeAllWhenThereAreMore()
    {
        await _badges.AwardAsync(_me, "explorer", 0);
        _theirBadges = new FriendBadges(_ana, [Earned("explorer"), Earned("century", 1), Earned("streak", 2), Earned("night-owl")], null);
        var vm = await OpenAsync();

        Assert.Equal(FriendPageViewModel.TileCount, vm.BadgeTiles.Count);
        Assert.Equal("4", vm.BadgeCountText);
        Assert.Equal(" · 1 in common", vm.BadgeCommonText);
        Assert.True(vm.CanSeeAllBadges);

        _theirBadges = new FriendBadges(_ana, [Earned("explorer")], null);
        var few = await OpenAsync();
        Assert.Single(few.BadgeTiles);
        Assert.False(few.CanSeeAllBadges);
    }

    [Fact] public async Task NotOnTheBoard_SaysSo_InsteadOfABlankPage()
    {
        _week = _all = null;   // offline with nothing saved
        var vm = await OpenAsync();

        Assert.True(vm.IsMissing);
        Assert.False(vm.IsLoaded);
        Assert.False(vm.IsLoading);
        Assert.Contains("ana", vm.MissingText);
        Assert.False(vm.HasNoCheckIns);   // the empty cards stay hidden too
        Assert.False(vm.HasNoBadges);
    }

    [Fact] public async Task Offline_ShowsTheUsualLine()
    {
        Board(you: (240, 1820, 9), ana: (310, 2960, 6), stale: true);
        var vm = await OpenAsync();

        Assert.True(vm.IsLoaded);
        Assert.StartsWith("You're offline. Last updated", vm.StaleNotice);
    }

    [Fact] public async Task Remove_AsksFirst_ThenRemovesTheFriend()
    {
        var vm = await OpenAsync();
        Assert.Equal("Remove friend", vm.RemoveLabel);

        await vm.RemoveCommand.ExecuteAsync(null);
        Assert.True(vm.IsConfirmingRemove);
        Assert.Equal("Confirm remove", vm.RemoveLabel);
        Assert.Single(await _friends.GetFriendsAsync(_me));   // nothing yet

        vm.CancelRemoveCommand.Execute(null);
        Assert.False(vm.IsConfirmingRemove);

        await vm.RemoveCommand.ExecuteAsync(null);
        await vm.RemoveCommand.ExecuteAsync(null);
        Assert.Empty(await _friends.GetFriendsAsync(_me));
        Assert.True(vm.IsRemoved);
        Assert.Null(vm.Error);
    }

    [Fact] public async Task Back_ClosesTheReportFirst()
    {
        var vm = await OpenAsync();
        vm.OpenReportCommand.Execute(null);
        Assert.True(vm.Report.IsOpen);
        Assert.Equal("ana", vm.Report.Username);

        Assert.True(vm.CloseOnBack());
        Assert.False(vm.Report.IsOpen);
        Assert.False(vm.CloseOnBack());
    }
}

/// <summary>Phase 28 through the shell, in the TestBench's local mode on a phone: Your friends' row and the
/// leaderboard open the page, back returns to Friends, and removing a friend there goes back to Friends.</summary>
[Collection(DataDirectoryCollection.Name)]
public sealed class FriendPageNavigationTests : IAsyncLifetime
{
    private readonly TempDataDirectory _data = new();
    private ServiceProvider _sp = null!;
    private int _bob;

    public async Task InitializeAsync()
    {
        _sp = AppServices.Create(localSocial: true, new FakePlatform { HasBadges = true }).BuildServiceProvider();
        Assert.Null(await AppStartup.PrepareAsync(_sp, localSocial: true));
        var accounts = _sp.GetRequiredService<IAccountService>();
        Assert.True((await accounts.RegisterAsync("bob", "bob@example.com", "correct horse 1")).Success);
        _bob = _sp.GetRequiredService<SessionService>().CurrentUser!.Id;
        await accounts.LogOutAsync();
        Assert.True((await accounts.RegisterAsync("alice", "alice@example.com", "correct horse 1")).Success);
        var alice = _sp.GetRequiredService<SessionService>().CurrentUser!.Id;
        var friends = _sp.GetRequiredService<IFriendService>();
        Assert.True((await friends.SendRequestAsync(alice, _bob)).Success);
        Assert.True((await friends.AcceptAsync(_bob, alice)).Success);
    }

    public async Task DisposeAsync()
    {
        await _sp.DisposeAsync();
        _data.Dispose();
    }

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 300 && !done(); i++) await Task.Delay(10);
        Assert.True(done());
    }

    private async Task<(MainViewModel Shell, FriendsViewModel Friends)> FriendsAsync()
    {
        var shell = _sp.GetRequiredService<MainViewModel>();
        shell.ShowFriends();
        var friends = Assert.IsType<FriendsViewModel>(shell.Current);
        await Until(() => friends.Friends.Count == 1 && friends.Board.Count == 2);
        return (shell, friends);
    }

    [Fact] public async Task TheRow_OpensThePage_AndBackReturnsToFriends()
    {
        var (shell, friends) = await FriendsAsync();
        var row = friends.Friends.Single();
        Assert.True(row.CanOpenPage);
        Assert.False(row.IsDesktopRow);
        if (friends.TogetherLoad is { } load) await load;
        Assert.Equal(0, row.TogetherCount);
        Assert.Equal($"Level {LevelCalculator.For(0).Number} · {LevelCalculator.For(0).Name}", row.Line);

        row.OpenCommand.Execute(null);
        var page = Assert.IsType<FriendPageViewModel>(shell.Current);
        Assert.Equal(AppTab.Friends, shell.SelectedTab);
        await Until(() => !page.IsLoading);
        Assert.True(page.IsLoaded);
        Assert.Equal("bob", page.Username);

        Assert.True(shell.GoBack());
        Assert.IsType<FriendsViewModel>(shell.Current);
    }

    [Fact] public async Task YourFriends_IsOneFoldedRow_AndTheCountersWaitForTheLimit()
    {
        var (_, friends) = await FriendsAsync();
        Assert.Equal("1", friends.FriendsCountNumber);
        Assert.False(friends.ShowFriendsList);   // 0.29 (F1): folded on the phones
        friends.ToggleFriendsListCommand.Execute(null);
        Assert.True(friends.ShowFriendsList);
        friends.ToggleFriendsListCommand.Execute(null);
        Assert.False(friends.ShowFriendsList);
        // 0.29 (F2): "1 / 50 friends" and "0 / 20 sent" only near the limit
        Assert.False(friends.ShowFriendCount);
        Assert.False(friends.ShowSentCount);
        Assert.Equal((40, 15), (FriendsViewModel.FriendCountShownFrom, FriendsViewModel.SentCountShownFrom));
    }

    [Fact] public async Task TheLeaderboard_OpensAFriendsPage_AndYourOwnRowYourBadges()
    {
        var (shell, friends) = await FriendsAsync();
        friends.Board.Single(r => !r.IsYou).OpenCommand.Execute(null);
        Assert.IsType<FriendPageViewModel>(shell.Current);

        Assert.True(shell.GoBack());
        friends = Assert.IsType<FriendsViewModel>(shell.Current);
        await Until(() => friends.Board.Count == 2);
        friends.Board.Single(r => r.IsYou).OpenCommand.Execute(null);
        Assert.IsType<BadgesViewModel>(shell.Current);
    }

    [Fact] public async Task RemovingOnThePage_GoesBackToFriends_WithANotice()
    {
        var (shell, friends) = await FriendsAsync();
        friends.Friends.Single().OpenCommand.Execute(null);
        var page = Assert.IsType<FriendPageViewModel>(shell.Current);
        await Until(() => !page.IsLoading);

        await page.RemoveCommand.ExecuteAsync(null);
        await page.RemoveCommand.ExecuteAsync(null);

        var after = Assert.IsType<FriendsViewModel>(shell.Current);
        Assert.Equal("bob was removed from your friends.", after.Notice);
        await Until(() => after.HasNoFriends);
        Assert.Empty(after.Friends);
    }

    [Fact] public async Task SeeAllBadges_OpensTheFriendBadgesScreen()
    {
        var (shell, friends) = await FriendsAsync();
        friends.Friends.Single().OpenCommand.Execute(null);
        var page = Assert.IsType<FriendPageViewModel>(shell.Current);
        await Until(() => !page.IsLoading);

        page.SeeAllBadgesCommand.Execute(null);
        Assert.IsType<FriendBadgesViewModel>(shell.Current);
        Assert.True(shell.GoBack());
        Assert.IsType<FriendPageViewModel>(shell.Current);
    }
}

/// <summary>Phase 28: the phone row's one line under the name.</summary>
public class FriendRowLineTests
{
    [Fact] public void TheLine_IsTheLevel_ThenTrainedTogether_OrTheLevelsName()
    {
        var level = LevelCalculator.For(2960);
        var board = new LeaderboardRow(1, 7, "alex", 310, level, 6, false);
        var row = new FriendRowViewModel(new Friend(7, "alex", new DateTime(2026, 10, 5, 12, 0, 0, DateTimeKind.Utc)), board, null!);

        Assert.Equal($"Level {level.Number} · {level.Name}", row.Line);
        Assert.False(row.HasTogether);

        row.TogetherCount = 3;
        Assert.True(row.HasTogether);
        Assert.Equal($"Level {level.Number} ·", row.LineText);
        Assert.Equal("Trained together 3×", row.TogetherText);
        Assert.Equal($"Level {level.Number} · Trained together 3×", row.Line);

        var notOnBoard = new FriendRowViewModel(new Friend(8, "mira", new DateTime(2026, 11, 5, 12, 0, 0, DateTimeKind.Utc)), null, null!);
        Assert.Equal("Friends since Nov 2026", notOnBoard.Line);
        notOnBoard.TogetherCount = 1;
        Assert.Equal("Trained together 1×", notOnBoard.Line);
    }
}
