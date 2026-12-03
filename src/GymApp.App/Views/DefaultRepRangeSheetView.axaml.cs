using Avalonia.Controls;
using Avalonia.Input;
using GymApp.App.ViewModels;

namespace GymApp.App.Views;

/// <summary>The default rep range sheet. Escape and a tap on the dimmed page close it without saving.</summary>
public partial class DefaultRepRangeSheetView : UserControl
{
    public DefaultRepRangeSheetView()
    {
        InitializeComponent();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { Close(); e.Handled = true; } };
        Scrim.PointerPressed += (_, e) => { if (e.Source == Scrim) { Close(); e.Handled = true; } };
    }

    private void Close() => (DataContext as DefaultRepRangeSheetViewModel)?.CloseCommand.Execute(null);
}
