using Avalonia.Controls;
using GymApp.App;
using GymApp.App.ViewModels;
using GymApp.Client;
using GymApp.Data;
using GymApp.Services;

namespace GymApp.Tests;

/// <summary>A head for tests: the data folder follows GYMAPP_DATA_DIR (see <see cref="TempDataDirectory"/>), the token
/// lives in memory, and "Show log file" records that it was asked.</summary>
public sealed class FakePlatform : IPlatform
{
    public string DataDirectory => AppDbContext.DefaultDataDirectory;
    public string? ServerUrl => null;
    public string AppVersionDescription => "GainStreak test";
    public ITokenStore CreateTokenStore() => new MemoryTokenStore();

    public bool CanShowLogFolder { get; set; } = true;
    public int LogFolderShown { get; private set; }
    public bool FailToShowLogFolder { get; set; }

    public void ShowLogFolder()
    {
        if (FailToShowLogFolder) throw new InvalidOperationException("no file manager");
        LogFolderShown++;
    }

    public bool CanOpenStorePage { get; set; }

    public bool CanShare { get; set; }
    public List<string> Shared { get; } = [];
    public void Share(string text) => Shared.Add(text);
    public bool CanShareImage { get; set; }
    public bool FailToShareImage { get; set; }
    public List<(byte[] Png, string FileName, string? Text)> SharedImages { get; } = [];
    public Task ShareImageAsync(byte[] png, string fileName, string? text)
    {
        if (FailToShareImage) throw new InvalidOperationException("no share sheet");
        SharedImages.Add((png, fileName, text));
        return Task.CompletedTask;
    }
    public bool CanShareFiles { get; set; }
    public bool FailToShareFiles { get; set; }
    public List<IReadOnlyList<(string FileName, byte[] Content, string MimeType)>> SharedFiles { get; } = [];
    public Task ShareFilesAsync(IReadOnlyList<(string FileName, byte[] Content, string MimeType)> files)
    {
        if (FailToShareFiles) throw new InvalidOperationException("no share sheet");
        SharedFiles.Add(files);
        return Task.CompletedTask;
    }
    public int StorePageOpened { get; private set; }
    public void OpenStorePage() => StorePageOpened++;

    public bool HasLiveWorkout { get; set; }
    public bool HasBadges { get; set; }
    public bool HasFoodLog { get; set; }
    public bool HasTips { get; set; }
    public bool HasRecap { get; set; }
    public bool BackSendsEscape { get; set; }
    /// <summary>The provider sheets (Phase 28); none unless a test sets one.</summary>
    public ISocialSignIn SocialSignIn { get; set; } = NoSocialSignIn.Instance;
    ISocialSignIn IPlatform.CreateSocialSignIn() => SocialSignIn;
    public IBarcodeScanner Scanner { get; set; } = new NoBarcodeScanner();
    IBarcodeScanner IPlatform.CreateBarcodeScanner() => Scanner;

    /// <summary>The reminders' scheduler; none unless a test sets one.</summary>
    public INotificationScheduler Notifications { get; set; } = NoNotificationScheduler.Instance;
    public INotificationScheduler CreateNotificationScheduler() => Notifications;
    public ILocationProvider Location { get; set; } = NoLocationProvider.Instance;
    public ILocationProvider CreateLocationProvider() => Location;
    /// <summary>Friend notifications' phone side (Phase 22); none unless a test sets one.</summary>
    public IPushNotifications Push { get; set; } = NoPushNotifications.Instance;
    public IPushNotifications CreatePushNotifications() => Push;
    public void OnFrameworkReady() { }
    public Window CreateWindow(Control content, bool isStartupError) => throw new NotSupportedException();
    public void OnShellReady(MainViewModel shell, ErrorLog log) { }
}
