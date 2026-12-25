using System.Collections.Generic;
using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using GymApp.App.ViewModels;
using GymApp.Client;
using GymApp.Services;

namespace GymApp.App;

/// <summary>What the Android and iOS heads have in common: no folders to open, no windows, the stores install
/// updates. Each head adds its data folder and token store.</summary>
public abstract class PhonePlatform(string? serverUrl) : IPlatform
{
    public abstract string DataDirectory { get; }

    public abstract string CacheDirectory { get; }

    public string? ServerUrl => serverUrl is { Length: > 0 } ? serverUrl : null;

    public string AppVersionDescription => AppVersion.Description;

    public abstract ITokenStore CreateTokenStore();

    public bool CanShowLogFolder => false;

    public void ShowLogFolder() => throw new NotSupportedException("Phones have no folder to open; Feedback attaches the log.");

    /// <summary>The 426 banner's "Update" button (16f): the head opens its store listing.</summary>
    public abstract bool CanOpenStorePage { get; }

    public abstract void OpenStorePage();

    public virtual void OnFrameworkReady() { }

    public Window CreateWindow(Control content, bool isStartupError) =>
        throw new NotSupportedException("Phones show a single view, not windows.");

    public virtual void OnShellReady(MainViewModel shell, ErrorLog log) { }

    public bool HasLiveWorkout => true;

    public virtual bool ReduceMotion => false;

    public bool HasBadges => true;

    public bool HasFoodLog => true;

    public bool HasUsernameChange => true;
    public bool HasBackup => true;
    public bool HasTips => true;
    public bool HasRecap => true;
    public virtual bool BackSendsEscape => false;
    public virtual string? SystemBackupName => null;

    /// <summary>The head's camera scanner (Phase 26); iOS and Android override it.</summary>
    public virtual IBarcodeScanner CreateBarcodeScanner() => new NoBarcodeScanner();

    /// <summary>The head's on-device label reader (0.29.0); iOS and Android override it.</summary>
    public virtual ILabelTextReader CreateLabelTextReader() => new NoLabelTextReader();

    public abstract INotificationScheduler CreateNotificationScheduler();

    public abstract ILocationProvider CreateLocationProvider();

    /// <summary>iOS's Live Activity (0.20.0); Android has none yet.</summary>
    public virtual ILiveActivity CreateLiveActivity() => new NoLiveActivity();

    /// <summary>iOS's Home Screen widgets (Phase 24); Android has none.</summary>
    public virtual IHomeWidgets CreateHomeWidgets() => new NoHomeWidgets();

    /// <summary>Virtual so the heads' own sheets are the ones used: a plain method in a head wouldn't replace
    /// <see cref="IPlatform"/>'s default, and the buttons would never show.</summary>
    public virtual ISocialSignIn CreateSocialSignIn() => NoSocialSignIn.Instance;

    /// <summary>Apple Health on iOS (Phase 20), Health Connect on Android (Phase 23).</summary>
    public virtual IHealthStore CreateHealthStore() => new NoHealthStore();

    /// <summary>Friend notifications (Phase 22): each head adds its own in 22e; none until then.</summary>
    public virtual IPushNotifications CreatePushNotifications() => NoPushNotifications.Instance;

    /// <summary>Phones share through the system's share sheet (Phase 21).</summary>
    public bool CanShare => true;

    public abstract void Share(string text);

    /// <summary>The weekly recap's share image (0.28.0): the share sheet with a PNG.</summary>
    public bool CanShareImage => true;

    public abstract Task ShareImageAsync(byte[] png, string fileName, string? text);

    /// <summary>The spreadsheet export (0.28.0): the share sheet with the CSV files.</summary>
    public bool CanShareFiles => true;

    public abstract Task ShareFilesAsync(IReadOnlyList<(string FileName, byte[] Content, string MimeType)> files);

    /// <summary>Debug builds: point the server address at <paramref name="debugServerUrl"/> (the Mac as the emulator or
    /// Simulator sees it) through the same override the desktop's GYMAPP_SERVER_URL uses. Call before Avalonia starts.</summary>
    public static void UseDebugServer(string debugServerUrl)
    {
#if DEBUG
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(ServerAddress.EnvironmentVariable)))
            Environment.SetEnvironmentVariable(ServerAddress.EnvironmentVariable, debugServerUrl);
#endif
    }
}
