using Android.App;
using Android.Content;
using Android.Gms.Tasks;
using Android.Graphics;
using GymApp.App;
using GymApp.Core;
using Xamarin.Google.MLKit.Vision.Common;
using Xamarin.Google.MLKit.Vision.Text;
using Xamarin.Google.MLKit.Vision.Text.Latin;
using Google.MLKit.Vision.Documentscanner;

namespace GymApp.Android;

/// <summary>
/// Reads a nutrition label on Android (0.29.0): Google's document scanner (Play services; it shows its own camera screen with a
/// gallery button, crops the page and needs no camera permission), then ML Kit's Latin text recognition on the phone. The scanner
/// and the model come from Play services, so the app grows by little. Camera and gallery are one screen here, so both buttons on the
/// add page open it. The pieces of text are joined into table rows by <see cref="OcrRows"/>.
/// </summary>
public sealed class AndroidLabelTextReader(Context context) : ILabelTextReader
{
    public bool IsSupported => true;
    public string? Problem { get; private set; }

    public async Task<string?> ReadAsync(LabelPhotoSource source)
    {
        Problem = null;
        try
        {
            var activity = MainActivity.Current ?? throw new InvalidOperationException("No activity.");
            var options = new GmsDocumentScannerOptions.Builder()
                .SetGalleryImportAllowed(true)!
                .SetPageLimit(1)!
                .SetResultFormats(GmsDocumentScannerOptions.ResultFormatJpeg)!
                .SetScannerMode(GmsDocumentScannerOptions.ScannerModeBase)!
                .Build();
            var client = GmsDocumentScanning.GetClient(options);
            var sender = await Await<IntentSender>(client.GetStartScanIntent(activity));
            var data = await MainActivity.StartScanAsync(sender);
            if (data is null) return null;   // cancelled

            var result = GmsDocumentScanningResult.FromActivityResultIntent(data);
            var uri = result?.Pages?.FirstOrDefault()?.ImageUri;
            if (uri is null) return null;

            using var bitmap = await System.Threading.Tasks.Task.Run(() => LoadBitmap(uri));
            var image = InputImage.FromBitmap(bitmap, 0);
            var recognizer = TextRecognition.GetClient(TextRecognizerOptions.DefaultOptions);
            var text = await Await<Text>(recognizer.Process(image));
            var boxes = new List<OcrBox>();
            foreach (var block in text.TextBlocks)
                foreach (var line in block.Lines)
                {
                    var b = line.BoundingBox;
                    if (b is null) continue;
                    boxes.Add(new OcrBox(line.Text, b.Left, b.CenterY(), b.Height(), b.Width()));
                }
            return OcrRows.ToText(boxes);
        }
        catch (Exception e)
        {
            // "Waiting for the ... module to be downloaded": Play services is still fetching the scanner or the model
            Problem = e.Message.Contains("module", StringComparison.OrdinalIgnoreCase) || e.Message.Contains("download", StringComparison.OrdinalIgnoreCase)
                ? "The scanner is getting ready. Try again in a minute, or enter it by hand."
                : "Could not read that photo. Try again, or enter it by hand.";
            return null;
        }
    }

    private Bitmap LoadBitmap(global::Android.Net.Uri uri)
    {
        using var stream = context.ContentResolver!.OpenInputStream(uri) ?? throw new InvalidOperationException("No image.");
        return BitmapFactory.DecodeStream(stream) ?? throw new InvalidOperationException("No image.");
    }

    /// <summary>A Play services task as a .NET task.</summary>
    private static System.Threading.Tasks.Task<T> Await<T>(global::Android.Gms.Tasks.Task task) where T : Java.Lang.Object
    {
        var done = new TaskCompletionSource<T>();
        var listener = new TaskListener<T>(done);
        task.AddOnSuccessListener(listener).AddOnFailureListener(listener);
        return done.Task;
    }

    private sealed class TaskListener<T>(TaskCompletionSource<T> done) : Java.Lang.Object, IOnSuccessListener, IOnFailureListener
        where T : Java.Lang.Object
    {
        public void OnSuccess(Java.Lang.Object? result) => done.TrySetResult((T)result!);
        public void OnFailure(Java.Lang.Exception e) => done.TrySetException(new InvalidOperationException(e.Message));
    }
}
