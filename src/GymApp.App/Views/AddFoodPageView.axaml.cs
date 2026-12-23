using Avalonia.Controls;
using GymApp.App.ViewModels;

namespace GymApp.App.Views;

/// <summary>Phones (0.29.0): the add food page. A tap on the dimmed page around the amount pop-up closes the pop-up.</summary>
public partial class AddFoodPageView : UserControl
{
    public AddFoodPageView()
    {
        InitializeComponent();
        // While the search box has the focus (the keyboard is up) the bottom row hides, so the results get the room
        SearchBox.GotFocus += (_, _) => SetSearchFocused(true);
        SearchBox.LostFocus += (_, _) => SetSearchFocused(false);
        // A row tap only opens the amount: the pop-up takes no touches for a moment after it appears, so the same touch
        // (or a second delivery of it) can't land on Log or the dimmed page
        AmountScrim.PropertyChanged += (_, e) =>
        {
            if (e.Property != IsVisibleProperty || !AmountScrim.IsVisible) return;
            AmountScrim.IsHitTestVisible = false;
            Avalonia.Threading.DispatcherTimer.RunOnce(() => AmountScrim.IsHitTestVisible = true, System.TimeSpan.FromMilliseconds(400));
        };
        AmountScrim.PointerPressed += (_, e) =>
        {
            // By position, not by e.Source: a touch above the pop-up closes it whatever visual reports the press
            if (e.GetPosition(AmountScrim).Y < AmountSheet.Bounds.Top && DataContext is AddFoodPageViewModel page)
            {
                page.Add.StepBack();
                e.Handled = true;
            }
        };
    }

    protected override void OnDataContextChanged(System.EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is not AddFoodPageViewModel page) return;
        // The number box opens ready to type, with digits (the scan button had left the search box's keyboard up)
        page.Add.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(AddFoodViewModel.IsBarcodePage) || !page.Add.IsBarcodePage) return;
            Avalonia.Threading.DispatcherTimer.RunOnce(() =>
            {
                if (page.Add.IsBarcodePage && page.Add.BarcodeText.Length == 0) BarcodeBox.Focus();
            }, System.TimeSpan.FromMilliseconds(150));
        };
        // A scanned label opens its check screen with the name field focused: that and the numbers are what to confirm
        page.Add.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(AddFoodViewModel.Form) || page.Add.Form is not { IsFromLabel: true }) return;
            Avalonia.Threading.DispatcherTimer.RunOnce(() => FormName.Focus(), System.TimeSpan.FromMilliseconds(150));
        };
    }

    private void SetSearchFocused(bool focused)
    {
        if (DataContext is AddFoodPageViewModel page) page.Add.IsSearchFocused = focused;
    }
}
