using Android.App;
using Android.Content;
using GymApp.App;

namespace GymApp.Android;

/// <summary>
/// The ongoing "workout in progress" notification (0.28.0, backlog 2f), Android's counterpart of the iPhone's Live
/// Activity: the day and the percent of planned sets done (warm-ups included), the exercise on the card, a progress bar
/// and the running timer. Silent and ongoing, it stays in the shade while a workout is open; tapping it opens the app.
/// It takes itself down when the session stops by itself (<see cref="LiveActivityState.EndsAt"/>). Calls never throw.
/// </summary>
public sealed class AndroidLiveActivity(Context context) : ILiveActivity
{
    public const string ChannelId = "workout_live";
    public const int NotificationId = 19;

    public void Show(LiveActivityState state)
    {
        try
        {
            var manager = (NotificationManager)context.GetSystemService(Context.NotificationService)!;
            EnsureChannel(manager);

            var open = new Intent(context, typeof(MainActivity))
                .PutExtra(MainActivity.FromLiveWorkoutExtra, true)
                .AddFlags(ActivityFlags.NewTask | ActivityFlags.SingleTop | ActivityFlags.ClearTop);
            var tap = PendingIntent.GetActivity(context, NotificationId, open, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);

            var now = state.NextExercise is { } next ? $"Now: {next}" : "All sets done";
            var sets = $"{state.DoneSets} of {state.PlannedSets} sets";
            var startedAt = new DateTimeOffset(state.StartedAt, TimeZoneInfo.Local.GetUtcOffset(state.StartedAt));
            var builder = new Notification.Builder(context, ChannelId)
                .SetSmallIcon(Resource.Drawable.ic_notification)
                .SetContentTitle($"{state.DayName} · {state.Percent}%")
                .SetContentText(now)
                .SetStyle(new Notification.BigTextStyle().BigText($"{now}\n{sets}"))
                .SetProgress(Math.Max(state.PlannedSets, 1), Math.Min(state.DoneSets, Math.Max(state.PlannedSets, 1)), false)
                .SetUsesChronometer(true)
                .SetWhen(startedAt.ToUnixTimeMilliseconds())
                .SetOngoing(true)
                .SetOnlyAlertOnce(true)
                .SetShowWhen(true)
                .SetCategory(Notification.CategoryProgress)
                .SetContentIntent(tap);
            var left = state.EndsAt - DateTime.Now;
            if (left > TimeSpan.Zero) builder.SetTimeoutAfter((long)left.TotalMilliseconds);
            manager.Notify(NotificationId, builder.Build());
        }
        catch (Exception) { /* notifications off or no permission: nothing to show */ }
    }

    public void End()
    {
        try { ((NotificationManager)context.GetSystemService(Context.NotificationService)!).Cancel(NotificationId); }
        catch (Exception) { }
    }

    private static void EnsureChannel(NotificationManager manager)
    {
        if (manager.GetNotificationChannel(ChannelId) is not null) return;
        manager.CreateNotificationChannel(new NotificationChannel(ChannelId, "Workout progress", NotificationImportance.Low)
        {
            Description = "The running workout, with its progress, while one is open"
        });
    }
}
