using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymApp.Contracts;
using GymApp.Services;

namespace GymApp.App.ViewModels;

// Sign in with Google and Apple (Phase 28) in Profile: the Account card's Sign-in rows (link, unlink), "Add a password",
// and how an account without a password confirms the account forms (the provider's sheet instead of a password box).
public partial class ProfileViewModel
{
    private SocialSignInFlow? _social;
    private IReadOnlyList<string> _offered = [];

    public const string NoConfirmProviderMessage =
        "You sign in with Apple, so do this on your iPhone. Or log out, then use Forgot password on Log in to set a password.";

    /// <summary>Whether the account forms ask for the password. False only when the server said the account has none
    /// (Google or Apple only); unknown keeps the password boxes, as before Phase 28.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConfirmLabel), nameof(SaveEmailLabel), nameof(SavePasswordLabel), nameof(DeleteButtonLabel),
        nameof(PasswordRowText), nameof(PasswordButtonLabel), nameof(PasswordFormNote), nameof(CanConfirm), nameof(DeleteCancelSpan))]
    public partial bool AccountHasPassword { get; private set; } = true;

    /// <summary>The provider a password-less account confirms with on this phone; null when it can't (an Apple-only
    /// account on Android).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConfirmLabel), nameof(SaveEmailLabel), nameof(SavePasswordLabel), nameof(DeleteButtonLabel),
        nameof(PasswordFormNote), nameof(CanConfirm), nameof(DeleteCancelSpan))]
    public partial string? ConfirmProvider { get; private set; }

    /// <summary>Whether this phone can confirm an account change at all. When it can't, the forms show
    /// <see cref="NoConfirmProviderMessage"/> instead of their boxes and button.</summary>
    public bool CanConfirm => AccountHasPassword || ConfirmProvider is not null;

    /// <summary>Cancel takes the delete confirmation's whole row when there is no button beside it.</summary>
    public int DeleteCancelSpan => CanConfirm ? 1 : 2;

    private string ConfirmName => ConfirmProvider is { } p ? SocialTexts.Name(p) : "Google";
    public string ConfirmLabel => $"Confirm with {ConfirmName}";
    public string SaveEmailLabel => AccountHasPassword ? "Save email" : ConfirmLabel;
    public string SavePasswordLabel => AccountHasPassword ? "Save password" : ConfirmLabel;
    public string DeleteButtonLabel => AccountHasPassword ? "Delete everything" : $"Delete with {ConfirmName}";
    public string PasswordRowText => AccountHasPassword ? "Set" : "Not set";
    public string PasswordButtonLabel => AccountHasPassword ? "Change" : "Add a password";
    public string PasswordFormNote => AccountHasPassword || !CanConfirm ? ""
        : $"A password lets you sign in without {ConfirmName}, on any phone. You'll confirm it's you with {ConfirmName}.";

    // ===== The Sign-in rows =====
    [ObservableProperty] public partial bool ShowGoogleRow { get; private set; }
    [ObservableProperty] public partial bool ShowAppleRow { get; private set; }
    [ObservableProperty] public partial bool GoogleLinked { get; private set; }
    [ObservableProperty] public partial bool AppleLinked { get; private set; }
    [ObservableProperty] public partial bool CanToggleGoogle { get; private set; }
    [ObservableProperty] public partial bool CanToggleApple { get; private set; }
    /// <summary>Settings' Sign-in row: "Google, Password"; "3 ways" with all three, which don't fit on a small phone.</summary>
    [ObservableProperty] public partial string SignInSummary { get; private set; } = "";

    public string GoogleStatus => GoogleLinked ? "Linked" : "Not linked";
    public string AppleStatus => AppleLinked ? "Linked" : "Not linked";
    public string GoogleActionLabel => GoogleLinked ? "Unlink" : "Link";
    public string AppleActionLabel => AppleLinked ? "Unlink" : "Link";
    partial void OnGoogleLinkedChanged(bool value) { OnPropertyChanged(nameof(GoogleStatus)); OnPropertyChanged(nameof(GoogleActionLabel)); }
    partial void OnAppleLinkedChanged(bool value) { OnPropertyChanged(nameof(AppleStatus)); OnPropertyChanged(nameof(AppleActionLabel)); }

    // ===== Link / unlink, confirmed inline (the password, or the provider's sheet) =====
    private string? _pendingProvider;
    private bool _pendingLink;

    [ObservableProperty] public partial bool IsConfirmingSignIn { get; private set; }
    [ObservableProperty] public partial string SignInActionText { get; private set; } = "";
    [ObservableProperty] public partial string SignInConfirmLabel { get; private set; } = "";
    [ObservableProperty] public partial string SignInPassword { get; set; } = "";
    [ObservableProperty] public partial string? SignInError { get; set; }
    public PasswordVisibility SignInPasswordView { get; } = new();

    /// <summary>When Profile opens: which providers this phone and the server offer, and the account's own state. Asks
    /// the server (GET /v1/me) only where provider sign-in exists, so the desktop and the TestBench stay as they were.</summary>
    private async Task LoadSignInAsync()
    {
        try
        {
            RefreshSignIn();
            if (_social is null) return;
            _offered = await _social.ProvidersAsync();
            if (_offered.Count > 0 || _accounts.LinkedProviders.Count > 0 || _accounts.HasPassword == false)
                await _accounts.CheckUsernameChangeAsync();   // refreshes the account's cached details (HasPassword, providers)
            RefreshSignIn();
        }
        catch (Exception)
        {
            // Offline or refused: the rows show what was last known
        }
    }

    private void RefreshSignIn()
    {
        var linked = _accounts.LinkedProviders;
        AccountHasPassword = _accounts.HasPassword != false;
        ConfirmProvider = _social?.ConfirmProvider(linked);
        GoogleLinked = linked.Contains(SocialProviders.Google);
        AppleLinked = linked.Contains(SocialProviders.Apple);
        ShowGoogleRow = GoogleLinked || _offered.Contains(SocialProviders.Google);
        ShowAppleRow = AppleLinked || _offered.Contains(SocialProviders.Apple);
        // Linking needs the provider's sheet here; unlinking only the password or another provider; both need a way to confirm
        CanToggleGoogle = CanConfirm && (GoogleLinked || _social?.CanAsk(SocialProviders.Google) == true);
        CanToggleApple = CanConfirm && (AppleLinked || _social?.CanAsk(SocialProviders.Apple) == true);
        var names = new List<string>();
        if (AppleLinked) names.Add("Apple");
        if (GoogleLinked) names.Add("Google");
        if (AccountHasPassword) names.Add("Password");
        SignInSummary = names.Count > 2 ? $"{names.Count} ways" : string.Join(", ", names);
    }

    [RelayCommand]
    private void ToggleProvider(string provider)
    {
        Info = Error = null;
        _pendingProvider = provider;
        _pendingLink = !_accounts.LinkedProviders.Contains(provider);
        var name = SocialTexts.Name(provider);
        SignInActionText = _pendingLink
            ? AccountHasPassword
                ? $"Enter your password, then sign in with {name}."
                : $"Link {name}: sign in with {name}, then confirm it's you with {ConfirmName}."
            : AccountHasPassword
                ? _accounts.LinkedProviders.All(p => p == provider)
                    ? $"Enter your password to unlink {name}. You'll need it to sign in."
                    : $"Enter your password to unlink {name}."
                : $"Unlink {name}: confirm it's you with {ConfirmName}. You'll need another way to sign in.";
        SignInConfirmLabel = _pendingLink ? $"Link {name}" : AccountHasPassword ? $"Unlink {name}" : ConfirmLabel;
        SignInPassword = "";
        SignInError = null;
        IsConfirmingSignIn = true;
    }

    [RelayCommand]
    private void CancelSignInAction()
    {
        IsConfirmingSignIn = false;
        _pendingProvider = null;
        SignInPassword = "";
        SignInError = null;
    }

    [RelayCommand(CanExecute = nameof(CanChangeAccount))]
    private async Task ConfirmSignInActionAsync()
    {
        if (_pendingProvider is not { } provider) return;
        SignInError = null;
        if (AccountHasPassword && SignInPassword.Length == 0) { SignInError = "Enter your password."; return; }
        IsAccountBusy = true;
        try
        {
            AccountResult r;
            if (_pendingLink)
            {
                var asked = await AskProviderAsync(provider, e => SignInError = e);
                if (asked is null) return;
                SocialProof? current = null;
                if (!AccountHasPassword && (current = await ConfirmWithProviderAsync(e => SignInError = e)) is null) return;
                r = await _accounts.LinkSocialAsync(asked, AccountHasPassword ? SignInPassword : null, current);
            }
            else if (AccountHasPassword) r = await _accounts.UnlinkSocialAsync(provider, SignInPassword);
            else
            {
                if (await ConfirmWithProviderAsync(e => SignInError = e) is not { } proof) return;
                r = await _accounts.UnlinkSocialAsync(provider, null, proof);
            }
            if (!r.Success) { SignInError = r.Error; return; }
            var name = SocialTexts.Name(provider);
            CancelSignInAction();
            RefreshSignIn();
            Info = _pendingLink ? $"{name} linked. It signs you in straight away now." : $"{name} unlinked.";
        }
        catch (Exception)
        {
            SignInError = "Could not change your sign-in. Try again.";
        }
        finally
        {
            IsAccountBusy = false;
        }
    }

    /// <summary>The proof an account without a password gives for an account change: its provider's sheet. Null (and
    /// a message through <paramref name="showError"/>, unless the user just closed the sheet) when there is none.</summary>
    private Task<SocialProof?> ConfirmWithProviderAsync(Action<string?> showError)
    {
        if (ConfirmProvider is not { } provider)
        {
            showError(NoConfirmProviderMessage);
            return Task.FromResult<SocialProof?>(null);
        }
        return AskProviderAsync(provider, showError);
    }

    private async Task<SocialProof?> AskProviderAsync(string provider, Action<string?> showError)
    {
        if (_social is null) { showError(SocialTexts.Unsupported); return null; }
        var asked = await _social.AskAsync(provider);
        if (asked.Status == SocialAskStatus.Failed) showError(asked.Error);
        return asked.Status == SocialAskStatus.Ok ? asked.Proof : null;
    }
}
