using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using GymApp.App.ViewModels;

namespace GymApp.App.Views;

/// <summary>
/// The level card's points animation (0.28.0, draft <c>PHASE_28_points_animation.html</c> v7). When points were just
/// earned the bar runs from its old value to the new one, fire-coloured while it grows (like the live workout arc) and
/// settling back to the accent; on a level-up it runs to full, the app's flame rises over the level square, which heats up
/// and turns into the next number, and the bar fills to the remainder. It waits for the card to be on screen (not behind
/// the cardio question or a running workout) and is skipped with Reduce Motion or when the card is scrolled away.
/// One step per screen refresh, like the ring's scroll.
/// </summary>
public partial class HomeView
{
    private static readonly Color Hot = Color.Parse("#FF5A00"), Amber = Color.Parse("#FFB066"), Fire = Color.Parse("#FF4A00");
    private PointsGainInfo? _pendingGain;
    private System.DateTime _pendingAt;
    private int _gainRun;

    private void OnPointsGainVm(string? property)
    {
        if (property is nameof(HomeViewModel.PointsGain) && _vm?.PointsGain is { } gain)
        {
            _pendingGain = gain;
            _pendingAt = System.DateTime.UtcNow;
        }
        if (property is nameof(HomeViewModel.IsCardio) or nameof(HomeViewModel.IsLive)) _pendingAt = System.DateTime.UtcNow;   // the wait runs from when Home could show it
        if (property is nameof(HomeViewModel.PointsGain) or nameof(HomeViewModel.IsCardio)
            or nameof(HomeViewModel.IsLive) or nameof(HomeViewModel.ShowDashboard) or nameof(HomeViewModel.CardioPromptOnScreen))
            Dispatcher.UIThread.Post(TryPlayGain, DispatcherPriority.Loaded);
    }

    private void TryPlayGain()
    {
        if (_pendingGain is not { } gain || _vm is not { } vm) return;
        if (System.DateTime.UtcNow - _pendingAt > System.TimeSpan.FromMinutes(5)) { _pendingGain = null; _vm.GainHold = false; return; }
        if (!vm.ShowDashboard || vm.IsCardio || vm.IsLive || vm.CardioPromptOnScreen || !LevelPill.IsEffectivelyVisible) return;
        _pendingGain = null;
        if (vm.ReduceMotion || TopLevel.GetTopLevel(this) is not { } top) { vm.GainHold = false; return; }
        // Ease the page up first (like the live workout's ring does), then play
        if (LevelPill.TranslatePoint(new Point(0, 0), MainScroll) is not { } at) { vm.GainHold = false; return; }
        // All the way to the top, so the card is seen in its place with what is above it
        if (MainScroll.Offset.Y > 1 || at.Y < -4 || at.Y + LevelPill.Bounds.Height > MainScroll.Bounds.Height + 4)
        {
            var from = MainScroll.Offset.Y;
            const double target = 0;
            var scrollId = ++_scrollRun;
            System.TimeSpan? s0 = null;
            void Scroll(System.TimeSpan now)
            {
                if (scrollId != _scrollRun) return;
                s0 ??= now;
                var k = System.Math.Min(1, (now - s0.Value).TotalMilliseconds / 420);
                MainScroll.Offset = new Vector(0, from + (target - from) * (1 - System.Math.Pow(1 - k, 3)));
                if (k < 1) top.RequestAnimationFrame(Scroll);
                else PlayGain(gain, top);
            }
            top.RequestAnimationFrame(Scroll);
            return;
        }
        PlayGain(gain, top);
    }

