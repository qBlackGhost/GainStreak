using System.Runtime.InteropServices;
using System.Text;
using Foundation;
using GymApp.App;

namespace GymApp.iOS;

/// <summary>
/// The live workout's Live Activity (0.20.0): the Dynamic Island and the Lock Screen show the percent done, the next
/// exercise and a running timer once the user leaves the app. ActivityKit is Swift only, so the work is done by
/// GainStreakLiveActivityBridge.framework (src/GymApp.iOS.LiveActivity), whose two C functions this calls through
/// function pointers. iOS before 16.2, or a missing framework, shows nothing.
/// </summary>
public sealed unsafe class IosLiveActivity : ILiveActivity
{
    private const string Bridge = "GainStreakLiveActivityBridge";

    private readonly delegate* unmanaged[Cdecl]<byte*, int, int, int, byte*, double, double, byte*, void> _show;
    private readonly delegate* unmanaged[Cdecl]<void> _end;
    private readonly delegate* unmanaged[Cdecl]<int, double, int, int, double, double, void> _showCardio;

    public IosLiveActivity()
    {
        if (!OperatingSystem.IsIOSVersionAtLeast(16, 2)) return;
        var path = Path.Combine(NSBundle.MainBundle.PrivateFrameworksPath ?? "", $"{Bridge}.framework", Bridge);
        if (!NativeLibrary.TryLoad(path, out var library)) return;
        if (NativeLibrary.TryGetExport(library, "gs_live_activity_show", out var show) &&
            NativeLibrary.TryGetExport(library, "gs_live_activity_end", out var end))
        {
            _show = (delegate* unmanaged[Cdecl]<byte*, int, int, int, byte*, double, double, byte*, void>)show;
            _end = (delegate* unmanaged[Cdecl]<void>)end;
        }
        if (NativeLibrary.TryGetExport(library, "gs_live_activity_show_cardio", out var cardio))
            _showCardio = (delegate* unmanaged[Cdecl]<int, double, int, int, double, double, void>)cardio;
    }

    public void Show(LiveActivityState state)
    {
        if (_show == null) return;
        var day = Utf8(state.DayName);
        var next = state.NextExercise is null ? null : Utf8(state.NextExercise);
        var left = state.TimeLeft is null ? null : Utf8(state.TimeLeft);
        fixed (byte* d = day)
        fixed (byte* n = next)
        fixed (byte* l = left)
            _show(d, state.Percent, state.DoneSets, state.PlannedSets, n, UnixSeconds(state.StartedAt), UnixSeconds(state.EndsAt), l);
    }

    public void ShowCardio(CardioActivityState state)
    {
        if (_showCardio == null) return;
        var running = state.RunningSince is { } since ? UnixSeconds(since) : 0;
        var started = state.RunningSince ?? state.EndsAt;
        _showCardio(state.Seconds, running, state.Points, state.LeftGym ? 1 : 0, UnixSeconds(started), UnixSeconds(state.EndsAt));
    }

    public void End()
    {
        if (_end != null) _end();
    }

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text + '\0');

    /// <summary>The app's times are local (AppClock).</summary>
    private static double UnixSeconds(DateTime local) => new DateTimeOffset(local).ToUnixTimeMilliseconds() / 1000.0;
}
