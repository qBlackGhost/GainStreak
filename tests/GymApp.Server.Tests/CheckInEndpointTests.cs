using System.Net;
using System.Net.Http.Json;
using GymApp.Contracts;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Server.Tests;

public class CheckInEndpointTests : ServerTest
{
    private static readonly DateOnly Today = new(2026, 10, 14);

    public CheckInEndpointTests(PostgresFixture postgres) : base(postgres) =>
        Clock.Fixed = new DateTimeOffset(Today.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);

    private static CheckInRequest OsmGym(string name = "World Class", long id = 101) =>
        new(OsmType.Way, id, name, OsmType.Relation, 7, "Timișoara", 45.75, 21.23);

    private static CheckInRequest CustomGym(string name = "Garage gym") =>
        new(null, null, name, OsmType.Relation, 7, "Timișoara", 45.70, 21.20);

    private static Task<HttpResponseMessage> PutAsync(SignedIn user, DateOnly date, CheckInRequest gym) =>
        user.Client.PutAsJsonAsync($"/v1/me/checkins/{date:yyyy-MM-dd}", gym, ApiFormat.Json);

    private static async Task PutOkAsync(SignedIn user, DateOnly date, CheckInRequest gym) =>
        Assert.Equal(HttpStatusCode.NoContent, (await PutAsync(user, date, gym)).StatusCode);

    private static async Task ShareAsync(SignedIn user, bool share) =>
        Assert.Equal(HttpStatusCode.NoContent,
            (await user.Client.PutAsJsonAsync("/v1/me/sharing", new SharingRequest(share))).StatusCode);

    private static async Task<List<FriendCheckInResponse>> FriendsCheckInsAsync(SignedIn user, DateOnly since) =>
        (await user.Client.GetFromJsonAsync<List<FriendCheckInResponse>>($"/v1/friends/checkins?since={since:yyyy-MM-dd}", ApiFormat.Json))!;

    private static DatedCheckInRequest Dated(DateOnly date, CheckInRequest g) =>
        new(date, g.GymOsmType, g.GymOsmId, g.GymName, g.CityOsmType, g.CityOsmId, g.CityName, g.Latitude, g.Longitude);

    private static Task<HttpResponseMessage> ReplaceAsync(SignedIn user, params DatedCheckInRequest[] checkIns) =>
        user.Client.PutAsJsonAsync("/v1/me/checkins", new CheckInsUploadRequest(checkIns), ApiFormat.Json);

    private static async Task ReplaceOkAsync(SignedIn user, params DatedCheckInRequest[] checkIns) =>
        Assert.Equal(HttpStatusCode.NoContent, (await ReplaceAsync(user, checkIns)).StatusCode);

    [Fact] public async Task AnOsmTypeThatIsJustANumber_Is400_NotAServerError()
    {
        var alice = await SignUpAsync("alice");
        await ShareAsync(alice, true);
        var body = new StringContent(
            """{"gymOsmType":99,"gymOsmId":101,"gymName":"World Class","cityOsmType":99,"cityOsmId":7,"cityName":"Timișoara","latitude":45.75,"longitude":21.23}""",
            System.Text.Encoding.UTF8, "application/json");

        var response = await alice.Client.PutAsync($"/v1/me/checkins/{Today:yyyy-MM-dd}", body);

        Assert.Equal("Unknown OSM type.", await ProblemAsync(response, HttpStatusCode.BadRequest));
    }

    private async Task<List<(DateOnly Date, string Gym)>> StoredAsync()
    {
        await using var db = Db();
        return (await db.CheckIns.OrderByDescending(c => c.Date).ToListAsync()).Select(c => (c.Date, c.GymName)).ToList();
    }

