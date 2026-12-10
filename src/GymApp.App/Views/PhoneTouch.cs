using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;

namespace GymApp.App.Views;

/// <summary>Touch on the phones (16d), for every screen at once:
/// <list type="bullet">
/// <item>Every button (check boxes and toggles too) is at least <see cref="MinTarget"/> × <see cref="MinTarget"/>. Many
/// screens give their buttons a smaller size of their own, which a style can't override, so this sets the minimum at
/// a priority above it. The desktop keeps the sizes it has.</item>
/// <item>A tooltip, which needs a mouse to hover, opens on a long press instead and closes with the next touch.</item>
/// <item>A drag that starts on a text box without focus scrolls the page instead of moving the cursor, and doesn't open
/// the keyboard. A tap focuses it as before, and a focused box keeps dragging its cursor.</item>
/// </list></summary>
public static class PhoneTouch
{
    /// <summary>Apple's and Google's smallest comfortable tap target, in points.</summary>
    public const double MinTarget = 44;

    /// <summary>How far a finger may move on a text box and still count as a tap.</summary>
    private const double TapSlop = 8;

    private static Control? _openTip;

    // The touch that started on a text box without focus, until it lifts or turns into a drag
    private static (IPointer Pointer, TextBox Box, TextPresenter Presenter, Point Start)? _textTouch;

    /// <summary>Once, on the phones, before the first view is made.</summary>
    public static void Install()
    {
        Control.LoadedEvent.AddClassHandler<Button>((button, _) => Enlarge(button));
        InputElement.HoldingEvent.AddClassHandler<Control>(OnHolding, handledEventsToo: true);
        InputElement.PointerPressedEvent.AddClassHandler<TopLevel>((_, _) => CloseTip(),
            RoutingStrategies.Tunnel, handledEventsToo: true);
        // Bubbling, so these run after the text box's own handlers; the release one tunnels, to run before them
        InputElement.PointerPressedEvent.AddClassHandler<TextBox>(OnTextPressed, handledEventsToo: true);
        InputElement.PointerMovedEvent.AddClassHandler<TextBox>(OnTextMoved, handledEventsToo: true);
        InputElement.PointerReleasedEvent.AddClassHandler<TextBox>(OnTextReleased,
            RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    // A text box captures the finger for its cursor, which stops the page from scrolling. While it has no focus, the
    // box itself takes the capture instead, so its cursor handling stays out of the way
    private static void OnTextPressed(TextBox box, PointerPressedEventArgs e)
    {
        _textTouch = null;
        if (e.Pointer.Type == PointerType.Mouse || box.IsFocused || e.Pointer.Captured is not TextPresenter presenter) return;
        _textTouch = (e.Pointer, box, presenter, e.GetPosition(null));
        e.Pointer.Capture(box);
    }

    // A drag, not a tap: the capture moves above the box, so lifting the finger doesn't focus it
    private static void OnTextMoved(TextBox box, PointerEventArgs e)
    {
        if (_textTouch is not { } touch || touch.Pointer != e.Pointer || touch.Box != box) return;
        var moved = e.GetPosition(null) - touch.Start;
        if (Math.Abs(moved.X) <= TapSlop && Math.Abs(moved.Y) <= TapSlop) return;
        _textTouch = null;
        e.Pointer.Capture(box.GetVisualParent() as IInputElement);
    }

    // A tap: the cursor gets the capture back and goes where the finger lifted
    private static void OnTextReleased(TextBox box, PointerReleasedEventArgs e)
    {
        if (_textTouch is not { } touch || touch.Pointer != e.Pointer || touch.Box != box) return;
        _textTouch = null;
        e.Pointer.Capture(touch.Presenter);
    }

    private static void Enlarge(Button button)
    {
        if (button.MinHeight < MinTarget) button.SetValue(Layoutable.MinHeightProperty, MinTarget, BindingPriority.Animation);
        if (button.MinWidth < MinTarget) button.SetValue(Layoutable.MinWidthProperty, MinTarget, BindingPriority.Animation);
    }

    // The holding event bubbles from what was pressed; the nearest control with a tooltip shows it
    private static void OnHolding(Control control, HoldingRoutedEventArgs e)
    {
        if (e.HoldingState != HoldingState.Started || e.Handled || !ReferenceEquals(control, e.Source)) return;
        for (Visual? v = control; v is not null; v = v.GetVisualParent())
        {
            if (v is Control c && ToolTip.GetTip(c) is not null)
            {
                CloseTip();
                ToolTip.SetIsOpen(c, true);
                _openTip = c;
                e.Handled = true;
                return;
            }
        }
    }

    private static void CloseTip()
    {
        if (_openTip is null) return;
        ToolTip.SetIsOpen(_openTip, false);
        _openTip = null;
    }
}
