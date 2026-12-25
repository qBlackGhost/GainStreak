using Foundation;
using UIKit;
using GymApp.App;
using GymApp.Client;
using GymApp.Services;

namespace GymApp.iOS;

/// <summary>Library/Application Support/GymApp for the data (in the phone's backup, but not shown in the Files app the
/// way Documents is) and the Keychain for the token.</summary>
public sealed class IosPlatform() : PhonePlatform(BuiltSettings.ServerUrl)
{
    public override string DataDirectory { get; } = Path.Combine(
        NSFileManager.DefaultManager.GetUrls(NSSearchPathDirectory.ApplicationSupportDirectory, NSSearchPathDomain.User)[0].Path!,
        "GymApp");

    public override string CacheDirectory { get; } = Path.Combine(
        NSFileManager.DefaultManager.GetUrls(NSSearchPathDirectory.CachesDirectory, NSSearchPathDomain.User)[0].Path!,
        "GymApp");

    public override ITokenStore CreateTokenStore() => new KeychainTokenStore();

    public override string? SystemBackupName => "iCloud";

    public override INotificationScheduler CreateNotificationScheduler() => new IosNotificationScheduler();

    public override ILocationProvider CreateLocationProvider() => new IosLocationProvider();

    public override bool ReduceMotion => UIAccessibility.IsReduceMotionEnabled;

    public override ILiveActivity CreateLiveActivity() => new IosLiveActivity();

    public override IHealthStore CreateHealthStore() => new IosHealthStore();   // Apple Health (Phase 20)

    public override IHomeWidgets CreateHomeWidgets() => new IosHomeWidgets();   // Home Screen widgets (Phase 24)

    public override IBarcodeScanner CreateBarcodeScanner() => new IosBarcodeScanner();   // food barcodes (Phase 26)
    public override ILabelTextReader CreateLabelTextReader() => new IosLabelTextReader();   // nutrition labels (0.29.0)

    public override IPushNotifications CreatePushNotifications() => new IosPushNotifications();   // friend notifications (Phase 22)

    public override ISocialSignIn CreateSocialSignIn() => new IosSocialSignIn();   // Apple and Google sign-in (Phase 28)

    /// <summary>Only once the App Store listing exists (<c>GymAppAppStoreId</c>, 16h).</summary>
    public override bool CanOpenStorePage => BuiltSettings.AppStoreId.Length > 0;

    public override void OpenStorePage() =>
        UIApplication.SharedApplication.OpenUrl(new NSUrl($"itms-apps://apps.apple.com/app/id{BuiltSettings.AppStoreId}"),
            new UIApplicationOpenUrlOptions(), null);

    /// <summary>The system's share sheet over the app's window. On an iPad it hangs from the middle of the screen.</summary>
    public override void Share(string text) => Present([new NSString(text)]);

    /// <summary>The share sheet with the picture itself (so "Save Image" adds it to Photos, which asks once through
    /// NSPhotoLibraryAddUsageDescription), and the text when there is one.</summary>
    public override Task ShareImageAsync(byte[] png, string fileName, string? text)
    {
        var image = UIImage.LoadFromData(NSData.FromArray(png)) ?? throw new InvalidOperationException("The image could not be read.");
        NSObject[] items = text is { Length: > 0 } ? [image, new NSString(text)] : [image];
        if (!Present(items)) throw new InvalidOperationException("There is no window to share from.");
        return Task.CompletedTask;
    }

    /// <summary>The share sheet with the files, written to a fresh temp folder (the system copies them out when the
    /// target needs them). Older folders from earlier exports are removed first.</summary>
    public override Task ShareFilesAsync(IReadOnlyList<(string FileName, byte[] Content, string MimeType)> files)
    {
        var root = Path.Combine(Path.GetTempPath(), "gymapp-export");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        var folder = Path.Combine(root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var items = new List<NSObject>();
        foreach (var (name, content, _) in files)
        {
            var path = Path.Combine(folder, name);
            File.WriteAllBytes(path, content);
            items.Add(NSUrl.FromFilename(path));
        }
        if (!Present([.. items])) throw new InvalidOperationException("There is no window to share from.");
        return Task.CompletedTask;
    }

    private static bool Present(NSObject[] items)
    {
        var root = UIApplication.SharedApplication.ConnectedScenes.OfType<UIWindowScene>()
            .SelectMany(s => s.Windows).FirstOrDefault(w => w.IsKeyWindow)?.RootViewController;
        if (root is null) return false;
        while (root.PresentedViewController is { } shown) root = shown;
        var sheet = new UIActivityViewController(items, null);
        if (sheet.PopoverPresentationController is { } popover)
        {
            popover.SourceView = root.View;
            popover.SourceRect = new CoreGraphics.CGRect(root.View!.Bounds.GetMidX(), root.View.Bounds.GetMidY(), 0, 0);
            popover.PermittedArrowDirections = 0;
        }
        root.PresentViewController(sheet, true, null);
        return true;
    }
}
