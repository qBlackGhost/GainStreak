using GymApp.App;
using GymApp.App.ViewModels;
using GymApp.Data;
using GymApp.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GymApp.Tests;

/// <summary>The startup the phones run behind the splash (16c): database, backfill and restore off the UI thread, then
/// the shell on the right screen. Run in the TestBench's local mode, which needs no server.</summary>
[Collection(DataDirectoryCollection.Name)]
public sealed class AppStartupTests
{
    private static ServiceProvider Build() => AppServices.Create(localSocial: true, new FakePlatform()).BuildServiceProvider();

    [Fact] public async Task FirstStart_OpensTheDatabase_AndShowsLogin()
    {
        using var data = new TempDataDirectory();
        await using var sp = Build();

        Assert.Null(await Task.Run(() => AppStartup.PrepareAsync(sp, localSocial: true)));
        Assert.IsType<LoginViewModel>(sp.GetRequiredService<MainViewModel>().Current);
    }

    [Fact] public async Task Restart_WithASavedSession_ShowsHome()
    {
        using var data = new TempDataDirectory();
        await using (var first = Build())
        {
            Assert.Null(await AppStartup.PrepareAsync(first, localSocial: true));
            Assert.True((await first.GetRequiredService<IAccountService>().RegisterAsync("alice", "alice@example.com", "correct horse 1")).Success);
        }

        await using var restarted = Build();
        Assert.Null(await Task.Run(() => AppStartup.PrepareAsync(restarted, localSocial: true)));
        Assert.True(restarted.GetRequiredService<SessionService>().IsLoggedIn);
        Assert.IsNotType<LoginViewModel>(restarted.GetRequiredService<MainViewModel>().Current);
    }

    [Fact] public async Task DataThatCantOpen_GivesTheMessage_AndLogsIt()
    {
        using var data = new TempDataDirectory();
        Directory.CreateDirectory(Path.Combine(data.Path, "gymapp.db"));   // a folder where the database file goes
        await using var sp = Build();

        var error = await AppStartup.PrepareAsync(sp, localSocial: true);

        Assert.NotNull(error);
        Assert.Contains("couldn't open its data", error);
        Assert.Contains(data.Path, error);
        Assert.Contains("Startup", File.ReadAllText(Path.Combine(data.Path, ErrorLog.FileName)));
    }

    [Fact] public async Task ALeftoverMigrationLock_DoesNotKeepTheAppFromStarting()
    {
        using var data = new TempDataDirectory();
        await using (var first = Build())
        {
            Assert.Null(await AppStartup.PrepareAsync(first, localSocial: true));
            // What a killed process leaves behind: EF's lock row, never released
            await using var db = await first.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
            await db.Database.ExecuteSqlRawAsync(
                "CREATE TABLE IF NOT EXISTS \"__EFMigrationsLock\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK___EFMigrationsLock\" PRIMARY KEY, \"Timestamp\" TEXT NOT NULL)");
            await db.Database.ExecuteSqlRawAsync("DELETE FROM \"__EFMigrationsLock\"");
            await db.Database.ExecuteSqlRawAsync("INSERT INTO \"__EFMigrationsLock\" (\"Id\", \"Timestamp\") VALUES (1, '2026-12-04 16:34:39.7096986+00:00')");
            Assert.Equal(1, await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS \"Value\" FROM \"__EFMigrationsLock\"").SingleAsync());
        }

        await using var second = Build();
        var start = Task.Run(() => AppStartup.PrepareAsync(second, localSocial: true));
        // Without the fix this never finishes: MigrateAsync waits for the lock for good
        var finished = await Task.WhenAny(start, Task.Delay(TimeSpan.FromSeconds(60)));
        Assert.Same(start, finished);
        Assert.Null(await start);
    }
}
