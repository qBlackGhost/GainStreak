using System;

namespace GymApp.App;

/// <summary>What the Live Activity shows of an open live workout (0.20.0).</summary>
/// <param name="DayName">"Push", or "Extra workout" for a rest day's picked exercises.</param>
/// <param name="Percent">Working sets done out of the planned ones (<c>LiveWorkoutRules.SetProgress</c>), 0 to 100.</param>
/// <param name="NextExercise">The exercise on the card; null once every exercise is done.</param>
/// <param name="StartedAt">Local time, for the running workout timer.</param>
/// <param name="EndsAt">Local time the session stops by itself (4 hours, or midnight): the activity goes stale then.</param>
/// <param name="TimeLeft">"≈ 20 min left" (0.28.0); null once every set is done.</param>
public record LiveActivityState(string DayName, int Percent, int DoneSets, int PlannedSets, string? NextExercise,
    DateTime StartedAt, DateTime EndsAt, string? TimeLeft = null);

/// <summary>What the Live Activity / ongoing notification shows of an open cardio session (0.28.0): a runner in a ring over
/// the three 10 / 20 / 30 minute steps.</summary>
/// <param name="Seconds">Counted when this state was sent.</param>
/// <param name="RunningSince">Local time the timer last started running; null while paused or away from the gym.</param>
/// <param name="Points">Earned so far, 0 to 3.</param>
/// <param name="LeftGym">The timer paused because the phone left the gym: the notification offers to save.</param>
/// <param name="EndsAt">Local time the session stops by itself (midnight).</param>
public record CardioActivityState(int Seconds, DateTime? RunningSince, int Points, bool LeftGym, DateTime EndsAt);

/// <summary>
/// The iPhone's Live Activity for an open live workout (0.20.0): the Dynamic Island and the Lock Screen show the percent
/// done once the user leaves the app. The system hides it while the app is in front, so the app keeps it up to date
/// all the time and the island appears by itself on leaving. Other heads have none (<see cref="NoLiveActivity"/>).
/// Calls never throw; a phone with Live Activities turned off just shows nothing.
/// </summary>
public interface ILiveActivity
{
    /// <summary>Starts the activity, or updates the one already showing.</summary>
    void Show(LiveActivityState state);

    /// <summary>Starts or updates the cardio session's activity (0.28.0); the workout's, if any, goes.</summary>
    void ShowCardio(CardioActivityState state);

    /// <summary>Ends the activity, if one is showing (the workout finished, ended, or stopped by itself).</summary>
    void End();
}

public sealed class NoLiveActivity : ILiveActivity
{
    public void Show(LiveActivityState state) { }
    public void ShowCardio(CardioActivityState state) { }
    public void End() { }
}
