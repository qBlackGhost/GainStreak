using System.Diagnostics;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia;

namespace GymApp.App.Views;

public partial class SplashView : UserControl
{
    /// <summary>One loop of the animation in SplashView.axaml (its Duration, 1.7 s: the steps keep their length, only the pause before the next loop is shorter).</summary>
    private const double CycleMilliseconds = 1700;
    private readonly bool _animated;
    private long _started;
    private readonly TaskCompletionSource _firstFrame = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public SplashView()
    {
        InitializeComponent();
        _animated = GymApplication.Platform?.ReduceMotion == false;
        if (_animated)
        {
            Moving.Classes.Add("animate");
            return;
        }
        // Reduce Motion: the finished flame, still (the XAML starts from the empty state the animation grows from)
        Orange.Width = Orange.Height = 90;
        Amber.Width = 20;
        Amber.Height = 28;
        Reveal.Height = 90;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        // From the first frame drawn, which is where the animation's own clock starts too (it can be a moment after attaching)
        if (TopLevel.GetTopLevel(this) is { } top) top.RequestAnimationFrame(_ => FirstFrameDrawn());
        else FirstFrameDrawn();
    }

    private void FirstFrameDrawn()
    {
        _started = Stopwatch.GetTimestamp();
        _firstFrame.TrySetResult();
    }

    /// <summary>Completes when the animation next finishes a whole loop, and never before it has played one full loop
    /// since the splash appeared: a start that is ready sooner waits for the end of the first loop, a slower one for the
    /// end of the loop it is in. Completes at once with Reduce Motion (nothing animates).</summary>
    public async Task WaitForCycleEndAsync()
    {
        if (!_animated) return;
        // A start that is ready before the splash was even drawn waits for that first frame (at most 5 s, so a splash
        // that never draws can't hold the app back)
        await Task.WhenAny(_firstFrame.Task, Task.Delay(5000));
        if (_started == 0) return;
        var elapsed = Stopwatch.GetElapsedTime(_started).TotalMilliseconds;
        var remaining = elapsed < CycleMilliseconds ? CycleMilliseconds - elapsed : CycleMilliseconds - elapsed % CycleMilliseconds;
        await Task.Delay((int)remaining);
    }
}
