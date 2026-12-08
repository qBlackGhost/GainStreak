using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using GymApp.App.ViewModels;

namespace GymApp.App.Views;

/// <summary>
/// The PR card's share image (0.28.0): <see cref="PrShareImage"/> laid out at 360 × 450 and rendered at 3× to a
/// 1080 × 1350 PNG by <see cref="RenderPng"/>, on the UI thread, the same way as <see cref="RecapImageView"/>.
/// </summary>
public partial class PrImageView : Border
{
    public const int PixelWidth = 1080, PixelHeight = 1350;

    public PrImageView() => InitializeComponent();

    public PrImageView(PrShareImage image) : this() => Show(image);

    /// <summary>The PNG for <paramref name="image"/>. Call on the UI thread (a layout transform scales the view, drawn at 96 dpi).</summary>
    public static byte[] RenderPng(PrShareImage image)
    {
        var view = new PrImageView(image);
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

    public void Show(PrShareImage image)
    {
        ExerciseText.Text = image.ExerciseName;
        DateText.Text = image.DateText;
        NowValue.Text = image.NowValue;
        NowUnit.Text = " " + image.Unit;
        NowSub.Text = image.NowSub;
        BeforeTile.IsVisible = Arrow.IsVisible = image.HasBefore;
        BeforeValue.Text = image.BeforeValue;
        BeforeUnit.Text = " " + image.Unit;
        BeforeSub.Text = image.BeforeSub;
        GainPill.IsVisible = image.GainText is not null;
        GainText.Text = image.GainText;
        // A first PR has no "before": the new record takes the whole row
        Grid.SetColumn(NowTile, image.HasBefore ? 2 : 0);
        Grid.SetColumnSpan(NowTile, image.HasBefore ? 1 : 3);
    }
}
