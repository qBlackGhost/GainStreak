using Avalonia.Controls;
using Avalonia.Input;
using GymApp.App.Views;

namespace GymApp.Tests;

/// <summary>Android sends its back button both as Escape and as BackRequested: the shell drops the Escape, so one press
/// is one step back (the Helper used to jump from step 3 to step 1).</summary>
public sealed class BackEscapeTests
{
    [Theory]
    [InlineData(true, Key.Escape, 0)]
    [InlineData(false, Key.Escape, 1)]   // desktop: Escape is the only way
    [InlineData(true, Key.A, 1)]
    public void AViewsKeyHandler_SeesEscape_OnlyWhereBackDoesNotSendIt(bool backSendsEscape, Key key, int seen)
    {
        var button = new Button();
        var sheet = new Border { Child = button };
        var shell = new Border { Child = sheet };
        var platform = new FakePlatform { BackSendsEscape = backSendsEscape };
        MainView.DropBackEscape(shell, () => platform);
        var count = 0;
        sheet.KeyDown += (_, _) => count++;

        button.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key });

        Assert.Equal(seen, count);
    }
}
