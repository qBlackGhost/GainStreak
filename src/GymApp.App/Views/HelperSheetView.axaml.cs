using Avalonia.Controls;
using Avalonia.Input;
using GymApp.App.ViewModels;

namespace GymApp.App.Views;

/// <summary>The Helper sheet. Escape works as back (the swap picker, then a step back, then closed); a tap on the
/// dimmed page closes it.</summary>
public partial class HelperSheetView : UserControl
{
    public HelperSheetView()
    {
        InitializeComponent();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { (DataContext as HelperSheetViewModel)?.BackCommand.Execute(null); e.Handled = true; } };
        Scrim.PointerPressed += (_, e) => { if (e.Source == Scrim) { (DataContext as HelperSheetViewModel)?.CloseCommand.Execute(null); e.Handled = true; } };
        // A new page starts at its top
        DataContextChanged += (_, _) =>
        {
            if (DataContext is HelperSheetViewModel vm)
                vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(HelperSheetViewModel.Page)) Middle.Offset = default; };
        };
    }
}
