using GymApp.Client;
using GymApp.Contracts;
using GymApp.Core;
using GymApp.Data;
using GymApp.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Services;

/// <summary>One exercise of a muscle group and how many lifters have it as their main one.</summary>
public sealed record ExerciseUsers(string Name, int Users, bool IsThis);

/// <summary>"Who uses it" on the exercise page (0.29.0).</summary>
public interface IExerciseUsageService
{
    /// <summary>The exercise's muscle group: every built-in somebody has as their main one, and the exercise itself
    /// (even at 0). Null with no numbers to show: offline with none saved, a custom exercise, or no server.</summary>
    Task<IReadOnlyList<ExerciseUsers>?> GetGroupAsync(int userId, int exerciseId);
}

public static class MainExercisePicker
{
    /// <summary>A workout this old no longer counts.</summary>
    public const int Days = 90;

    /// <summary>The built-in exercise done on the most days of each muscle group in the last <see cref="Days"/> days,
    /// warm-ups aside; a tie goes to the one done last, then the lower id.</summary>
    public static async Task<IReadOnlyList<int>> MainExercisesAsync(AppDbContext db, int userId, DateOnly today)
    {
        var from = today.AddDays(1 - Days);
        var done = await db.SetLogs.AsNoTracking()
            .Where(s => s.UserId == userId && s.Date >= from && s.Date <= today && s.Kind != SetKind.Warmup
                        && s.Exercise.OwnerUserId == null)
            .Select(s => new { s.ExerciseId, s.Exercise.MuscleGroup, s.Date })
            .Distinct()
            .ToListAsync();
        return done.GroupBy(s => s.MuscleGroup)
            .Select(group => group.GroupBy(s => s.ExerciseId)
                .OrderByDescending(e => e.Count()).ThenByDescending(e => e.Max(s => s.Date)).ThenBy(e => e.Key)
                .First().Key)
            .Order()
            .ToList();
    }
}

public class RemoteExerciseUsageService(SocialApiClient api, SocialCacheStore cache, SessionService session,
    IDbContextFactory<AppDbContext> dbFactory) : IExerciseUsageService
{
    public async Task<IReadOnlyList<ExerciseUsers>?> GetGroupAsync(int userId, int exerciseId)
    {
        SignedInGuard.Check(session, userId);
        await using var db = await dbFactory.CreateDbContextAsync();
        var mine = await db.Exercises.AsNoTracking().FirstOrDefaultAsync(e => e.Id == exerciseId && e.OwnerUserId == null);
        if (mine is null) return null;

        var r = await api.GetExerciseUsageAsync();
        if (r.IsOk) await cache.SaveAsync(userId, SocialCacheKeys.ExerciseUsage, r.Value!);
        var usage = r.IsOk ? r.Value : (await cache.GetAsync<ExerciseUsageResponse>(userId, SocialCacheKeys.ExerciseUsage))?.Value;
        if (usage is null) return null;

        var users = usage.Exercises.ToDictionary(e => e.ExerciseId, e => e.Users);
        var group = await db.Exercises.AsNoTracking()
            .Where(e => e.OwnerUserId == null && e.MuscleGroup == mine.MuscleGroup).ToListAsync();
        return group.Where(e => e.Id == exerciseId || users.GetValueOrDefault(e.Id) > 0)
            .Select(e => new ExerciseUsers(e.Name, users.GetValueOrDefault(e.Id), e.Id == exerciseId))
            .ToList();
    }
}

/// <summary>The TestBench's local mode has no server counting lifters.</summary>
public class LocalExerciseUsageService : IExerciseUsageService
{
    public Task<IReadOnlyList<ExerciseUsers>?> GetGroupAsync(int userId, int exerciseId) =>
        Task.FromResult<IReadOnlyList<ExerciseUsers>?>(null);
}
