using CoreGraphics;
using Foundation;
using GymApp.App;
using GymApp.Core;
using ImageIO;
using UIKit;
using Vision;

namespace GymApp.iOS;

/// <summary>
/// Reads a nutrition label on iOS (0.29.0): the system camera (or the photo library) via <c>UIImagePickerController</c>, then Apple's
/// Vision text recognition on the phone itself (no network, no cost). The pieces of text are joined into table rows by
/// <see cref="OcrRows"/>. The system camera asks for permission the first time (the <c>NSCameraUsageDescription</c> text); the
/// photo library needs none. The Simulator has no camera: "Take photo" says so and "Choose from photos" works.
/// </summary>
public sealed class IosLabelTextReader : ILabelTextReader
{
    public bool IsSupported => true;
    public string? Problem { get; private set; }

    public async Task<string?> ReadAsync(LabelPhotoSource source)
    {
        Problem = null;
        var wantCamera = source == LabelPhotoSource.Camera;
        if (wantCamera && !UIImagePickerController.IsSourceTypeAvailable(UIImagePickerControllerSourceType.Camera))
        {
            Problem = "This phone has no camera available. Choose a photo instead.";
            return null;
        }
        if (wantCamera)
        {
            var status = AVFoundation.AVCaptureDevice.GetAuthorizationStatus(AVFoundation.AVAuthorizationMediaType.Video);
            if (status is AVFoundation.AVAuthorizationStatus.Denied or AVFoundation.AVAuthorizationStatus.Restricted)
            {
                Problem = "Camera access is off. Turn it on in Settings, or choose a photo.";
                return null;
            }
        }

        var image = await PickAsync(wantCamera);
        if (image is null) return null;   // cancelled
        try
        {
            return await Task.Run(() => Recognise(image));
        }
        catch (Exception)
        {
            Problem = "Could not read that photo. Try again, or enter it by hand.";
            return null;
        }
    }

    private static Task<UIImage?> PickAsync(bool camera)
    {
        var result = new TaskCompletionSource<UIImage?>();
        UIApplication.SharedApplication.InvokeOnMainThread(() =>
        {
            var top = TopController();
            if (top is null) { result.TrySetResult(null); return; }
            var picker = new UIImagePickerController
            {
                SourceType = camera ? UIImagePickerControllerSourceType.Camera : UIImagePickerControllerSourceType.PhotoLibrary,
                AllowsEditing = false,
                ModalPresentationStyle = UIModalPresentationStyle.FullScreen,
            };
            var del = new PickerDelegate(result);
            picker.Delegate = del;
            _alive = del;   // the picker holds its delegate weakly
            top.PresentViewController(picker, true, null);
        });
        return result.Task;
    }

    private static PickerDelegate? _alive;

    private static UIViewController? TopController()
    {
        var top = UIApplication.SharedApplication.ConnectedScenes.OfType<UIWindowScene>()
            .SelectMany(s => s.Windows).FirstOrDefault(w => w.IsKeyWindow)?.RootViewController;
        while (top?.PresentedViewController is { } next) top = next;
        return top;
    }

    private sealed class PickerDelegate(TaskCompletionSource<UIImage?> result) : UIImagePickerControllerDelegate
    {
        public override void FinishedPickingMedia(UIImagePickerController picker, NSDictionary info)
        {
            var image = info[UIImagePickerController.OriginalImage] as UIImage;
            picker.DismissViewController(true, () => result.TrySetResult(image));
        }

        public override void Canceled(UIImagePickerController picker) =>
            picker.DismissViewController(true, () => result.TrySetResult(null));
    }

    /// <summary>Vision on the photo; the text pieces become rows. Empty text when nothing was recognised.</summary>
    private static string Recognise(UIImage image)
    {
        var cg = image.CGImage ?? throw new InvalidOperationException("No image data.");
        var request = new VNRecognizeTextRequest((_, _) => { })
        {
            RecognitionLevel = VNRequestTextRecognitionLevel.Accurate,
            UsesLanguageCorrection = false,   // numbers and units, not prose: a "correction" can turn 8,5 into 85
        };
        using var handler = new VNImageRequestHandler(cg, ToOrientation(image.Orientation), new VNImageOptions());
        if (!handler.Perform([request], out var error) || error is not null) throw new InvalidOperationException(error?.LocalizedDescription);

        var boxes = new List<OcrBox>();
        foreach (var o in request.GetResults<VNRecognizedTextObservation>() ?? [])
        {
            var candidate = o.TopCandidates(1).FirstOrDefault();
            if (candidate is null) continue;
            var b = o.BoundingBox;   // 0 to 1, origin bottom-left
            boxes.Add(new OcrBox(candidate.String, b.X, 1 - (b.Y + b.Height / 2), b.Height, b.Width));
        }
        return OcrRows.ToText(boxes);
    }

    private static CGImagePropertyOrientation ToOrientation(UIImageOrientation o) => o switch
    {
        UIImageOrientation.Down => CGImagePropertyOrientation.Down,
        UIImageOrientation.Left => CGImagePropertyOrientation.Left,
        UIImageOrientation.Right => CGImagePropertyOrientation.Right,
        UIImageOrientation.UpMirrored => CGImagePropertyOrientation.UpMirrored,
        UIImageOrientation.DownMirrored => CGImagePropertyOrientation.DownMirrored,
        UIImageOrientation.LeftMirrored => CGImagePropertyOrientation.LeftMirrored,
        UIImageOrientation.RightMirrored => CGImagePropertyOrientation.RightMirrored,
        _ => CGImagePropertyOrientation.Up,
    };
}
