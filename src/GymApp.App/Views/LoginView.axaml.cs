using Avalonia.Controls;

namespace GymApp.App.Views;

public partial class LoginView : UserControl
{
    /// <summary>Below this height a phone gets the "short" layout (the flame beside the name, tighter rows).</summary>
    private const double ShortBelow = 720;

    private double _tallest;

    public LoginView()
    {
        InitializeComponent();
        FormKeys.Attach(this);
        // The tallest size seen, so a keyboard that shrinks the page doesn't switch the layout while typing
        SizeChanged += (_, e) =>
        {
            _tallest = System.Math.Max(_tallest, e.NewSize.Height);
            Classes.Set("short", _tallest < ShortBelow);
        };
    }
}
