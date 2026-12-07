using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace GymApp.App;

/// <summary>Cold-start timing marks (backlog 10, shorter loading screen): each mark prints the time since the process
/// started and since the previous mark, tagged "[startup]" for the simulator log and logcat. Only the first time
/// each mark is hit counts.</summary>
public static class StartupTrace
{
    private static readonly object Gate = new();
    private static readonly System.Collections.Generic.HashSet<string> Seen = new();
    private static double _last;

    private static double SinceProcessStart()
    {
        try
        {
            // Diagnostic only: wall clock against the process start time, so not AppClock
            return (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds;
        }
        catch
        {
            return Environment.TickCount64;
        }
    }

    public static void Mark(string name)
    {
        var now = SinceProcessStart();
        lock (Gate)
        {
            if (!Seen.Add(name)) return;
            Console.WriteLine($"[startup] {name,-22} {now,7:0} ms  (+{now - _last:0})");
            _last = now;
        }
    }

    public static void After(Task task, string name) => task.ContinueWith(_ => Mark(name), TaskScheduler.Default);
}
