using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using GymApp.Client;
using GymApp.Data;
using GymApp.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GymApp.App;

/// <summary>
/// What runs before the app shows: the database, the one-time points backfill, the server sync wiring and the session
/// restore. Safe off the UI thread, which is where the phones run it (behind the splash, so iOS sees a first frame in
/// time); the desktop runs it before its window opens.
/// </summary>
public static class AppStartup
{
    /// <summary>
    /// EF Core 9+ takes a lock row in <c>__EFMigrationsLock</c> for every <c>MigrateAsync</c>, even with nothing to apply,
    /// and SQLite has no session lock to release it if the process dies: the row stays and every later start waits for
    /// it forever (the app sits on its splash). A phone is killed mid-start easily (swiped away, out of memory, an
    /// update), so the lock is dropped first; EF recreates the table. This app's database is opened by one copy of the
    /// app at a time, so no live migration is lost.
    /// </summary>
    public static Task ClearStaleMigrationLockAsync(AppDbContext db) =>
        db.Database.ExecuteSqlRawAsync("DROP TABLE IF EXISTS \"__EFMigrationsLock\"");

    /// <summary>
    /// The database's stamp for this build's migrations (0.28.0, backlog 10): a number from the GymApp.Data assembly's
    /// build id, which changes whenever its migrations do. Kept in the database file itself (SQLite's user_version),
    /// so a file put back from an older version is migrated as usual. Never 0, SQLite's value for "not set".
    /// </summary>
    public static int SchemaStamp { get; } = ComputeSchemaStamp();

    private static int ComputeSchemaStamp()
    {
        var stamp = BitConverter.ToInt32(typeof(AppDbContext).Assembly.ManifestModule.ModuleVersionId.ToByteArray(), 0);
        return stamp == 0 ? 1 : stamp;
    }

    /// <summary>Brings the database up to date, skipping EF's migration check when the file
    /// already carries this build's <see cref="SchemaStamp"/>. The stamp is written only after a migration finished.</summary>
    public static async Task MigrateIfNeededAsync(AppDbContext db)
    {
        if (await ReadStampAsync(db) == SchemaStamp) return;
        await ClearStaleMigrationLockAsync(db);
        await db.Database.MigrateAsync();
        // A literal int: PRAGMA takes no parameters
        await db.Database.ExecuteSqlRawAsync("PRAGMA user_version = " + SchemaStamp.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>A plain SQLite command rather than an EF query: EF's first query sets up its query pipeline, which
    /// costs seconds on Android and isn't needed to read one number.</summary>
    public static async Task<int> ReadStampAsync(AppDbContext db)
    {
        await db.Database.OpenConnectionAsync();
        try
        {
            await using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = "PRAGMA user_version";
            return Convert.ToInt32(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    /// <summary>EF's one-off setup (its service provider, the compiled model, the first query's pipeline) costs 1-4 s on
    /// the phones and used to start only after the splash. The heads call this from their first line of app code, so
    /// it overlaps Avalonia's own start instead of following it. Reads only; any failure is left for
    /// <see cref="PrepareAsync"/> to meet and report in its own try block.</summary>
    public static void WarmUpDatabaseInBackground(string dataDirectory)
    {
        AppDbContext.DataDirectory = dataDirectory;
        _ = Task.Run(async () =>
        {
            try
            {
                await using var db = new AppDbContext();
                // The same query as PointsService.BackfillAllAsync, so its translation is cached for it
                await db.Users.Where(u => !u.PointsBackfilled).Select(u => u.Id).ToListAsync();
            }
            catch
            {
                // A missing table on a first install, for one: the migration comes next
            }
            StartupTrace.Mark("ef warm-up");
        });
    }

    /// <returns>Null when the app is ready, or the message to show instead of it. The cause is in errors.log.</returns>
    public static async Task<string?> PrepareAsync(IServiceProvider services, bool localSocial, bool waitForServer = true)
    {
        var log = services.GetRequiredService<ErrorLog>();
        var platform = services.GetRequiredService<IPlatform>();
        try
        {
            await using (var db = await services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync())
            {
                StartupTrace.Mark("db context");
                await MigrateIfNeededAsync(db);
                StartupTrace.Mark("migrate");
            }

            // One-time points rebuild for users from before the ledger existed
            await services.GetRequiredService<PointsService>().BackfillAllAsync();
            StartupTrace.Mark("points backfill");
        }
        catch (Exception e)
        {
            // The data can't be opened (locked, corrupt, read-only...): say so instead of crashing with nothing on screen
            log.Write(e, "Startup");
            return "GainStreak couldn't open its data, so it can't start. The details were saved to errors.log in " +
                   $"{platform.DataDirectory}. Close any other copy of GainStreak and try again.";
        }

        try
        {
            if (!localSocial)
            {
                // Upload what's waiting at sign-in and restore, when a request gets through after being offline,
                // and every 15 minutes (the window or app coming to the front is wired by GymApplication)
                var api = services.GetRequiredService<SocialApiClient>();
                var sync = services.GetRequiredService<SocialSync>();
                var session = services.GetRequiredService<SessionService>();
                session.Changed += () => { if (session.IsLoggedIn) sync.RequestSync(); };
                api.BackOnline += (_, _) => sync.RequestSync();
                sync.StartTimer();
            }

            // Stays signed in until logging out; offline it uses the cached account. The phones don't wait for the
            // server (0.28.0): GymApplication asks it once the app is on screen
            var accounts = services.GetRequiredService<IAccountService>();
            if (waitForServer) await accounts.RestoreAsync();
            else await accounts.RestoreWithoutWaitingAsync();
            StartupTrace.Mark("sign-in restore");
            return null;
        }
        catch (InvalidOperationException e) when (e.Message.Contains(ServerAddress.EnvironmentVariable))
        {
            // A release build with no (or no https) server address
            log.Write(e, "Startup");
            return $"GainStreak can't reach its server: {e.Message}";
        }
    }
}
