using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using GymApp.App.ViewModels;

namespace GymApp.App.Views;

/// <summary>The rep range sheet. Escape and a tap on the dimmed page close it without saving.</summary>
public partial class RepRangeSheetView : UserControl
{
    public RepRangeSheetView()
    {
        InitializeComponent();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { Close(); e.Handled = true; } };
        Scrim.PointerPressed += (_, e) => { if (e.Source == Scrim) { Close(); e.Handled = true; } };
        // The steps open under the last line: scroll them into view
        StepPill.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && StepPill.IsVisible)
                Dispatcher.UIThread.Post(() => StepPill.BringIntoView(), DispatcherPriority.Background);
        };
    }

    private void Close() => (DataContext as RepRangeSheetViewModel)?.CloseCommand.Execute(null);
}
