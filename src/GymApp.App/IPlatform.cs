using System.Collections.Generic;
using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using GymApp.App.ViewModels;
using GymApp.Client;
using GymApp.Services;

namespace GymApp.App;

/// <summary>
/// What differs between the heads (desktop, Android, iOS), so the shared code never asks the system itself. Each
/// head sets <see cref="GymApplication.Platform"/> before Avalonia starts.
/// </summary>
public interface IPlatform
{
    /// <summary>Where the database, errors.log and the inbox live. Desktop: <c>AppDbContext.DefaultDataDirectory</c>
    /// (GYMAPP_DATA_DIR still overrides it there).</summary>
    string DataDirectory { get; }

    /// <summary>For files that can be fetched again (the map tiles, 0.29.0): the system may empty it and it stays out of
    /// backups. Phones: the app's cache folder.</summary>
    string CacheDirectory => System.IO.Path.Combine(DataDirectory, "cache");

    /// <summary>The server address the build was published with, or null (a Debug build uses localhost).</summary>
    string? ServerUrl { get; }

    /// <summary>"GainStreak 0.15.6 on Darwin … (Arm64)", stamped on errors.log entries and error reports.</summary>
    string AppVersionDescription { get; }

    /// <summary>The stored session token. Desktop: a file only this user can read; phones: the Keychain or Keystore.</summary>
    ITokenStore CreateTokenStore();

    /// <summary>Whether "Show log file" can open the data folder (Finder or Explorer). False on phones.</summary>
    bool CanShowLogFolder { get; }

    /// <summary>Opens the data folder. Throws when it can't; the caller says where the log is instead.</summary>
    void ShowLogFolder();

    /// <summary>Whether the "please update" banner can open the app's store page. False on desktop (Velopack updates).</summary>
    bool CanOpenStorePage { get; }

    void OpenStorePage();

    /// <summary>Called first on the UI thread, before any window or view exists. Desktop: the macOS Dock icon.</summary>
    void OnFrameworkReady();

    /// <summary>Desktop only (the classic lifetime): the window around <paramref name="content"/>, the main view or,
    /// with <paramref name="isStartupError"/>, the message that the app can't start.</summary>
    Window CreateWindow(Control content, bool isStartupError);

    /// <summary>Called once the shell exists. Desktop: starts the update download, which offers "Restart now"
    /// through <see cref="MainViewModel.RestartForUpdate"/>.</summary>
    void OnShellReady(MainViewModel shell, ErrorLog log);

    /// <summary>Phones log workouts only through the live workout on Home (Phase 18); the desktop keeps the "I went
    /// today" check-in. Decided by the head, never by the window's width.</summary>
    bool HasLiveWorkout { get; }

    /// <summary>Badges (Phase 25) are on the phones only: their screens and entry points hide elsewhere. The badges
    /// are still worked out and stored everywhere (shared services); the desktop just shows none.</summary>
    bool HasBadges => false;

    /// <summary>The food log (Phase 26): the Calories diary, the Add food sheet and Home's Add food button. The phones and, from 0.27.2, the desktop.
    /// A head without it keeps the one-number form. Decided by the head, never by the window's width.</summary>
    bool HasFoodLog => false;

    /// <summary>Changing your username (Phase 28): the phones only, as Settings' Username row and its sheet. The
    /// desktop (frozen) hides it; the TestBench turns it on. Decided by the head, never by the window's width.</summary>
    bool HasUsernameChange => false;

    /// <summary>Backup and restore (0.28.0): the phones only, as Settings' Backup and restore row and its sheet. The
    /// desktop (frozen) hides it; the TestBench turns it on.</summary>
    bool HasBackup => false;

    /// <summary>Tips (0.28.0, backlog 5): the "How to do it" sheet on the live card and the exercise page, and the Tips
    /// screen beside the Workouts title. The phones only; the desktop (frozen) hides them, the TestBench turns them on.</summary>
    bool HasTips => false;

    /// <summary>The weekly recap (0.28.0): Home's "Recap ›" link and line on This week, the Monday/Tuesday "last week" card
    /// and the Recap screen. The phones only; the desktop (frozen) hides them, the TestBench turns them on.</summary>
    bool HasRecap => false;

