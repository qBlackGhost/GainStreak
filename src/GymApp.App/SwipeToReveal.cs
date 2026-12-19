using System;

namespace GymApp.App;

/// <summary>What a finger moving on a row turned out to be.</summary>
public enum SwipeIntent { Undecided, Horizontal, Vertical }

/// <summary>How a swiped row ends when the finger lifts: shut, open on its Delete, or deleted (a full swipe). None: it was
/// already being deleted.</summary>
public enum SwipeEnd { None, Shut, Open, Delete }

/// <summary>
/// Swipe left to reveal a row's red Delete (0.29.0, the Calories tab's entries on phones): the rules, without the view.
/// The page scrolls vertically under the same finger, so the row only takes the gesture once the movement is clearly
/// sideways. Let go before half the button's width and it snaps shut, past it and it stays open; drag on past
/// <see cref="FullSwipeShare"/> of the row (or fling well past the open position) and the entry is deleted.
/// </summary>
public static class SwipeToReveal
{
    /// <summary>How far the finger must move sideways before the row takes the gesture.</summary>
    public const double Slop = 12;

    /// <summary>How far an open row is moved left, to show the Delete.</summary>
    public const double RevealWidth = 88;

    /// <summary>A drag past this share of the row's width deletes on release.</summary>
    public const double FullSwipeShare = 0.6;

    /// <summary>A fling (at least <see cref="FlingSpeed"/> px per ms to the left) deletes once the row is this far past open.</summary>
    public const double FlingMargin = 32;

    public const double FlingSpeed = 1.0;

    /// <summary>Sideways only when |dx| beats twice |dy| past <see cref="Slop"/>; up or down past the slop first is the
    /// page's scroll; anything else waits for more movement.</summary>
    public static SwipeIntent Decide(double dx, double dy)
    {
        var ax = Math.Abs(dx);
        var ay = Math.Abs(dy);
        if (ax > Slop && ax > 2 * ay) return SwipeIntent.Horizontal;
        if (ay > Slop || ax > Slop) return SwipeIntent.Vertical;   // moved enough, but not clearly sideways: let the page have it
        return SwipeIntent.Undecided;
    }

    /// <summary>Where the row sits while dragged: from where it started (0 shut, -<see cref="RevealWidth"/> open), never right
    /// of shut and never further left than <paramref name="rowWidth"/>.</summary>
    public static double Offset(double startOffset, double dx, double rowWidth) =>
        Math.Clamp(startOffset + dx, -Math.Max(rowWidth, RevealWidth), 0);

    /// <summary>What letting go does: delete past <see cref="FullSwipeShare"/> of the row, or on a fast fling well past
    /// open; else open past half the button; else shut. <paramref name="velocity"/> is px per ms, negative to the left.</summary>
    public static SwipeEnd Release(double offset, double rowWidth, double velocity = 0)
    {
        var left = -offset;
        if (rowWidth > 0 && left >= FullSwipeShare * rowWidth) return SwipeEnd.Delete;
        if (velocity <= -FlingSpeed && left >= RevealWidth + FlingMargin) return SwipeEnd.Delete;
        return left >= RevealWidth / 2 ? SwipeEnd.Open : SwipeEnd.Shut;
    }

    /// <summary>Where the row ends for <paramref name="end"/>: shut 0, open -<see cref="RevealWidth"/>, deleted off the row.</summary>
    public static double RestingOffset(SwipeEnd end, double rowWidth) => end switch
    {
        SwipeEnd.Open => -RevealWidth,
        SwipeEnd.Delete => -Math.Max(rowWidth, RevealWidth),
        _ => 0
    };
}

/// <summary>One row's swipe: where it is, and whether its entry is already being deleted, so a full swipe, a tap on Delete
/// or both delete it once.</summary>
public sealed class SwipeRow
{
    private double _start;

    public double Offset { get; private set; }
    public bool IsOpen => Offset < 0 && !IsDeleting;
    public bool IsDeleting { get; private set; }

    /// <summary>A finger came down: later moves count from here.</summary>
    public void Begin() => _start = Offset;

    public double Move(double dx, double rowWidth)
    {
        if (!IsDeleting) Offset = SwipeToReveal.Offset(_start, dx, rowWidth);
        return Offset;
    }

    /// <summary>The finger lifted: shut, open, or (once) delete.</summary>
    public SwipeEnd End(double rowWidth, double velocity = 0)
    {
        if (IsDeleting) return SwipeEnd.None;
        var end = SwipeToReveal.Release(Offset, rowWidth, velocity);
        Offset = SwipeToReveal.RestingOffset(end, rowWidth);
        IsDeleting = end == SwipeEnd.Delete;
        return end;
    }

    /// <summary>Shut it (another row was touched, the page scrolled, a tap on it).</summary>
    public void Shut()
    {
        if (!IsDeleting) Offset = 0;
    }

    /// <summary>The Delete button was tapped: true the first time only.</summary>
    public bool TryDelete()
    {
        if (IsDeleting) return false;
        IsDeleting = true;
        return true;
    }
}
