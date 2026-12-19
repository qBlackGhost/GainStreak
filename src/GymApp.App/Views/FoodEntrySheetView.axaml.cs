using Avalonia.Controls;
using GymApp.App.ViewModels;

namespace GymApp.App.Views;

/// <summary>Phones (0.29.0): the entry sheet over the Calories tab. A tap on the dimmed page closes it.</summary>
public partial class FoodEntrySheetView : UserControl
{
    public FoodEntrySheetView()
    {
        InitializeComponent();
        Scrim.PointerPressed += (_, e) =>
        {
            if (e.Source == Scrim && DataContext is FoodEntrySheetViewModel sheet)
            {
                sheet.Add.CloseCommand.Execute(null);
                e.Handled = true;
            }
        };
    }
}
