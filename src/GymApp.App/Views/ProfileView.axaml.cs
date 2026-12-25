using System.Globalization;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using GymApp.App.ViewModels;
using GymApp.Core;

namespace GymApp.App.Views;

public partial class ProfileView : UserControl
{
    /// <summary>Below this content width the right column (home city, account, appearance) goes under the left.</summary>
    private const double TwoColumnMinWidth = 880;

    /// <summary>True when the bound index equals the parameter: marks a segmented option as the selected one.</summary>
    public static readonly IValueConverter IsIndex = new FuncValueConverter<int, object?, bool>((index, parameter) =>
        int.TryParse(parameter?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var p) && p == index);

    public ProfileView()
    {
        InitializeComponent();
        // The phones' pages (0.23.1): the view model shows them only when laid out for a phone
        SizeChanged += (_, _) => SyncPhone();
        AttachedToVisualTree += (_, _) => SyncPhone();
        DataContextChanged += (_, _) =>
        {
            if (_vm is not null) _vm.PropertyChanged -= OnVmChanged;
            _vm = DataContext as ProfileViewModel;
            if (_vm is not null) _vm.PropertyChanged += OnVmChanged;
            SyncPhone();
        };

        Columns.SizeChanged += (_, e) =>
        {
            Columns.Classes.Set("stack", e.NewSize.Width < TwoColumnMinWidth);
            Header.Classes.Set("stack", e.NewSize.Width < TwoColumnMinWidth);
        };

        // Enter submits, like the buttons (city search runs only on purpose: Nominatim allows one request a second)
        CityBox.KeyDown += (_, e) => Run(e, vm => vm.SearchCityCommand);
        PhoneWeightBox.KeyDown += (_, e) => Run(e, vm => vm.LogWeightCommand);
    }

    private async void OnOpenPrivacy(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (TopLevel.GetTopLevel(this) is { } top) await top.Launcher.LaunchUriAsync(new System.Uri(Credentials.PrivacyUrl));
        }
        catch (System.Exception) { }   // no browser to open: nothing to do here
    }

    private ProfileViewModel? _vm;

    private void SyncPhone()
    {
        if (_vm is not null) _vm.IsPhone = MainView.IsPhoneLayout(this);
    }

    // A new page starts at its top
    private void OnVmChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ProfileViewModel.Page)) Scroller.Offset = default;
    }

    private void Run(KeyEventArgs e, System.Func<ProfileViewModel, ICommand> command)
    {
        if (e.Key != Key.Enter || DataContext is not ProfileViewModel vm) return;
        var c = command(vm);
        if (c.CanExecute(null)) c.Execute(null);
    }
}