    private static async Task MakeFriendsAsync(SignedIn a, SignedIn b)
    {
        Assert.Equal(HttpStatusCode.OK, (await a.Client.PostAsync($"/v1/friends/{b.User.Id}/request", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await b.Client.PostAsync($"/v1/friends/{a.User.Id}/accept", null)).StatusCode);
    }

    private async Task<(SignedIn Alice, SignedIn Bob)> FriendsAsync()
    {
        var alice = await SignUpAsync("alice");
        var bob = await SignUpAsync("bob");
        await MakeFriendsAsync(alice, bob);
        return (alice, bob);
    }

    [Fact] public async Task Shared_FriendSeesGymAndDay()
    {
        var (alice, bob) = await FriendsAsync();
        await ShareAsync(bob, true);
        await PutOkAsync(bob, Today, OsmGym());

        var c = Assert.Single(await FriendsCheckInsAsync(alice, Today.AddDays(-7)));
        Assert.Equal(new FriendCheckInResponse(bob.User.Id, "bob", Today, OsmType.Way, 101, "World Class",
            OsmType.Relation, 7, "Timișoara", 45.75, 21.23), c);
        Assert.True((await alice.Client.GetFromJsonAsync<MeResponse>("/v1/me"))!.ShareGymCheckIns is null);
        Assert.True((await bob.Client.GetFromJsonAsync<MeResponse>("/v1/me"))!.ShareGymCheckIns);
    }

    // 0.28.0: a gym added by the override layer has a negative id of the server's own (type Node). A check-in there,
    // one at a time or in a whole upload, is stored and a friend gets it back with the gym's position, like any gym
    [Fact] public async Task AnAddedGym_WithANegativeId_IsAnOsmGymLikeAnyOther()
    {
        var (alice, bob) = await FriendsAsync();
        await ShareAsync(bob, true);
        var added = new CheckInRequest(OsmType.Node, -1, "Gym One 2", OsmType.Relation, 7, "Timișoara", 45.72862, 21.23306);
        await PutOkAsync(bob, Today, added);
        await ReplaceOkAsync(bob, Dated(Today.AddDays(-1), added), Dated(Today, added));

        var got = await FriendsCheckInsAsync(alice, Today.AddDays(-7));
        Assert.Equal(2, got.Count);
        Assert.All(got, c => Assert.Equal((OsmType.Node, -1L, "Gym One 2", 45.72862, 21.23306),
            (c.GymOsmType!.Value, c.GymOsmId!.Value, c.GymName, c.Latitude!.Value, c.Longitude!.Value)));
    }

    [Theory]
    [InlineData(null)]    // never asked
    [InlineData(false)]
    public async Task NotSharing_PutIs403_AndNothingIsStored(bool? share)
    {
        var (_, bob) = await FriendsAsync();
        if (share is { } s) await ShareAsync(bob, s);

        var response = await PutAsync(bob, Today, OsmGym());
        Assert.Equal("Turn on sharing gym check-ins first.", await ProblemAsync(response, HttpStatusCode.Forbidden));
        await using var db = Db();
        Assert.Empty(await db.CheckIns.ToListAsync());
    }

    [Fact] public async Task TurningSharingOff_DeletesEveryCheckIn()
    {
        var (alice, bob) = await FriendsAsync();
        await ShareAsync(bob, true);
        await PutOkAsync(bob, Today, OsmGym());
        await PutOkAsync(bob, Today.AddDays(-1), OsmGym());

        await ShareAsync(bob, false);

        Assert.Empty(await FriendsCheckInsAsync(alice, Today.AddDays(-7)));
        await using var db = Db();
        Assert.Empty(await db.CheckIns.ToListAsync());
    }

    [Fact] public async Task CustomGym_CoordinatesAreDropped()
    {
        var (alice, bob) = await FriendsAsync();
        await ShareAsync(bob, true);
        await PutOkAsync(bob, Today, CustomGym());

        await using (var db = Db())
        {
            var row = await db.CheckIns.SingleAsync();
            Assert.Equal((null, null), (row.Latitude, row.Longitude));
        }
        var c = Assert.Single(await FriendsCheckInsAsync(alice, Today));
        Assert.Equal(("Garage gym", null, null, null), (c.GymName, c.GymOsmId, c.Latitude, c.Longitude));
    }

    [Fact] public async Task NonFriendsAndPendingFriends_SeeNothing()
    {
        var alice = await SignUpAsync("alice");
        var bob = await SignUpAsync("bob");
        var stranger = await SignUpAsync("stranger");
        await ShareAsync(alice, true);
        await PutOkAsync(alice, Today, OsmGym());
        Assert.Equal(HttpStatusCode.OK, (await alice.Client.PostAsync($"/v1/friends/{bob.User.Id}/request", null)).StatusCode);

        Assert.Empty(await FriendsCheckInsAsync(bob, Today.AddDays(-7)));
        Assert.Empty(await FriendsCheckInsAsync(stranger, Today.AddDays(-7)));
        Assert.Empty(await FriendsCheckInsAsync(alice, Today.AddDays(-7)));   // not your own either
    }

    [Fact] public async Task ThirtyDayWindow_Holds_WhateverSinceSays()
    {
        var (alice, bob) = await FriendsAsync();
        await ShareAsync(bob, true);
        await PutOkAsync(bob, Today.AddDays(-29), OsmGym("Inside"));
        await PutOkAsync(bob, Today.AddDays(-30), OsmGym("Outside"));
        await PutOkAsync(bob, Today.AddDays(-3), OsmGym("Recent"));

        Assert.Equal(["Recent", "Inside"], (await FriendsCheckInsAsync(alice, Today.AddDays(-365))).Select(c => c.GymName));
        Assert.Equal(["Recent"], (await FriendsCheckInsAsync(alice, Today.AddDays(-3))).Select(c => c.GymName));
    }

    [Fact] public async Task Undo_DeletesTheRow()
    {
        var (alice, bob) = await FriendsAsync();
        await ShareAsync(bob, true);
        await PutOkAsync(bob, Today, OsmGym());

        Assert.Equal(HttpStatusCode.NoContent, (await bob.Client.DeleteAsync($"/v1/me/checkins/{Today:yyyy-MM-dd}")).StatusCode);
        Assert.Empty(await FriendsCheckInsAsync(alice, Today));
        // Undoing again is fine
        Assert.Equal(HttpStatusCode.NoContent, (await bob.Client.DeleteAsync($"/v1/me/checkins/{Today:yyyy-MM-dd}")).StatusCode);
    }

    [Fact] public async Task SameDayAgain_ReplacesTheGym()
    {
        var (alice, bob) = await FriendsAsync();
        await ShareAsync(bob, true);
        await PutOkAsync(bob, Today, OsmGym("First"));
        await PutOkAsync(bob, Today, OsmGym("Second", 202));

        var c = Assert.Single(await FriendsCheckInsAsync(alice, Today));
        Assert.Equal(("Second", 202L), (c.GymName, c.GymOsmId));
    }

    [Fact] public async Task FutureDates_BeyondTheAllowance_AreRefused()
    {
        var (_, bob) = await FriendsAsync();
        await ShareAsync(bob, true);

        await PutOkAsync(bob, Today.AddDays(2), OsmGym());
        var response = await PutAsync(bob, Today.AddDays(3), OsmGym());
        Assert.Equal("A check-in can't be in the future.", await ProblemAsync(response, HttpStatusCode.BadRequest));
    }

    [Fact] public async Task BadRequests_Are400()
    {
        var (alice, bob) = await FriendsAsync();
        await ShareAsync(bob, true);

        async Task<string?> Put(string date, CheckInRequest gym) =>
            await ProblemAsync(await bob.Client.PutAsJsonAsync($"/v1/me/checkins/{date}", gym, ApiFormat.Json), HttpStatusCode.BadRequest);

        Assert.Equal("Send the date as yyyy-MM-dd.", await Put("14-10-2026", OsmGym()));
        Assert.Equal("Send the gym's name.", await Put("2026-10-14", OsmGym(" ")));
        Assert.Equal("Send both the gym's OSM type and id, or neither for a custom gym.",
            await Put("2026-10-14", OsmGym() with { GymOsmId = null }));
        Assert.Equal("Send both coordinates, or neither.", await Put("2026-10-14", OsmGym() with { Longitude = null }));
        Assert.Equal("Those coordinates aren't on the map.", await Put("2026-10-14", OsmGym() with { Latitude = 91 }));
        Assert.Equal("Send since as yyyy-MM-dd.",
            await ProblemAsync(await alice.Client.GetAsync("/v1/friends/checkins"), HttpStatusCode.BadRequest));
    }

    [Fact] public async Task Cleanup_DeletesCheckInsOlderThan31Days()
    {
        var (_, bob) = await FriendsAsync();
        await ShareAsync(bob, true);
        await PutOkAsync(bob, Today.AddDays(-31), OsmGym("Kept"));
        await PutOkAsync(bob, Today.AddDays(-32), OsmGym("Deleted"));

        await using var db = Db();
        Assert.Equal(1, await CheckInCleanup.RunAsync(db, Clock));
        Assert.Equal("Kept", (await db.CheckIns.SingleAsync()).GymName);
    }

    [Fact] public async Task Uploads_RunTheCleanup_AtMostOnceADay()
    {
        var (_, bob) = await FriendsAsync();
        await ShareAsync(bob, true);
        // The first upload's pass runs before its own write, so this old row stays until the next pass
        await PutOkAsync(bob, Today.AddDays(-40), OsmGym("Old"));
        await PutOkAsync(bob, Today, OsmGym("Today"));
        Assert.Equal(2, await CheckInCount());

        Clock.Fixed = Clock.Fixed!.Value.AddDays(1);
        await PutOkAsync(bob, Today, OsmGym("Today again"));

        Assert.Equal(1, await CheckInCount());
    }

    private async Task<int> CheckInCount()
    {
        await using var db = Db();
        return await db.CheckIns.CountAsync();
    }

    [Fact] public async Task DeletingTheAccount_RemovesItsCheckIns()
    {
        var (_, bob) = await FriendsAsync();
        await ShareAsync(bob, true);
        await PutOkAsync(bob, Today, OsmGym());

        var delete = new HttpRequestMessage(HttpMethod.Delete, "/v1/me") { Content = JsonContent.Create(new DeleteAccountRequest(DefaultPassword)) };
        Assert.Equal(HttpStatusCode.NoContent, (await bob.Client.SendAsync(delete)).StatusCode);

        await using var db = Db();
        Assert.Empty(await db.CheckIns.ToListAsync());
    }

    // --- Bulk replace ---

    [Fact] public async Task Replace_ReplacesEveryOlderRow()
    {
        var (alice, bob) = await FriendsAsync();
        await ShareAsync(bob, true);
        await PutOkAsync(bob, Today.AddDays(-5), OsmGym("Old"));
        await PutOkAsync(bob, Today, OsmGym("Also old"));

        await ReplaceOkAsync(bob, Dated(Today, OsmGym("New", 202)), Dated(Today.AddDays(-2), OsmGym("Newer list")));

        Assert.Equal([(Today, "New"), (Today.AddDays(-2), "Newer list")], await StoredAsync());
        Assert.Equal(["New", "Newer list"], (await FriendsCheckInsAsync(alice, Today.AddDays(-7))).Select(c => c.GymName));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    public async Task Replace_NotSharing_Is403_AndNothingIsStored(bool? share)
    {
        var (_, bob) = await FriendsAsync();
        if (share is { } s) await ShareAsync(bob, s);

        var response = await ReplaceAsync(bob, Dated(Today, OsmGym()));
        Assert.Equal("Turn on sharing gym check-ins first.", await ProblemAsync(response, HttpStatusCode.Forbidden));
        Assert.Empty(await StoredAsync());
    }

    [Fact] public async Task Replace_CustomGym_CoordinatesAreDropped()
    {
        var (_, bob) = await FriendsAsync();
        await ShareAsync(bob, true);

        await ReplaceOkAsync(bob, Dated(Today, CustomGym()), Dated(Today.AddDays(-1), OsmGym()));

        await using var db = Db();
        var rows = await db.CheckIns.OrderByDescending(c => c.Date).ToListAsync();
        Assert.Equal((null, null, null), (rows[0].GymOsmId, rows[0].Latitude, rows[0].Longitude));
        Assert.Equal((45.75, 21.23), (rows[1].Latitude, rows[1].Longitude));
    }

    [Fact] public async Task Replace_RepeatedDate_Is400_AndKeepsTheOldRows()
    {
        var (_, bob) = await FriendsAsync();
        await ShareAsync(bob, true);
        await PutOkAsync(bob, Today, OsmGym("Kept"));

        var response = await ReplaceAsync(bob, Dated(Today.AddDays(-1), OsmGym("A")), Dated(Today.AddDays(-1), OsmGym("B")));
        Assert.Equal("Each date can only be sent once.", await ProblemAsync(response, HttpStatusCode.BadRequest));
        Assert.Equal([(Today, "Kept")], await StoredAsync());
    }

    [Fact] public async Task Replace_MoreThan31Entries_Is400()
    {
        var (_, bob) = await FriendsAsync();
        await ShareAsync(bob, true);

        var entries = Enumerable.Range(0, 32).Select(i => Dated(Today.AddDays(-i), OsmGym())).ToArray();
        Assert.Equal("Send at most 31 check-ins.", await ProblemAsync(await ReplaceAsync(bob, entries), HttpStatusCode.BadRequest));
        await ReplaceOkAsync(bob, entries[..31]);
    }

    [Fact] public async Task Replace_OldEntries_AreDroppedNotRefused()
    {
        var (_, bob) = await FriendsAsync();
        await ShareAsync(bob, true);

        await ReplaceOkAsync(bob,
            Dated(Today.AddDays(-31), OsmGym("Kept")),
            Dated(Today.AddDays(-32), OsmGym("Dropped")),
            Dated(Today.AddDays(-90), OsmGym("Dropped too")));

        Assert.Equal([(Today.AddDays(-31), "Kept")], await StoredAsync());
    }

    [Fact] public async Task Replace_FutureDates_BeyondTheAllowance_AreRefused()
    {
        var (_, bob) = await FriendsAsync();
        await ShareAsync(bob, true);

        await ReplaceOkAsync(bob, Dated(Today.AddDays(2), OsmGym()));
        var response = await ReplaceAsync(bob, Dated(Today, OsmGym()), Dated(Today.AddDays(3), OsmGym()));
        Assert.Equal("A check-in can't be in the future.", await ProblemAsync(response, HttpStatusCode.BadRequest));
        Assert.Equal([(Today.AddDays(2), "World Class")], await StoredAsync());
    }

    [Fact] public async Task Replace_BadEntry_Is400_NamingItsDate()
    {
        var (_, bob) = await FriendsAsync();
        await ShareAsync(bob, true);

        var response = await ReplaceAsync(bob, Dated(Today, OsmGym()), Dated(Today.AddDays(-1), OsmGym() with { Latitude = 91 }));
        Assert.Equal("2026-10-13: Those coordinates aren't on the map.", await ProblemAsync(response, HttpStatusCode.BadRequest));
        Assert.Empty(await StoredAsync());
    }

    [Fact] public async Task Replace_EmptyList_ClearsEverything()
    {
        var (_, bob) = await FriendsAsync();
        await ShareAsync(bob, true);
        await PutOkAsync(bob, Today, OsmGym());
        await PutOkAsync(bob, Today.AddDays(-1), OsmGym());

        await ReplaceOkAsync(bob);

        Assert.Empty(await StoredAsync());
    }
}
