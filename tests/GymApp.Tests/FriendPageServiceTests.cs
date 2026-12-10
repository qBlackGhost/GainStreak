using GymApp.Core;
using GymApp.Data.Models;
using GymApp.Services;
using GymApp.Social;

namespace GymApp.Tests;

public class FriendPageServiceTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 9);

    private readonly TestDb _db = new();
    private readonly FriendPageService _svc;
    private readonly int _me, _ana, _bob, _gym, _otherGym;

    public FriendPageServiceTests()
    {
        var store = new LocalSocialStore(_db);
        _svc = new FriendPageService(new LeaderboardService(store), store, _db);
        _me = _db.AddUser("me");
        _ana = _db.AddUser("ana");
        _bob = _db.AddUser("bob");
        var city = AddCity();
        _gym = AddGym("World Class", city);
        _otherGym = AddGym("18GYM", city);
        Friends(_me, _ana);
        Friends(_me, _bob);
        Share(_ana, true);
        Share(_bob, true);
    }

    public void Dispose() => _db.Dispose();

    private int AddCity()
    {
        using var db = _db.CreateDbContext();
        var c = new City { OsmType = OsmElementType.Relation, OsmId = 1, Name = "Timișoara", DisplayName = "Timișoara" };
        db.Cities.Add(c);
        db.SaveChanges();
        return c.Id;
    }

    private int AddGym(string name, int cityId, int? owner = null)
    {
        using var db = _db.CreateDbContext();
        var g = new Gym
        {
            CityId = cityId, Name = name, OwnerUserId = owner,
            OsmType = owner is null ? OsmElementType.Node : null, OsmId = owner is null ? Random.Shared.NextInt64(1, long.MaxValue) : null
        };
        db.Gyms.Add(g);
        db.SaveChanges();
        return g.Id;
    }

    private void Friends(int a, int b)
    {
        using var db = _db.CreateDbContext();
        db.Friendships.Add(new Friendship
            { UserAId = Math.Min(a, b), UserBId = Math.Max(a, b), RequestedById = a, Status = FriendshipStatus.Accepted });
        db.SaveChanges();
    }

    private void Share(int userId, bool share)
    {
        using var db = _db.CreateDbContext();
        var p = db.UserProfiles.FirstOrDefault(x => x.UserId == userId);
        if (p is null) db.UserProfiles.Add(p = new UserProfile { UserId = userId });
        p.ShareGymCheckIns = share;
        db.SaveChanges();
    }

    private void Log(int userId, int daysAgo, int? gymId)
    {
        using var db = _db.CreateDbContext();
        db.WorkoutLogs.Add(new WorkoutLog { UserId = userId, Date = Today.AddDays(-daysAgo), GymId = gymId });
        db.SaveChanges();
    }

    [Fact]
    public async Task SameGymSameDayCounts_NewestFirst()
    {
        Log(_me, 0, _gym); Log(_ana, 0, _gym);
        Log(_me, 5, _otherGym); Log(_ana, 5, _otherGym);

        var page = (await _svc.GetAsync(_me, _ana, Today))!;

        Assert.Equal([new SharedSession(Today, "World Class"), new SharedSession(Today.AddDays(-5), "18GYM")], page.Together);
        Assert.Equal(2, (await _svc.GetTogetherCountsAsync(_me, Today))[_ana]);
    }

    [Fact]
    public async Task OtherGymOrOtherDayDoesNotCount()
    {
        Log(_me, 0, _gym); Log(_ana, 0, _otherGym);
        Log(_me, 2, _gym); Log(_ana, 3, _gym);

        var page = (await _svc.GetAsync(_me, _ana, Today))!;

        Assert.Empty(page.Together);
        Assert.Equal(2, page.Visits.Count);
        Assert.Empty(await _svc.GetTogetherCountsAsync(_me, Today));
    }

    [Fact]
    public async Task OnlyTheFriendHasToShare()
    {
        Share(_me, false);
        Share(_bob, false);
        Log(_me, 1, _gym); Log(_ana, 1, _gym); Log(_bob, 1, _gym);

        var counts = await _svc.GetTogetherCountsAsync(_me, Today);

        Assert.Equal([_ana], counts.Keys);
        var bob = (await _svc.GetAsync(_me, _bob, Today))!;
        Assert.Empty(bob.Together);
        Assert.Empty(bob.Visits);
    }

    [Fact]
    public async Task OlderThanThirtyDaysIsLeftOut()
    {
        Log(_me, 29, _gym); Log(_ana, 29, _gym);
        Log(_me, 30, _gym); Log(_ana, 30, _gym);

        var page = (await _svc.GetAsync(_me, _ana, Today))!;

        Assert.Equal([Today.AddDays(-29)], page.Together.Select(t => t.Date));
        Assert.Single(page.Visits);
    }

    [Fact]
    public void CustomGymsNeverMatch()
    {
        var checkIn = new FriendCheckIn(7, "ana", 3, "Home gym", 1, "Timișoara", null, null, null, true, Today);

        Assert.Empty(TrainedTogether.ByFriend([new GymVisit(Today, 3)], [checkIn], Today));
    }

    [Fact]
    public async Task PageCarriesBothSidesOfTheBoard()
    {
        var page = (await _svc.GetAsync(_me, _ana, Today))!;

        Assert.True(page.YouThisWeek.IsYou);
        Assert.True(page.YouAllTime.IsYou);
        Assert.Equal("ana", page.FriendThisWeek.Username);
        Assert.Equal("ana", page.FriendAllTime.Username);
    }

    [Fact]
    public async Task NoPageForSomeoneWhoIsNotAFriend()
    {
        var stranger = _db.AddUser("carl");

        Assert.Null(await _svc.GetAsync(_me, stranger, Today));
        Assert.Null(await _svc.GetAsync(_me, _me, Today));
    }

    [Fact]
    public async Task BlockedFriendDisappears()
    {
        Log(_me, 0, _gym); Log(_ana, 0, _gym);
        await new FriendService(new LocalSocialStore(_db)).BlockAsync(_me, _ana);

        Assert.Null(await _svc.GetAsync(_me, _ana, Today));
        Assert.Empty(await _svc.GetTogetherCountsAsync(_me, Today));
    }
}
