using Avalonia.Controls;

namespace GymApp.App.Views;

/// <summary>That email has an account (Phase 28): the password once, then the provider is linked.</summary>
public partial class LinkExistingAccountView : UserControl
{
    public LinkExistingAccountView()
    {
        InitializeComponent();
        FormKeys.Attach(this);
    }
}
