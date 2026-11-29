using Avalonia.Controls;
using Avalonia.Input;
using GymApp.App.ViewModels;

namespace GymApp.App.Views;

/// <summary>The Backup and restore sheet (0.28.0). Escape and a tap on the dimmed page close it, except while a
/// backup or restore runs.</summary>
public partial class BackupSheetView : UserControl
{
    public BackupSheetView()
    {
        InitializeComponent();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && DataContext is BackupSheetViewModel { CanClose: true } vm) { vm.CloseCommand.Execute(null); e.Handled = true; }
        };
        Scrim.PointerPressed += (_, e) =>
        {
            if (e.Source == Scrim && DataContext is BackupSheetViewModel { CanClose: true } vm) { vm.CloseCommand.Execute(null); e.Handled = true; }
        };
    }
}
