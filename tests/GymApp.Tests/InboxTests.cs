using GymApp.App.ViewModels;
using GymApp.Services;
using GymApp.Social;

namespace GymApp.Tests;

public class InboxTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "gymapp-inbox-" + Guid.NewGuid().ToString("N"));
    private readonly SessionService _session = new();
    private readonly FriendService _friends;
    private readonly InboxService _inbox;
    private readonly int _alice, _bob, _cara;

    public InboxTests()
    {
        _alice = _db.AddUser("alice");
        _bob = _db.AddUser("bob");
        _cara = _db.AddUser("cara");
        using (var db = _db.CreateDbContext()) _session.SignIn(db.Users.Single(u => u.Id == _alice));
        _friends = new FriendService(new LocalSocialStore(_db));
        _inbox = new InboxService(() => [new FriendRequestInboxSource(_friends)], new InboxStore(_dir), _session);
    }

    public void Dispose()
    {
        _db.Dispose();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private InboxViewModel NewViewModel() => new(_inbox, _friends, _session, () => null!, new LocalShareService(), null!, null!,
        new ReportUserDialogViewModel(_friends, new LocalUserReportService(), _session));

    [Fact] public async Task BlockingFromAnInboxRow_RemovesTheRequest_AndSaysSo()
    {
        await _friends.SendRequestAsync(_bob, _alice);
        var vm = NewViewModel();
        await vm.LoadAsync();

        var row = Assert.IsType<FriendRequestRowViewModel>(Assert.Single(vm.Rows));
        row.ReportCommand.Execute(null);
        Assert.True(vm.Report.IsOpen);
        Assert.Equal("Report or block bob", vm.Report.Title);
        await vm.Report.BlockOnlyCommand.ExecuteAsync(null);   // asks first
        Assert.True(vm.Report.IsOpen);
        await vm.Report.BlockOnlyCommand.ExecuteAsync(null);

        Assert.False(vm.Report.IsOpen);
        Assert.Equal("bob is blocked.", vm.Notice);
        Assert.Empty(vm.Rows);
        Assert.Equal("bob", Assert.Single(await _friends.GetBlockedAsync(_alice)).Username);
    }

    [Fact] public void Back_ClosesTheReportPopupFirst()
    {
        var vm = NewViewModel();
        vm.Report.Open(_bob, "bob", _ => Task.CompletedTask);

        Assert.True(vm.CloseOnBack());
        Assert.False(vm.Report.IsOpen);
        Assert.False(vm.CloseOnBack());
    }

    [Fact] public async Task IncomingRequests_AreNewUntilMarkedRead_AndTheBadgeFollows()
    {
        await _friends.SendRequestAsync(_bob, _alice);
        await _friends.SendRequestAsync(_alice, _cara);   // sent by alice: stays on Friends, not in her inbox
        var badge = 0;
        _inbox.UnreadChanged += () => badge = _inbox.UnreadCount;

        var view = await _inbox.GetAsync(_alice);

        var item = Assert.IsType<FriendRequestItem>(Assert.Single(view.Items));
        Assert.Equal(("bob", true), (item.FromUsername, item.IsNew));
        Assert.Equal(1, badge);

        _inbox.MarkAllRead(_alice, view);
        Assert.Equal(0, badge);
        Assert.False((await _inbox.GetAsync(_alice)).Items.Single().IsNew);   // remembered across loads
    }

    [Fact] public async Task ViewModel_AnEmptyInbox_IsEmpty_AndARequestEndsThat()
    {
        var vm = NewViewModel();
        await vm.LoadAsync();
        Assert.True(vm.IsEmpty);   // 0.29 (I1): the phones hide the subtitle, Mark all read and the tabs
        Assert.True(vm.IsCaughtUp);
        vm.FilterIndex = 1;
        Assert.Equal("Friend requests, and splits and workouts your friends share, show up here.", vm.EmptyText);

        await _friends.SendRequestAsync(_bob, _alice);
        await vm.LoadAsync();
        Assert.False(vm.IsEmpty);
    }

    [Fact] public async Task ViewModel_Accept_MakesFriends_AndLeavesAnEarlierLine()
    {
        await _friends.SendRequestAsync(_bob, _alice);
        var vm = NewViewModel();
        await vm.LoadAsync();
        Assert.Equal("1 thing waiting · 1 new", vm.Subtitle);
        Assert.Equal("Requests 1", vm.RequestsLabel);

        await ((FriendRequestRowViewModel)vm.Rows.Single()).AcceptCommand.ExecuteAsync(null);

        Assert.Equal("bob", Assert.Single(await _friends.GetFriendsAsync(_alice)).Username);
        Assert.Empty(vm.Rows);
        Assert.True(vm.IsCaughtUp);
        Assert.Equal("You're now friends with bob", Assert.Single(vm.History).Text);
        Assert.Equal("Nothing waiting", vm.Subtitle);
        Assert.False(vm.IsEmpty);   // the earlier line keeps the tabs
        Assert.Equal(0, _inbox.UnreadCount);
    }

    [Fact] public async Task ViewModel_Decline_RemovesTheRequest_WithoutAnEarlierLine()
    {
        await _friends.SendRequestAsync(_bob, _alice);
        var vm = NewViewModel();
        await vm.LoadAsync();

        await ((FriendRequestRowViewModel)vm.Rows.Single()).DeclineCommand.ExecuteAsync(null);

        Assert.Empty((await _friends.GetRequestsAsync(_alice)).Incoming);
        Assert.Empty(vm.Rows);
        Assert.False(vm.HasHistory);
    }

    [Fact] public async Task ViewModel_Filters_AndMarkAllRead()
    {
        await _friends.SendRequestAsync(_bob, _alice);
        await _friends.SendRequestAsync(_cara, _alice);
        var vm = NewViewModel();
        await vm.LoadAsync();
        Assert.Equal(["cara", "bob"], vm.Rows.Select(r => r.Username));   // newest first

        vm.ShowWorkoutsCommand.Execute(null);
        Assert.Equal((true, true), (vm.IsWorkouts, vm.IsCaughtUp));
        Assert.Equal("Splits and workouts your friends share with you show up here.", vm.EmptyText);

        vm.ShowRequestsCommand.Execute(null);
        Assert.Equal(2, vm.Rows.Count);

        Assert.True(vm.MarkAllReadCommand.CanExecute(null));
        vm.MarkAllReadCommand.Execute(null);
        Assert.All(vm.Rows, r => Assert.False(r.IsNew));
        Assert.Equal("2 things waiting", vm.Subtitle);
        Assert.False(vm.MarkAllReadCommand.CanExecute(null));
    }

    [Fact] public void Store_KeepsTheNewestHistory_AndDropsOldLines()
    {
        var store = new InboxStore(_dir);
        var now = new DateTime(2026, 10, 22, 12, 0, 0, DateTimeKind.Utc);
        store.AddHistory(_alice, new InboxHistoryEntry(InboxKind.FriendRequest, "old", now.AddDays(-31)));
        for (var i = 0; i < InboxStore.MaxHistory + 2; i++)
            store.AddHistory(_alice, new InboxHistoryEntry(InboxKind.FriendRequest, $"line {i}", now.AddMinutes(i)));

        var history = store.History(_alice, now.AddHours(1));

        Assert.Equal(InboxStore.MaxHistory, history.Count);
        Assert.Equal("line 21", history[0].Text);
        Assert.DoesNotContain(history, h => h.Text == "old");
        Assert.Empty(store.History(_bob, now));   // per user
    }

    [Fact] public void Time_ReadsLikeTheDesign()
    {
        var now = new DateTime(2026, 10, 22, 15, 0, 0, DateTimeKind.Local);
        string Ago(TimeSpan back) => InboxTime.Ago(now.Subtract(back).ToUniversalTime(), now);

        Assert.Equal("Just now", Ago(TimeSpan.FromSeconds(20)));
        Assert.Equal("12 min ago", Ago(TimeSpan.FromMinutes(12)));
        Assert.Equal("2 h ago", Ago(TimeSpan.FromHours(2)));
        Assert.Equal("Yesterday", Ago(TimeSpan.FromHours(20)));
        Assert.Equal("Mon", Ago(TimeSpan.FromDays(3)));
        Assert.Equal("14 Oct", Ago(TimeSpan.FromDays(8)));
    }

    // The badge refresh (0.28.0, backlog section 9)

    /// <summary>A source that can go offline: then it answers from the cache, marked stale, or fails outright.</summary>
    private sealed class SwitchableSource(IInboxSource inner) : IInboxSource
    {
        public bool Offline { get; set; }
        public bool Throws { get; set; }
        public async Task<InboxBatch> GetAsync(int userId)
        {
            if (Throws) throw new HttpRequestException("no signal");
            var batch = await inner.GetAsync(userId);
            return Offline ? batch with { Items = [], IsStale = true } : batch;
        }
    }

    [Fact] public async Task Refresh_ShowsTheCount_WithoutOpeningTheInbox_AndMarksNothingSeen()
    {
        await _friends.SendRequestAsync(_bob, _alice);
        await _friends.SendRequestAsync(_cara, _alice);

        await _inbox.RefreshUnreadAsync(_alice);

        Assert.Equal(2, _inbox.UnreadCount);
        Assert.All((await _inbox.GetAsync(_alice)).Items, i => Assert.True(i.IsNew));
    }

    [Fact] public async Task Refresh_Offline_KeepsTheLastNumber()
    {
        var source = new SwitchableSource(new FriendRequestInboxSource(_friends));
        var inbox = new InboxService(() => [source], new InboxStore(_dir), _session);
        await _friends.SendRequestAsync(_bob, _alice);
        await inbox.RefreshUnreadAsync(_alice);
        Assert.Equal(1, inbox.UnreadCount);

        source.Offline = true;
        await inbox.RefreshUnreadAsync(_alice);
        Assert.Equal(1, inbox.UnreadCount);

        source.Offline = false;
        source.Throws = true;
        await inbox.RefreshUnreadAsync(_alice);
        Assert.Equal(1, inbox.UnreadCount);
    }

    [Fact] public async Task Refresh_AfterMarkAllRead_IsZero()
    {
        await _friends.SendRequestAsync(_bob, _alice);
        await _inbox.RefreshUnreadAsync(_alice);
        _inbox.MarkAllRead(_alice, await _inbox.GetAsync(_alice));

        await _inbox.RefreshUnreadAsync(_alice);
        Assert.Equal(0, _inbox.UnreadCount);
    }

    [Fact] public async Task Refresh_ForSomeoneWhoSignedOut_DoesntSetTheBadge()
    {
        await _friends.SendRequestAsync(_bob, _alice);
        _session.SignOut();
        await _inbox.RefreshUnreadAsync(_alice);
        Assert.Equal(0, _inbox.UnreadCount);
    }

    [Fact] public async Task SigningIn_RefreshesTheBadge()
    {
        await _friends.SendRequestAsync(_alice, _bob);
        var changed = new TaskCompletionSource();
        _inbox.UnreadChanged += () => { if (_inbox.UnreadCount == 1) changed.TrySetResult(); };

        using (var db = _db.CreateDbContext()) _session.SignIn(db.Users.Single(u => u.Id == _bob));

        await changed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, _inbox.UnreadCount);
    }

    /// <summary>The real clock, with every timer 600 times faster: a minute takes 100 ms.</summary>
    private sealed class FastTimers : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            System.CreateTimer(callback, state, dueTime / 600, period / 600);
    }

    [Fact] public async Task TheTimer_RefreshesEveryMinute_UntilStopped()
    {
        var inbox = new InboxService(() => [new FriendRequestInboxSource(_friends)], new InboxStore(_dir), _session, time: new FastTimers());
        var changed = new TaskCompletionSource();
        inbox.UnreadChanged += () => changed.TrySetResult();

        await _friends.SendRequestAsync(_bob, _alice);
        inbox.StartTimer();
        Assert.True(inbox.IsTimerRunning);
        await changed.Task.WaitAsync(TimeSpan.FromSeconds(5));   // nobody opened anything: the timer read it
        Assert.Equal(1, inbox.UnreadCount);

        inbox.StopTimer();
        Assert.False(inbox.IsTimerRunning);
    }
}
