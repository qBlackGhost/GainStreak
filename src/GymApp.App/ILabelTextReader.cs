using System.Threading.Tasks;

namespace GymApp.App;

/// <summary>Where a nutrition label photo comes from.</summary>
public enum LabelPhotoSource { Camera, Photos }

/// <summary>
/// Reads the text of a nutrition label photo on the phone itself (0.29.0): Apple Vision on iPhone, Google ML Kit on Android.
/// No server, no cost per scan. The text goes to <c>NutritionLabelParser</c>; this only gets the photo and returns what it says.
/// The desktop has none, so the add page hides Scan label there.
/// </summary>
public interface ILabelTextReader
{
    /// <summary>Whether this head can read a label at all. False on the desktop.</summary>
    bool IsSupported { get; }

    /// <summary>Takes or picks a photo and returns its text, one line per line of text (empty when the photo has none); null when
    /// the user cancelled or it could not be done (then <see cref="Problem"/> says why, if it is worth telling).</summary>
    Task<string?> ReadAsync(LabelPhotoSource source);

    /// <summary>Set by the last <see cref="ReadAsync"/> when it returned null for a reason the user can act on, such as
    /// "Camera access is off. Turn it on in Settings, or choose a photo." Null after a cancel or a good read.</summary>
    string? Problem { get; }
}

/// <summary>The desktop's: nothing to read with.</summary>
public sealed class NoLabelTextReader : ILabelTextReader
{
    public bool IsSupported => false;
    public string? Problem => null;
    public Task<string?> ReadAsync(LabelPhotoSource source) => Task.FromResult<string?>(null);
}
