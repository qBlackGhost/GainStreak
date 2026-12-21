using Avalonia.Controls;
using Avalonia.Threading;

namespace GymApp.App.Views;

public partial class RepRangeFieldsView : UserControl
{
    public RepRangeFieldsView()
    {
        InitializeComponent();
        // The steps open under the last line: scroll them into view
        StepPill.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && StepPill.IsVisible)
                Dispatcher.UIThread.Post(() => StepPill.BringIntoView(), DispatcherPriority.Background);
        };
    }
}
