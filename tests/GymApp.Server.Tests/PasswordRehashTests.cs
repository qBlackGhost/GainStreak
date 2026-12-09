using System.Net;
using System.Net.Http.Json;
using GymApp.Contracts;
using GymApp.Core;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Server.Tests;

public class PasswordRehashTests(PostgresFixture postgres) : ServerTest(postgres)
{
    private async Task<string> HashOfAsync(string username)
    {
        await using var db = Db();
        return (await db.Users.AsNoTracking().SingleAsync(u => u.Username == username)).PasswordHash;
    }

    private async Task SetHashAsync(string username, string hash)
    {
        await using var db = Db();
        await db.Users.Where(u => u.Username == username).ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordHash, hash));
    }

    private Task<HttpResponseMessage> LoginAsync(string login, string password) =>
        Client.PostAsJsonAsync("/v1/auth/login", new LoginRequest(login, password, "phone"), ApiFormat.Json);

    [Fact] public async Task NewUser_GetsTheCurrentIterations()
    {
        await SignUpAsync("newbie");
        Assert.StartsWith($"v1.{PasswordHasher.ServerIterations}.", await HashOfAsync("newbie"));
    }

    [Fact] public async Task OldHash_SignsIn_AndIsUpgraded()
    {
        await SignUpAsync("oldtimer");
        await SetHashAsync("oldtimer", PasswordHasher.Hash(DefaultPassword, 210_000));

        var response = await LoginAsync("oldtimer", DefaultPassword);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var hash = await HashOfAsync("oldtimer");
        Assert.StartsWith($"v1.{PasswordHasher.ServerIterations}.", hash);
        Assert.True(PasswordHasher.Verify(DefaultPassword, hash));
        // and signs in again on the new hash
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync("oldtimer", DefaultPassword)).StatusCode);
    }

    [Fact] public async Task WrongPassword_DoesNotUpgrade()
    {
        await SignUpAsync("oldtimer");
        var old = PasswordHasher.Hash(DefaultPassword, 210_000);
        await SetHashAsync("oldtimer", old);

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync("oldtimer", "wrong password")).StatusCode);

        Assert.Equal(old, await HashOfAsync("oldtimer"));
    }

    [Fact] public async Task UnknownFormat_IsRefusedCleanly_NotAServerError()
    {
        await SignUpAsync("odd");
        await SetHashAsync("odd", "v9.argon2id.AAAA.BBBB");

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync("odd", DefaultPassword)).StatusCode);
    }
}
