using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using GymApp.App.ViewModels;
using GymApp.Core;

namespace GymApp.App.Views;

/// <summary>
/// The weekly recap's share image (0.28.0): <see cref="RecapShareImage"/> laid out at 360 × 450 and rendered at 3× to a
/// 1080 × 1350 PNG by <see cref="RenderPng"/>, on the UI thread. It never joins a window, so the rows are built here
/// and the colours come straight from the app's Share* resources.
/// </summary>
public partial class RecapImageView : Border
{
    public const int PixelWidth = 1080, PixelHeight = 1350;

    public RecapImageView() => InitializeComponent();

    public RecapImageView(RecapShareImage image) : this() => Show(image);

    /// <summary>The PNG for <paramref name="image"/>. Call on the UI thread. The view is scaled up by a layout transform and
    /// drawn at 96 dpi: a bitmap with a higher dpi draws the muscle map's mirrored half in the wrong place.</summary>
    public static byte[] RenderPng(RecapShareImage image)
    {
        var view = new RecapImageView(image);
        var scale = PixelWidth / view.Width;
        var root = new LayoutTransformControl { LayoutTransform = new ScaleTransform(scale, scale), Child = view };
        var size = new Size(PixelWidth, PixelHeight);
        root.Measure(size);
        root.Arrange(new Rect(size));
        using var bitmap = new RenderTargetBitmap(new PixelSize(PixelWidth, PixelHeight));
        bitmap.Render(root);
        using var stream = new MemoryStream();
        bitmap.Save(stream, PngBitmapEncoderOptions.Default);
        return stream.ToArray();
    }

    public void Show(RecapShareImage image)
    {
        KickerText.Text = image.Kicker;
        RangeText.Text = image.RangeText;
        FooterText.Text = image.Footer;

        // Plain version
        PlainSummary.IsVisible = DayStrip.IsVisible = !image.WithMap;
        BigRing.Done = image.RingDone;
        BigRing.Planned = image.RingPlanned;
        BigRingText.Text = image.RingText;
        BigRingCaption.Text = image.RingCaption;
        PlainHeadline.Text = image.Headline;
        PlainStreak.IsVisible = image.HasStreak;
        PlainStreakText.Text = image.StreakText;
        PlainPrCount.Text = image.PrCountText;
        PlainPrLabel.Text = image.PrLabel;
        DayStrip.Children.Clear();
        foreach (var day in image.Days) DayStrip.Children.Add(DayTile(day));

        // Map version
        Body.Spacing = image.WithMap ? 10 : 14;
        MapSummary.IsVisible = MapRow.IsVisible = image.WithMap;
        SmallRing.Done = image.RingDone;
        SmallRing.Planned = image.RingPlanned;
        SmallRingText.Text = image.RingText;
        MapHeadline.Text = image.Headline;
        MapStats.Inlines = StatsLine(image);
        FrontFigure.Summary = BackFigure.Summary = image.Muscles;
        while (MuscleList.Children.Count > 1) MuscleList.Children.RemoveAt(1);
        foreach (var row in image.MuscleRows) MuscleList.Children.Add(MuscleRow(row));
        if (!image.HasMuscles)
            MuscleList.Children.Add(new TextBlock { Text = "No exercises logged", FontSize = 12, Foreground = Res("ShareMuted") });

        // PRs
        PrList.Children.Clear();
        PrList.IsVisible = image.Prs.Count > 0;
        for (var i = 0; i < image.Prs.Count; i++) PrList.Children.Add(PrRow(image.Prs[i], first: i == 0));
        if (image.MorePrsText is { } more)
            PrList.Children.Add(new Border
            {
                BorderBrush = Res("ShareLine"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(16, 6, 0, 0),
                Child = new TextBlock { Text = more, FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = Res("ShareMuted") }
            });
    }

    /// <summary>"29 day streak · 3 new PRs" with the numbers in colour; without a streak just the PRs.</summary>
    private static InlineCollection StatsLine(RecapShareImage image)
    {
        var mono = MonoFont();
        var line = new InlineCollection();
        if (image.HasStreak)
        {
            line.Add(new Run(image.StreakText) { FontFamily = mono, FontSize = 13, FontWeight = FontWeight.Bold, Foreground = Res("ShareFlame") });
            line.Add(new Run(" day streak · "));
        }
        line.Add(new Run(image.PrCountText) { FontFamily = mono, FontSize = 13, FontWeight = FontWeight.Bold, Foreground = Res("SharePr") });
        line.Add(new Run($" {image.PrLabel}"));
        return line;
    }

    private static Control DayTile(RecapShareDay day)
    {
        var (background, ink, line) = day.Look switch
        {
            RecapShareDayLook.Done => (Res("ShareAccent"), Res("ShareOnAccent"), null),
            RecapShareDayLook.Vacation => (Res("ShareIceTint"), Res("ShareIce"), Res("ShareIceLine")),
            _ => (Res("ShareTile"), Res("ShareMuted"), (IBrush?)null)
        };
        return new Border
        {
            Height = 26, CornerRadius = new CornerRadius(7), Margin = new Thickness(2, 0), Background = background,
            BorderBrush = line, BorderThickness = new Thickness(line is null ? 0 : 1),
            Child = new TextBlock
            {
                Text = day.Letter, FontSize = 9, FontWeight = FontWeight.Bold, Foreground = ink,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            }
        };
    }

    private static Control MuscleRow(RecapShareMuscleRow row)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 7 };
        grid.Children.Add(new Border
        {
            Width = 12, Height = 9, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center,
            Background = Res(row.Level switch
            {
                MuscleLevel.OnTarget => "ShareMuscleL3",
                MuscleLevel.Half => "ShareMuscleL2",
                MuscleLevel.UnderHalf => "ShareMuscleL1",
                _ => "ShareMuscleNone"
            })
        });
        var name = new TextBlock { Text = row.Name, FontSize = 12, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        Grid.SetColumn(name, 1);
        grid.Children.Add(name);
        var count = new TextBlock { Text = row.Count, FontSize = 12, FontWeight = FontWeight.Bold, FontFamily = MonoFont() };
        Grid.SetColumn(count, 2);
        grid.Children.Add(count);
        return grid;
    }

    private static Control PrRow(RecapSharePr pr, bool first)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 8 };
        grid.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = Res("SharePr"), VerticalAlignment = VerticalAlignment.Center });
        var name = new TextBlock
        {
            Text = pr.Exercise, FontSize = 11.5, FontWeight = FontWeight.Bold, TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(name, 1);
        grid.Children.Add(name);
        var value = new TextBlock
        {
            Text = pr.Value, FontSize = 11, FontWeight = FontWeight.Bold, FontFamily = MonoFont(), VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(value, 2);
        grid.Children.Add(value);
        return new Border
        {
            BorderBrush = Res("ShareLine"), BorderThickness = new Thickness(0, first ? 0 : 1, 0, 0), Padding = new Thickness(0, 6),
            Child = grid
        };
    }

    private static IBrush Res(string key) =>
        Application.Current?.TryGetResource(key, ThemeVariant.Dark, out var value) == true && value is IBrush brush ? brush : Brushes.Transparent;

    private static FontFamily MonoFont() =>
        Application.Current?.TryGetResource("Mono", ThemeVariant.Dark, out var value) == true && value is FontFamily font ? font : FontFamily.Default;
}
