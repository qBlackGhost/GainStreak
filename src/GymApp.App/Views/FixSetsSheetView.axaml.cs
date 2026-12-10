using Avalonia.Controls;
using Avalonia.Input;
using GymApp.App.ViewModels;

namespace GymApp.App.Views;

/// <summary>The "fix sets" sheet. Escape and a tap on the dimmed page close it, unless something was changed: then only
/// Cancel or the X drop the changes.</summary>
public partial class FixSetsSheetView : UserControl
{
    public FixSetsSheetView()
    {
        InitializeComponent();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { CloseIfUnchanged(); e.Handled = true; } };
        Scrim.PointerPressed += (_, e) => { if (e.Source == Scrim) { CloseIfUnchanged(); e.Handled = true; } };
    }

    private void CloseIfUnchanged()
    {
        if (DataContext is FixSetsSheetViewModel { HasChanges: false } vm) vm.CloseCommand.Execute(null);
    }
}