    /// <summary>The system back button also arrives as an Escape key press (Android). The shell then drops Escape, or
    /// one press would go back twice: once in a sheet's own Escape handler, once through BackRequested.</summary>
    bool BackSendsEscape => false;

    /// <summary>The phone's own system backup, named in the Backup and restore sheet: "iCloud" on iOS, "Google" on
    /// Android; null elsewhere.</summary>
    string? SystemBackupName => null;

    /// <summary>Sign in with Google and Apple (Phase 28): the provider's sheet. Android: Google; iPhone: Apple and
    /// Google. The desktop and the TestBench have none, so no provider button shows there.</summary>
    ISocialSignIn CreateSocialSignIn() => NoSocialSignIn.Instance;

    /// <summary>The camera barcode scanner for the food log (Phase 26): iOS and Android have one; the desktop's is a no-op.</summary>
    IBarcodeScanner CreateBarcodeScanner() => new NoBarcodeScanner();

    /// <summary>Reads a nutrition label photo with on-device text recognition (0.29.0): iOS and Android have one; the desktop's is a no-op.</summary>
    ILabelTextReader CreateLabelTextReader() => new NoLabelTextReader();

    /// <summary>The reminders' local notifications (16g); the desktop's does nothing.</summary>
    INotificationScheduler CreateNotificationScheduler();

    /// <summary>The position for "verified at gym" (18c); the desktop's has none (the TestBench's is a fake).</summary>
    ILocationProvider CreateLocationProvider();

    /// <summary>The phone's "reduce motion" setting (0.28.0): animations that move the page (the scroll up to the progress
    /// ring) are skipped and the ring just updates. False where there is no such setting.</summary>
    bool ReduceMotion => false;

    /// <summary>The workout's Live Activity on iOS (0.20.0); every other head shows none.</summary>
    ILiveActivity CreateLiveActivity() => new NoLiveActivity();

    /// <summary>The Home Screen widgets and Control Center controls on iOS (Phase 24); every other head has none.</summary>
    IHomeWidgets CreateHomeWidgets() => new NoHomeWidgets();

    /// <summary>Apple Health on iOS (Phase 20), Health Connect on Android (Phase 23); the desktop has none.</summary>
    IHealthStore CreateHealthStore() => new NoHealthStore();

    /// <summary>Friend notifications through APNs or FCM (Phase 22); the desktop has none, so Profile and Friends hide them.</summary>
    IPushNotifications CreatePushNotifications() => NoPushNotifications.Instance;

    /// <summary>Whether <see cref="Share"/> opens the system's share sheet (phones). The desktop has Copy link only.</summary>
    bool CanShare => false;

    /// <summary>The system's share sheet with <paramref name="text"/> (an invite link, Phase 21).</summary>
    void Share(string text) { }

    /// <summary>Whether <see cref="ShareImageAsync"/> opens the system's share sheet with a picture (the weekly recap's
    /// share image, 0.28.0). The phones; the desktop (frozen) can't, so its Share buttons hide.</summary>
    bool CanShareImage => false;

    /// <summary>The system's share sheet with a PNG (<paramref name="png"/>, named <paramref name="fileName"/> where the
    /// target shows a name) and an optional <paramref name="text"/>. Throws when the sheet can't open.</summary>
    Task ShareImageAsync(byte[] png, string fileName, string? text) =>
        throw new NotSupportedException("This device can't share images.");

    /// <summary>Whether <see cref="ShareFilesAsync"/> opens the system's share sheet with files (the spreadsheet export on
    /// the Backup and restore sheet, 0.28.0). The phones; the desktop (frozen) can't, so the section hides.</summary>
    bool CanShareFiles => false;

    /// <summary>The system's share sheet with all <paramref name="files"/> together (Save to Files, Drive, mail). Throws
    /// when the sheet can't open.</summary>
    Task ShareFilesAsync(IReadOnlyList<(string FileName, byte[] Content, string MimeType)> files) =>
        throw new NotSupportedException("This device can't share files.");
}
