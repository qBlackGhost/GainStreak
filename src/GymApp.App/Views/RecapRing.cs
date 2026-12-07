using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace GymApp.App.Views;

/// <summary>The weekly recap's workouts ring (0.28.0): one arc per planned training day with a small gap between them,
/// the days done in <see cref="Fill"/>, the rest in <see cref="Track"/>. With nothing planned, one plain track circle.</summary>
public class RecapRing : Control
{
    public static readonly StyledProperty<int> DoneProperty = AvaloniaProperty.Register<RecapRing, int>(nameof(Done));
    public static readonly StyledProperty<int> PlannedProperty = AvaloniaProperty.Register<RecapRing, int>(nameof(Planned));
    public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<RecapRing, IBrush?>(nameof(Fill));
    public static readonly StyledProperty<IBrush?> TrackProperty = AvaloniaProperty.Register<RecapRing, IBrush?>(nameof(Track));
    public static readonly StyledProperty<double> ThicknessProperty = AvaloniaProperty.Register<RecapRing, double>(nameof(Thickness), 10);

    static RecapRing() => AffectsRender<RecapRing>(DoneProperty, PlannedProperty, FillProperty, TrackProperty, ThicknessProperty);

    public int Done { get => GetValue(DoneProperty); set => SetValue(DoneProperty, value); }
    public int Planned { get => GetValue(PlannedProperty); set => SetValue(PlannedProperty, value); }
    public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public IBrush? Track { get => GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public double Thickness { get => GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }

    public override void Render(DrawingContext context)
    {
        var size = Math.Min(Bounds.Width, Bounds.Height);
        var radius = (size - Thickness) / 2;
        if (radius <= 0) return;
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var planned = Math.Max(0, Planned);
        if (planned == 0)
        {
            context.DrawEllipse(null, new Pen(Track, Thickness), center, radius, radius);
            return;
        }
        var gap = planned == 1 ? 0 : Math.Min(16, 120.0 / planned);   // degrees between two arcs
        var sweep = 360.0 / planned - gap;
        for (var i = 0; i < planned; i++)
        {
            var start = -90 + gap / 2 + i * 360.0 / planned;
            var pen = new Pen(i < Done ? Fill : Track, Thickness);
            if (planned == 1) context.DrawEllipse(null, pen, center, radius, radius);
            else context.DrawGeometry(null, pen, Arc(center, radius, start, sweep));
        }
    }

    private static Geometry Arc(Point c, double r, double startDeg, double sweepDeg)
    {
        static Point At(Point c, double r, double deg) =>
            new(c.X + r * Math.Cos(deg * Math.PI / 180), c.Y + r * Math.Sin(deg * Math.PI / 180));
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(At(c, r, startDeg), false);
            ctx.ArcTo(At(c, r, startDeg + sweepDeg), new Size(r, r), 0, sweepDeg > 180, SweepDirection.Clockwise);
            ctx.EndFigure(false);
        }
        return g;
    }
}
