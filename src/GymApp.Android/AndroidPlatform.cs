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

    private void Open(string url) =>
        context.StartActivity(new Intent(Intent.ActionView, Uri.Parse(url)).AddFlags(ActivityFlags.NewTask));
}
