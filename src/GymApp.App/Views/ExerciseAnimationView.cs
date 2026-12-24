using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using GymApp.Core;

namespace GymApp.App.Views;

/// <summary>Plays an exercise's looping animation from its pose sheet (0.29.0), in the theme's colors. The sheet is
/// loaded off the UI thread, and it and the timer live only while the control is on screen.</summary>
public class ExerciseAnimationView : Control
{
    public static readonly StyledProperty<int> ExerciseIdProperty =
        AvaloniaProperty.Register<ExerciseAnimationView, int>(nameof(ExerciseId));

    private readonly DispatcherTimer _timer = new();
    private Bitmap? _sheet;
    private int _step, _load;
    private bool _attached;

    public ExerciseAnimationView()
    {
        _timer.Tick += (_, _) =>
        {
            _step = (_step + 1) % ExerciseAnimations.Steps;
            _timer.Interval = Delay();
            InvalidateVisual();
        };
        ActualThemeVariantChanged += (_, _) => Reload();
    }

    public int ExerciseId
    {
        get => GetValue(ExerciseIdProperty);
        set => SetValue(ExerciseIdProperty, value);
    }

    private TimeSpan Delay() => TimeSpan.FromMilliseconds(ExerciseAnimations.DelayMs(ExerciseId, _step));

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        Reload();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        Stop();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ExerciseIdProperty) Reload();
    }

    private void Stop()
    {
        _load++;                // a load still running is dropped when it ends
        _timer.Stop();
        _sheet?.Dispose();
        _sheet = null;
    }

    private async void Reload()
    {
        Stop();
        InvalidateVisual();
        var id = ExerciseId;
        if (!_attached || !ExerciseAnimations.Has(id, isBuiltIn: true)) return;

        var load = _load;
        var theme = ActualThemeVariant == ThemeVariant.Light ? "light" : "dark";
        var uri = new Uri($"avares://GymApp.App/Assets/ExerciseAnimations/{id}-{theme}.webp");
        Bitmap sheet;
        try
        {
            sheet = await Task.Run(() =>
            {
                using var stream = AssetLoader.Open(uri);
                return new Bitmap(stream);
            });
        }
        catch (Exception)
        {
            return;             // a picture only: the sheet's text works without it
        }
        if (load != _load) { sheet.Dispose(); return; }

        _sheet = sheet;
        _step = 0;
        _timer.Interval = Delay();
        _timer.Start();
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        if (_sheet is null) return;
        var pose = ExerciseAnimations.PoseAt(_step);
        var side = _sheet.Size.Width / ExerciseAnimations.Columns;
        var source = new Rect(pose % ExerciseAnimations.Columns * side, pose / ExerciseAnimations.Columns * side, side, side);
        context.DrawImage(_sheet, source, new Rect(Bounds.Size));
    }
}
