using Android.Content;
using Uri = Android.Net.Uri;
using GymApp.App;
using GymApp.Client;
using GymApp.Services;

namespace GymApp.Android;

/// <summary>The app's private files folder (files/GymApp, never visible to other apps) and a Keystore-encrypted token.</summary>
public sealed class AndroidPlatform(Context context) : PhonePlatform(BuiltSettings.ServerUrl)
{
    public override string DataDirectory { get; } = Path.Combine(context.FilesDir!.AbsolutePath, "GymApp");

    public override ITokenStore CreateTokenStore() => new KeystoreTokenStore(Path.Combine(DataDirectory, "session.token"));

    public override string? SystemBackupName => "Google";

    public override bool BackSendsEscape => true;

    public override INotificationScheduler CreateNotificationScheduler() => new AndroidNotificationScheduler(context);

    /// <summary>Android's "Remove animations" (or animator duration scale 0) setting.</summary>
    public override bool ReduceMotion =>
        global::Android.Provider.Settings.Global.GetFloat(context.ContentResolver, global::Android.Provider.Settings.Global.AnimatorDurationScale, 1f) == 0f;

    public override ILiveActivity CreateLiveActivity() => new AndroidLiveActivity(context);   // the ongoing workout notification (2f)

    public override ILocationProvider CreateLocationProvider() => new AndroidLocationProvider(context);

    public override IBarcodeScanner CreateBarcodeScanner() => new AndroidBarcodeScanner(context);   // food barcodes (Phase 26)

    public override IPushNotifications CreatePushNotifications() => new AndroidPushNotifications(context);   // Phase 22

    public override IHealthStore CreateHealthStore() => new AndroidHealthStore(context);   // Health Connect (Phase 23)

    public override bool CanOpenStorePage => true;

    /// <summary>The Play Store app at this app's page; the web page where there's no store app (an emulator).</summary>
    public override void OpenStorePage()
    {
        var id = context.PackageName;
        try { Open($"market://details?id={id}"); }
        catch (ActivityNotFoundException) { Open($"https://play.google.com/store/apps/details?id={id}"); }
    }

    /// <summary>The system's share sheet, from the app's context (so a new task).</summary>
    public override void Share(string text)
    {
        var send = new Intent(Intent.ActionSend).SetType("text/plain").PutExtra(Intent.ExtraText, text);
        context.StartActivity(Intent.CreateChooser(send, (string?)null)!.AddFlags(ActivityFlags.NewTask));
    }

    /// <summary>The share sheet with a PNG: written to the cache's "shared" folder (only the newest is kept) and handed
    /// out through the app's FileProvider (Resources/xml/file_paths.xml), with read access for the app picked.</summary>
    public override async Task ShareImageAsync(byte[] png, string fileName, string? text)
    {
        var folder = new Java.IO.File(context.CacheDir, "shared");
        if (folder.Exists()) foreach (var old in folder.ListFiles() ?? []) old.Delete();
        else folder.Mkdirs();
        var file = new Java.IO.File(folder, fileName);
        await File.WriteAllBytesAsync(file.AbsolutePath, png);
        var uri = AndroidX.Core.Content.FileProvider.GetUriForFile(context, $"{context.PackageName}.fileprovider", file)
                  ?? throw new InvalidOperationException("The image could not be shared.");
        var send = new Intent(Intent.ActionSend).SetType("image/png")
            .PutExtra(Intent.ExtraStream, uri)
            .AddFlags(ActivityFlags.GrantReadUriPermission);
        if (text is { Length: > 0 }) send.PutExtra(Intent.ExtraText, text);
        send.ClipData = ClipData.NewRawUri(fileName, uri);   // lets the chooser show the picture and pass on the read grant
        var chooser = Intent.CreateChooser(send, (string?)null)!
            .AddFlags(ActivityFlags.NewTask | ActivityFlags.GrantReadUriPermission);
        context.StartActivity(chooser);
    }

    private void Open(string url) =>
        context.StartActivity(new Intent(Intent.ActionView, Uri.Parse(url)).AddFlags(ActivityFlags.NewTask));
}
