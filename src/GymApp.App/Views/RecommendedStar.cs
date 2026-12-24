using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;

namespace GymApp.App.Views;

/// <summary>The lime star after a recommended exercise's name (0.29.0).</summary>
public class RecommendedStar : Path
{
    public RecommendedStar()
    {
        Width = Height = 13;
        Stretch = Stretch.Uniform;
        Bind(FillProperty, this.GetResourceObservable("AccentInk"));
        Bind(DataProperty, this.GetResourceObservable("IcStar"));
        AutomationProperties.SetName(this, "Recommended");
    }
}
