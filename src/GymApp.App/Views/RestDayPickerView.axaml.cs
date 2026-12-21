using Avalonia.Controls;
using Avalonia.Input;
using GymApp.App.ViewModels;

namespace GymApp.App.Views;

/// <summary>The exercise picker: a rest day's workout, Add to today, and the quick swap (Home and the Helper). While the search
/// field has the keyboard the chips and picks tray step aside (0.29.0); scrolling the list or Return closes the keyboard.</summary>
public partial class RestDayPickerView : UserControl
{
    public RestDayPickerView()
    {
        InitializeComponent();
        SearchBox.GotFocus += (_, _) => SetTyping(true);
        SearchBox.LostFocus += (_, _) => SetTyping(false);
        SearchBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Release(); e.Handled = true; } };
        List.ScrollChanged += (_, e) => { if (e.OffsetDelta.Y != 0 && SearchBox.IsFocused) Release(); };
    }

    private void SetTyping(bool typing)
    {
        if (DataContext is RestDayPickerViewModel vm) vm.IsTyping = typing;
    }

    // Moving the focus off the field closes the keyboard
    private void Release()
    {
        List.Focusable = true;
        List.Focus();
    }
}
