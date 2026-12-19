using GymApp.App;

namespace GymApp.Tests;

/// <summary>0.29.0: the swipe-left Delete on the Calories tab's entries (phones), and the full swipe that deletes.</summary>
public class SwipeToRevealTests
{
    private const double Row = 340;   // a phone's entry row, in points
    private const double W = SwipeToReveal.RevealWidth;

    [Theory]
    [InlineData(0, 0, SwipeIntent.Undecided)]
    [InlineData(-8, 2, SwipeIntent.Undecided)]      // inside the slop: a tap so far
    [InlineData(-12, 0, SwipeIntent.Undecided)]     // exactly the slop isn't past it
    [InlineData(-13, 0, SwipeIntent.Horizontal)]
    [InlineData(-30, 14, SwipeIntent.Horizontal)]   // 30 > 2 × 14
    [InlineData(-30, 15, SwipeIntent.Vertical)]     // 30 = 2 × 15: not clearly sideways, the page keeps it
    [InlineData(25, -5, SwipeIntent.Horizontal)]    // right, to shut an open row
    [InlineData(3, 13, SwipeIntent.Vertical)]       // the page's scroll
    [InlineData(-10, -20, SwipeIntent.Vertical)]
    public void TheRowTakesOnlyAClearlySidewaysMove(double dx, double dy, SwipeIntent expected) =>
        Assert.Equal(expected, SwipeToReveal.Decide(dx, dy));

    [Fact] public void TheRowFollowsTheFinger_FromShutToTheWholeRow()
    {
        Assert.Equal(-30, SwipeToReveal.Offset(0, -30, Row));
        Assert.Equal(-Row, SwipeToReveal.Offset(0, -900, Row));   // no further than the row
        Assert.Equal(0, SwipeToReveal.Offset(0, 40, Row));        // never right of shut
        Assert.Equal(-W + 30, SwipeToReveal.Offset(-W, 30, Row)); // an open row dragged back
    }

    [Fact] public void LettingGo_SnapsShutBeforeHalf_StaysOpenPastIt_AndDeletesPast60Percent()
    {
        Assert.Equal(SwipeEnd.Shut, SwipeToReveal.Release(-(W / 2) + 1, Row));
        Assert.Equal(SwipeEnd.Open, SwipeToReveal.Release(-W / 2, Row));
        Assert.Equal(SwipeEnd.Open, SwipeToReveal.Release(-W, Row));
        Assert.Equal(SwipeEnd.Open, SwipeToReveal.Release(-(0.6 * Row) + 1, Row));   // well past open, not yet full
        Assert.Equal(SwipeEnd.Delete, SwipeToReveal.Release(-0.6 * Row, Row));
        Assert.Equal(SwipeEnd.Shut, SwipeToReveal.Release(0, Row));
    }

    [Fact] public void AFling_DeletesOnlyWellPastOpen()
    {
        var fast = -SwipeToReveal.FlingSpeed;
        Assert.Equal(SwipeEnd.Delete, SwipeToReveal.Release(-(W + SwipeToReveal.FlingMargin), Row, fast));
        Assert.Equal(SwipeEnd.Open, SwipeToReveal.Release(-(W + SwipeToReveal.FlingMargin) + 1, Row, fast));   // not far enough
        Assert.Equal(SwipeEnd.Open, SwipeToReveal.Release(-(W + SwipeToReveal.FlingMargin), Row, fast / 2));  // too slow
        Assert.Equal(SwipeEnd.Open, SwipeToReveal.Release(-(W + SwipeToReveal.FlingMargin), Row, -fast));     // to the right
    }

    [Fact] public void APartialSwipe_DoesntDelete()
    {
        var row = new SwipeRow();
        row.Begin();
        row.Move(-150, Row);   // past open, short of 60 %
        Assert.Equal(SwipeEnd.Open, row.End(Row));
        Assert.False(row.IsDeleting);
        Assert.True(row.IsOpen);
        Assert.Equal(-W, row.Offset);
    }

    [Fact] public void AFullSwipe_DeletesOnce_AndTheButtonCantDeleteAgain()
    {
        var row = new SwipeRow();
        row.Begin();
        row.Move(-260, Row);
        Assert.Equal(SwipeEnd.Delete, row.End(Row));
        Assert.True(row.IsDeleting);
        Assert.Equal(-Row, row.Offset);   // slid off

        row.Begin();
        Assert.Equal(-Row, row.Move(200, Row));   // it doesn't move any more
        Assert.Equal(SwipeEnd.None, row.End(Row));
        Assert.False(row.TryDelete());
        row.Shut();
        Assert.Equal(-Row, row.Offset);
    }

    [Fact] public void TheDeleteButton_DeletesOnce()
    {
        var row = new SwipeRow();
        row.Begin();
        row.Move(-W, Row);
        row.End(Row);
        Assert.True(row.TryDelete());
        Assert.False(row.TryDelete());
        Assert.Equal(SwipeEnd.None, row.End(Row));   // a swipe after the tap deletes nothing more
    }

    [Fact] public void AnOpenRow_DraggedBack_Shuts()
    {
        var row = new SwipeRow();
        row.Begin();
        row.Move(-W, Row);
        row.End(Row);
        row.Begin();
        row.Move(60, Row);
        Assert.Equal(SwipeEnd.Shut, row.End(Row));
        Assert.Equal(0, row.Offset);
        Assert.False(row.IsOpen);
    }
}
