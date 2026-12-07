using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using GymApp.Core;

namespace GymApp.App.Views;

/// <summary>
/// One figure of the muscle map (0.28.0 recap): the front or the back of a body, each muscle group filled by its level
/// (not trained, under half, half or more, on target). The shapes are the left half from docs/mockups/muscle_map.html,
/// mirrored across the middle; muscles are clipped to the body (arms to the arm, shoulders to the arm and torso), so
/// their outer edges may overshoot. Drawing only: no tapping (backlog 12). The colours come from the Muscle* tokens.
/// </summary>
public class MuscleMapFigure : Control
{
    public static readonly StyledProperty<bool> IsBackProperty = AvaloniaProperty.Register<MuscleMapFigure, bool>(nameof(IsBack));
    public static readonly StyledProperty<MuscleSummary?> SummaryProperty =
        AvaloniaProperty.Register<MuscleMapFigure, MuscleSummary?>(nameof(Summary));
    public static readonly StyledProperty<IBrush?> BodyProperty = AvaloniaProperty.Register<MuscleMapFigure, IBrush?>(nameof(Body));
    public static readonly StyledProperty<IBrush?> EdgeProperty = AvaloniaProperty.Register<MuscleMapFigure, IBrush?>(nameof(Edge));
    public static readonly StyledProperty<IBrush?> NoneProperty = AvaloniaProperty.Register<MuscleMapFigure, IBrush?>(nameof(None));
    public static readonly StyledProperty<IBrush?> Level1Property = AvaloniaProperty.Register<MuscleMapFigure, IBrush?>(nameof(Level1));
    public static readonly StyledProperty<IBrush?> Level2Property = AvaloniaProperty.Register<MuscleMapFigure, IBrush?>(nameof(Level2));
    public static readonly StyledProperty<IBrush?> Level3Property = AvaloniaProperty.Register<MuscleMapFigure, IBrush?>(nameof(Level3));

    static MuscleMapFigure() =>
        AffectsRender<MuscleMapFigure>(IsBackProperty, SummaryProperty, BodyProperty, EdgeProperty, NoneProperty,
            Level1Property, Level2Property, Level3Property);

    public bool IsBack { get => GetValue(IsBackProperty); set => SetValue(IsBackProperty, value); }
    public MuscleSummary? Summary { get => GetValue(SummaryProperty); set => SetValue(SummaryProperty, value); }
    /// <summary>The body around the muscles (head, hands, feet).</summary>
    public IBrush? Body { get => GetValue(BodyProperty); set => SetValue(BodyProperty, value); }
    /// <summary>The lines between muscles.</summary>
    public IBrush? Edge { get => GetValue(EdgeProperty); set => SetValue(EdgeProperty, value); }
    /// <summary>A muscle not trained in the period.</summary>
    public IBrush? None { get => GetValue(NoneProperty); set => SetValue(NoneProperty, value); }
    public IBrush? Level1 { get => GetValue(Level1Property); set => SetValue(Level1Property, value); }
    public IBrush? Level2 { get => GetValue(Level2Property); set => SetValue(Level2Property, value); }
    public IBrush? Level3 { get => GetValue(Level3Property); set => SetValue(Level3Property, value); }

    private const double ViewWidth = 200, ViewHeight = 480;
    private static readonly Matrix Mirror = new(-1, 0, 0, 1, ViewWidth, 0);

    private sealed record Shapes(
        IReadOnlyList<Geometry> Silhouette,
        Geometry TorsoClip, Geometry ArmClip, Geometry BodyClip,
        IReadOnlyList<(Muscle Muscle, Geometry Shape)> Front, IReadOnlyList<(Muscle Muscle, Geometry Shape)> Back,
        Geometry FrontDetail, Geometry BackDetail);

    private static Shapes? _shapes;

    private static Geometry Parse(string path) => StreamGeometry.Parse(path);

    private static Geometry Mirrored(string path)
    {
        var g = StreamGeometry.Parse(path);
        g.Transform = new MatrixTransform(Mirror);
        return g;
    }

    private static Geometry Both(params string[] paths) =>
        new GeometryGroup { FillRule = FillRule.NonZero, Children = [.. paths.SelectMany(p => new[] { Parse(p), Mirrored(p) })] };

    private static Shapes Build() => new(
        [.. new[] { MuscleMapPaths.Head, MuscleMapPaths.Ear, MuscleMapPaths.Torso, MuscleMapPaths.Arm }
            .SelectMany(p => new[] { Parse(p), Mirrored(p) })],
        Both(MuscleMapPaths.Torso), Both(MuscleMapPaths.Arm), Both(MuscleMapPaths.Torso, MuscleMapPaths.Arm),
        [.. MuscleMapPaths.Front.Select(m => (m.Muscle, Parse(m.Path)))],
        [.. MuscleMapPaths.Back.Select(m => (m.Muscle, Parse(m.Path)))],
        Parse(MuscleMapPaths.FrontDetail), Parse(MuscleMapPaths.BackDetail));

    private Geometry ClipFor(Shapes s, Muscle muscle) => muscle switch
    {
        Muscle.Biceps or Muscle.Triceps or Muscle.Forearms => s.ArmClip,
        Muscle.Shoulders => s.BodyClip,
        _ => s.TorsoClip
    };

    private IBrush? FillFor(Muscle muscle) => (Summary?.LevelOf(muscle) ?? MuscleLevel.None) switch
    {
        MuscleLevel.UnderHalf => Level1,
        MuscleLevel.Half => Level2,
        MuscleLevel.OnTarget => Level3,
        _ => None
    };

    protected override Size MeasureOverride(Size availableSize)
    {
        // Keeps the figure's 200 x 480 shape: the given width or height decides the other
        var w = double.IsFinite(availableSize.Width) ? availableSize.Width : ViewWidth;
        var h = double.IsFinite(availableSize.Height) ? availableSize.Height : ViewHeight;
        var scale = Math.Min(w / ViewWidth, h / ViewHeight);
        return new Size(ViewWidth * scale, ViewHeight * scale);
    }

    public override void Render(DrawingContext context)
    {
        var s = _shapes ??= Build();
        var scale = Math.Min(Bounds.Width / ViewWidth, Bounds.Height / ViewHeight);
        if (scale <= 0) return;
        var offset = Matrix.CreateTranslation((Bounds.Width - ViewWidth * scale) / 2, (Bounds.Height - ViewHeight * scale) / 2);
        var edge = new Pen(Edge, 1.8, lineJoin: PenLineJoin.Round);
        var detail = new Pen(Edge, 1);
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * offset))
        {
            foreach (var g in s.Silhouette) context.DrawGeometry(Body, null, g);
            DrawHalf(context, s, edge, detail);
            using (context.PushTransform(Mirror)) DrawHalf(context, s, edge, detail);
        }
    }

    private void DrawHalf(DrawingContext context, Shapes s, Pen edge, Pen detail)
    {
        foreach (var (muscle, shape) in IsBack ? s.Back : s.Front)
            using (context.PushGeometryClip(ClipFor(s, muscle)))
                context.DrawGeometry(FillFor(muscle), edge, shape);
        context.DrawGeometry(null, detail, IsBack ? s.BackDetail : s.FrontDetail);
    }
}
