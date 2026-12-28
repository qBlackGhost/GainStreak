using System;
using GymApp.App;
using Xunit;

namespace GymApp.Tests;

public class ErrorHandlingTests
{
    private sealed class ThrownAt(string stack) : NullReferenceException
    {
        public override string StackTrace => stack;
    }

    [Fact]
    public void TheKnownKeyboardFaultShowsNoBanner() =>
        Assert.False(ErrorHandling.ShowsBanner(new ThrownAt(
            "   at Avalonia.iOS.AvaloniaView.TextInputResponder.SurroundingTextChanged(Object sender, EventArgs e)")));

    [Fact]
    public void OtherErrorsStillShowIt()
    {
        Assert.True(ErrorHandling.ShowsBanner(new ThrownAt("   at GymApp.App.ViewModels.HomeViewModel.Load()")));
        Assert.True(ErrorHandling.ShowsBanner(new InvalidOperationException()));
    }
}
