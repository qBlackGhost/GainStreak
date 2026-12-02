using System;

namespace GymApp.App;

/// <summary>
/// The Pause and Finish cardio buttons on Android's ongoing cardio notification (0.28.0, D1). The head hands the tapped
/// action over with <see cref="Request"/>; Home answers it with the open timer card. Tapped while the app was closed,
/// the action waits until Home has loaded the open session.
/// </summary>
public static class CardioNotificationActions
{
    public const string Pause = "pause";
    public const string Resume = "resume";
    public const string Finish = "finish";

    private static Action<string>? _handler;
    private static string? _pending;

    /// <summary>Home takes the actions; one at a time, the newest wins.</summary>
    public static void Listen(Action<string> handler) => _handler = handler;

    /// <summary>From the notification's button (the head).</summary>
    public static void Request(string action)
    {
        _pending = action;
        Drain();
    }

    /// <summary>Hands over a waiting action, if Home can take it now.</summary>
    public static void Drain()
    {
        if (_handler is null || _pending is not { } action) return;
        _pending = null;
        _handler(action);
    }

    /// <summary>Home had no open timer for it: the action is dropped, not kept for a later session.</summary>
    internal static void Clear() => _pending = null;
}
