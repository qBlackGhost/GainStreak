using Avalonia.Controls;
using Avalonia.Interactivity;
using GymApp.App.ViewModels;

namespace GymApp.App.Views;

/// <summary>Phones (0.29.0): the amount of one food, shared by the add page's pop-up and the entry sheet.</summary>
public partial class FoodAmountPanel : UserControl
{
    public FoodAmountPanel() => InitializeComponent();

    // The unit pill's buttons: the tapped option's position becomes the selection
    private void PickUnit(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: AmountOptionViewModel option } &&
            DataContext is AddFoodViewModel { Amount: { } amount })
        {
            var i = 0;
            foreach (var o in amount.Options) { if (ReferenceEquals(o, option)) break; i++; }
            amount.SelectedIndex = i;
        }
    }
}