    private void PlayGain(PointsGainInfo gain, TopLevel top)
    {
        var vm = _vm!;
        var id = ++_gainRun;
        var accent = this.TryFindResource("Accent", ActualThemeVariant, out var a) && a is ISolidColorBrush ab ? ab.Color : Color.Parse("#C6F432");
        const double grow = 900, settle = 700, burn = 1200, fill2 = 600;
        var up = gain.LeveledUp;
        var burnAt = grow - 200;                       // the burn starts as the bar reaches the end
        var restartAt = burnAt + burn;                 // then the bar empties and runs to the remainder
        var total = up ? restartAt + fill2 + settle : grow + settle;
        var shown = vm.LevelNumber;
        var swapped = false;
        System.TimeSpan? t0 = null;

        double Ease(double k) => 1 - System.Math.Pow(1 - System.Math.Clamp(k, 0, 1), 3);
        static Color Lerp(Color x, Color y, double k) => Color.FromRgb(
            (byte)(x.R + (y.R - x.R) * k), (byte)(x.G + (y.G - x.G) * k), (byte)(x.B + (y.B - x.B) * k));

        void Finish()
        {
            // ClearValue would drop the XAML bindings too (the square went black), so they are put back
            LevelBar.Bind(Avalonia.Controls.Primitives.RangeBase.ValueProperty, new Avalonia.Data.Binding(nameof(HomeViewModel.LevelProgress)));
            LevelBar.ClearValue(Avalonia.Controls.Primitives.TemplatedControl.ForegroundProperty);
            LevelBar.Effect = null;
            LevelBadge.Bind(Border.BackgroundProperty, this.GetResourceObservable("Accent"));
            LevelNumberText.Bind(TextBlock.TextProperty, new Avalonia.Data.Binding(nameof(HomeViewModel.LevelNumber)));
            LevelNumberText.ClearValue(OpacityProperty);
            LevelNumberText.RenderTransform = null;
            LevelFlame.Opacity = 0;
        }

        void Step(System.TimeSpan now)
        {
            if (id != _gainRun) { return; }          // a newer run took over (it resets the same values itself)
            t0 ??= now;
            var ms = (now - t0.Value).TotalMilliseconds;
            if (ms >= total)
            {
                Finish();
                // a short beat on the finished card before the popups come back over it
                DispatcherTimer.RunOnce(() => { if (id == _gainRun) vm.GainHold = false; }, System.TimeSpan.FromMilliseconds(1000));
                return;
            }

            // Bar: value and colour (fire while it grows, then back to the accent)
            double value;
            double heat;                                // 1 = fire, 0 = accent
            if (!up)
            {
                value = gain.FromProgress + (gain.ToProgress - gain.FromProgress) * Ease(ms / grow);
                heat = ms < grow ? 1 : 1 - Ease((ms - grow) / settle);
            }
            else if (ms < restartAt)
            {
                value = gain.FromProgress + (1 - gain.FromProgress) * Ease(ms / grow);
                heat = 1;
            }
            else
            {
                value = gain.ToProgress * Ease((ms - restartAt) / fill2);
                heat = ms < restartAt + fill2 ? 1 : 1 - Ease((ms - restartAt - fill2) / settle);
            }
            LevelBar.SetCurrentValue(Avalonia.Controls.Primitives.RangeBase.ValueProperty, value);
            var color = Lerp(accent, Hot, heat);
            LevelBar.SetCurrentValue(Avalonia.Controls.Primitives.TemplatedControl.ForegroundProperty, new SolidColorBrush(color));
            LevelBar.Effect = heat > 0.02 ? new DropShadowEffect { BlurRadius = 12, OffsetX = 0, OffsetY = 0, Color = Color.FromArgb((byte)(140 * heat), 255, 90, 0) } : null;

            if (up)
            {
                // Level square: the flame rises, the square heats up, the number goes out and the next one pops in
                var k = (ms - burnAt) / burn;
                if (k is >= 0 and <= 1)
                {
                    var bg = k < 0.4 ? Lerp(accent, Amber, k / 0.4) : k < 0.7 ? Lerp(Amber, Fire, (k - 0.4) / 0.3) : Lerp(Fire, accent, (k - 0.7) / 0.3);
                    LevelBadge.SetCurrentValue(Border.BackgroundProperty, new SolidColorBrush(bg));
                    LevelFlame.Opacity = k < 0.3 ? k / 0.3 : k < 0.75 ? 1 : 1 - (k - 0.75) / 0.25;
                    LevelFlame.RenderTransform = new ScaleTransform(1, 0.2 + 0.9 * System.Math.Min(1, k / 0.3) + (k > 0.3 ? 0.12 * (k - 0.3) : 0));
                    if (!swapped && k >= 0.5)
                    {
                        swapped = true;
                        shown = gain.ToLevel;
                    }
                    var numberOpacity = k < 0.3 ? 1 : k < 0.5 ? 1 - (k - 0.3) / 0.2 : k < 0.75 ? (k - 0.5) / 0.25 : 1;
                    LevelNumberText.SetCurrentValue(TextBlock.TextProperty, (swapped ? shown : gain.FromLevel).ToString());
                    LevelNumberText.SetCurrentValue(OpacityProperty, numberOpacity);
                }
                else if (k < 0)
                    LevelNumberText.SetCurrentValue(TextBlock.TextProperty, gain.FromLevel.ToString());
                else
                {
                    LevelFlame.Opacity = 0;
                    LevelBadge.SetCurrentValue(Border.BackgroundProperty, new SolidColorBrush(accent));
                    LevelNumberText.ClearValue(OpacityProperty);
                    LevelNumberText.SetCurrentValue(TextBlock.TextProperty, gain.ToLevel.ToString());
                }
            }
            top.RequestAnimationFrame(Step);
        }

        // Start from the old values this frame, so the finished ones never flash
        LevelBar.SetCurrentValue(Avalonia.Controls.Primitives.RangeBase.ValueProperty, gain.FromProgress);
        if (up) LevelNumberText.SetCurrentValue(TextBlock.TextProperty, gain.FromLevel.ToString());
        top.RequestAnimationFrame(Step);
    }
}
