using Android.Content;
using Android.OS;
using Uri = Android.Net.Uri;
using GymApp.App;
using GymApp.Client;
using GymApp.Services;

namespace GymApp.Android;

/// <summary>The app's private files folder (files/GymApp, never visible to other apps) and a Keystore-encrypted token.</summary>
public sealed class AndroidPlatform(Context context) : PhonePlatform(BuiltSettings.ServerUrl)
{
    public override string DataDirectory { get; } = Path.Combine(context.FilesDir!.AbsolutePath, "GymApp");

    public override string CacheDirectory { get; } = Path.Combine(context.CacheDir!.AbsolutePath, "GymApp");

    public override ITokenStore CreateTokenStore() => new KeystoreTokenStore(Path.Combine(DataDirectory, "session.token"));

    public override string? SystemBackupName => "Google";

    public override bool BackSendsEscape => true;

    public override INotificationScheduler CreateNotificationScheduler() => new AndroidNotificationScheduler(context);

    /// <summary>Android's "Remove animations" (or animator duration scale 0) setting.</summary>
    public override bool ReduceMotion =>
        global::Android.Provider.Settings.Global.GetFloat(context.ContentResolver, global::Android.Provider.Settings.Global.AnimatorDurationScale, 1f) == 0f;

    public override ILiveActivity CreateLiveActivity() => new AndroidLiveActivity(context);   // the ongoing workout notification (2f)

    public override ISocialSignIn CreateSocialSignIn() => new AndroidSocialSignIn();   // Sign in with Google (28c)

    public override ILocationProvider CreateLocationProvider() => new AndroidLocationProvider(context);

    public override IBarcodeScanner CreateBarcodeScanner() => new AndroidBarcodeScanner(context);   // food barcodes (Phase 26)
    public override ILabelTextReader CreateLabelTextReader() => new AndroidLabelTextReader(context);   // nutrition labels (0.29.0)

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

    /// <summary>The cache's "shared" folder (Resources/xml/file_paths.xml), emptied so only what is shared now is kept.</summary>
    private Java.IO.File FreshSharedFolder()
    {
        var folder = new Java.IO.File(context.CacheDir, "shared");
        if (folder.Exists()) foreach (var old in folder.ListFiles() ?? []) old.Delete();
        else folder.Mkdirs();
        return folder;
    }

    /// <summary>Writes <paramref name="content"/> to the shared folder and returns the FileProvider's address for it.</summary>
    private async Task<Uri> WriteSharedAsync(Java.IO.File folder, string fileName, byte[] content)
    {
        var file = new Java.IO.File(folder, fileName);
        await File.WriteAllBytesAsync(file.AbsolutePath, content);
        return AndroidX.Core.Content.FileProvider.GetUriForFile(context, $"{context.PackageName}.fileprovider", file)
               ?? throw new InvalidOperationException("The file could not be shared.");
    }

    /// <summary>The chooser for <paramref name="send"/>, with read access for the app picked.</summary>
    private void StartChooser(Intent send)
    {
        var chooser = Intent.CreateChooser(send, (string?)null)!
            .AddFlags(ActivityFlags.NewTask | ActivityFlags.GrantReadUriPermission);
        context.StartActivity(chooser);
    }

    /// <summary>The share sheet with a PNG: written to the cache's "shared" folder (only the newest is kept) and handed
    /// out through the app's FileProvider, with read access for the app picked.</summary>
    public override async Task ShareImageAsync(byte[] png, string fileName, string? text)
    {
        var uri = await WriteSharedAsync(FreshSharedFolder(), fileName, png);
        var send = new Intent(Intent.ActionSend).SetType("image/png")
            .PutExtra(Intent.ExtraStream, uri)
            .AddFlags(ActivityFlags.GrantReadUriPermission);
        if (text is { Length: > 0 }) send.PutExtra(Intent.ExtraText, text);
        send.ClipData = ClipData.NewRawUri(fileName, uri);   // lets the chooser show the picture and pass on the read grant
        StartChooser(send);
    }

    /// <summary>The share sheet with several files at once (ACTION_SEND_MULTIPLE), the same folder and FileProvider.</summary>
    public override async Task ShareFilesAsync(IReadOnlyList<(string FileName, byte[] Content, string MimeType)> files)
    {
        var folder = FreshSharedFolder();
        var uris = new List<IParcelable>();
        foreach (var (name, content, _) in files) uris.Add(await WriteSharedAsync(folder, name, content));
        var send = new Intent(Intent.ActionSendMultiple).SetType(files[0].MimeType)
            .PutParcelableArrayListExtra(Intent.ExtraStream, uris)
            .AddFlags(ActivityFlags.GrantReadUriPermission);
        var clip = ClipData.NewRawUri(files[0].FileName, (Uri)uris[0]);
        for (var i = 1; i < uris.Count; i++) clip!.AddItem(new ClipData.Item((Uri)uris[i]));
        send.ClipData = clip;
        StartChooser(send);
    }

    private void Open(string url) =>
        context.StartActivity(new Intent(Intent.ActionView, Uri.Parse(url)).AddFlags(ActivityFlags.NewTask));
}
