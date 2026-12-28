using System;

namespace GymApp.Services;

/// <summary>Raised when a live workout or a cardio timer starts or ends, so the reminders are planned again: none
/// comes while one is running. One per app.</summary>
public sealed class WorkoutSessionSignal
{
    public event Action? Changed;

    public void Raise() => Changed?.Invoke();
}
