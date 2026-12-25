using Avalonia.Controls;
using Avalonia.Input;
using GymApp.App.ViewModels;

namespace GymApp.App.Views;

/// <summary>The split Helper's sheet. Escape works as back (a page back, then closed); a tap on the dimmed page closes it.</summary>
public partial class SplitHelperSheetView : UserControl
{
    public SplitHelperSheetView()
    {
        InitializeComponent();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { (DataContext as SplitHelperSheetViewModel)?.BackCommand.Execute(null); e.Handled = true; } };
        Scrim.PointerPressed += (_, e) => { if (e.Source == Scrim) { (DataContext as SplitHelperSheetViewModel)?.CloseCommand.Execute(null); e.Handled = true; } };
    }
}
