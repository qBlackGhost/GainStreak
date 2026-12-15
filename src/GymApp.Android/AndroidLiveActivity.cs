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
            if (state.TimeLeft is { } rest) sets += $" · {rest.Replace("≈", "about").Replace("Almost", "almost")}";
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

    /// <summary>Cardio's ongoing notification (0.28.0, D1): "Cardio · +1 pt", a bar toward the next point, the running
    /// time, and Pause / Resume and Finish cardio. Away from the gym the clock stops and it offers "Save 14 min". The
    /// buttons open the app with <see cref="MainActivity.CardioActionExtra"/>, which Home answers (CardioNotificationActions);
    /// the app has to be started for the timer to change, as the timer lives in the app.</summary>
    public void ShowCardio(CardioActivityState state)
    {
        try
        {
            var manager = (NotificationManager)context.GetSystemService(Context.NotificationService)!;
            EnsureChannel(manager);

            var minutes = state.Seconds / 60;
            var per = GymApp.Core.PointsCalculator.CardioMinutesPerPoint;
            var running = state.RunningSince is not null;
            // While the timer runs the app may be asleep, so the notification can't redraw the bar or the points. It shows only
            // what stays true by itself: the chronometer, and the clock time of the next point (0.29.0, backlog 13)
            var title0 = running && !state.LeftGym;
            var earned = title0 || state.Points == 0 ? "" : $" · +{state.Points} pt{(state.Points == 1 ? "" : "s")}";
            var title = state.LeftGym ? "Cardio paused · left the gym" : $"Cardio{earned}{(running ? "" : " · paused")}";
            var next = state.Points < GymApp.Core.PointsCalculator.MaxCardioPoints ? $"+{state.Points + 1} at {(minutes / per + 1) * per} min" : "The most cardio earns";
            if (title0 && state.Points < GymApp.Core.PointsCalculator.MaxCardioPoints)
                next = $"Next point at {(minutes / per + 1) * per} min";
            var text = state.LeftGym ? $"Head back to keep going, or save {minutes} min." : next;
            var inStep = state.Points >= GymApp.Core.PointsCalculator.MaxCardioPoints ? per * 60 : state.Seconds % (per * 60);

            var builder = new Notification.Builder(context, ChannelId)
                .SetSmallIcon(Resource.Drawable.ic_notification)
                .SetContentTitle(title)
                .SetContentText(text)
                .SetColor(unchecked((int)0xFF4CC9F0))
                .SetOngoing(true)
                .SetOnlyAlertOnce(true)
                .SetCategory(Notification.CategoryProgress)
                .SetContentIntent(ActionIntent(null, 0));
            if (!title0) builder.SetProgress(per * 60, inStep, false);   // paused or away: the bar is exact
            if (state.RunningSince is { } since)
            {
                // The chronometer counts from "now minus what was counted"
                var origin = since.AddSeconds(-state.Seconds);
                builder.SetUsesChronometer(true).SetShowWhen(true)
                    .SetWhen(new DateTimeOffset(origin, TimeZoneInfo.Local.GetUtcOffset(origin)).ToUnixTimeMilliseconds());
            }
            else builder.SetUsesChronometer(false).SetShowWhen(false);

            if (state.LeftGym)
                builder.AddAction(new Notification.Action.Builder(null, GymApp.App.ViewModels.CardioCardViewModel.SaveLabel(minutes),
                    ActionIntent(CardioNotificationActions.Finish, 1)).Build());
            else
            {
                builder.AddAction(new Notification.Action.Builder(null, running ? "Pause" : "Resume",
                    ActionIntent(running ? CardioNotificationActions.Pause : CardioNotificationActions.Resume, 2)).Build());
                builder.AddAction(new Notification.Action.Builder(null, "Finish cardio",
                    ActionIntent(CardioNotificationActions.Finish, 3)).Build());
            }
            var left = state.EndsAt - DateTime.Now;
            if (left > TimeSpan.Zero) builder.SetTimeoutAfter((long)left.TotalMilliseconds);
            manager.Notify(NotificationId, builder.Build());
        }
        catch (Exception) { /* notifications off or no permission: nothing to show */ }
    }

    private PendingIntent? ActionIntent(string? action, int request)
    {
        var intent = new Intent(context, typeof(MainActivity)).PutExtra(MainActivity.FromLiveWorkoutExtra, action is null)
            .AddFlags(ActivityFlags.NewTask | ActivityFlags.SingleTop | ActivityFlags.ClearTop);
        if (action is not null) intent.PutExtra(MainActivity.CardioActionExtra, action);
        return PendingIntent.GetActivity(context, NotificationId * 10 + request, intent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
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
