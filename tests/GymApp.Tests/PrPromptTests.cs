using GymApp.Core;

namespace GymApp.Tests;

public class PrPromptTests
{
    private static readonly PrEntry Pr = new(new DateOnly(2026, 10, 12), 60, 12, 84, PrEntryKind.Pr);

    [Fact] public void NoPrYet_SaysSo() =>
        Assert.Contains("No PR yet", PrPrompts.For(null, 60).Text);

    [Fact] public void NothingTyped_ShowsThePr()
    {
        var p = PrPrompts.For(Pr, null);
        Assert.Equal("PR: 60 kg × 12", p.Text);
        Assert.Equal(PrStatus.Info, p.Status);
    }

    [Fact] public void HeavierWeight_IsAlreadyANewPr() =>
        Assert.Equal(PrStatus.NewPr, PrPrompts.For(Pr, 62.5).Status);

    [Fact] public void LighterWeight_IsBelow() =>
        Assert.Equal(PrStatus.Below, PrPrompts.For(Pr, 55, 20).Status);

    [Fact] public void SameWeight_NoReps_TellsYouTheTarget() =>
        Assert.Contains("13+ reps", PrPrompts.For(Pr, 60).Text);

    [Fact] public void SameWeight_MoreReps_IsNewPr() =>
        Assert.Equal(PrStatus.NewPr, PrPrompts.For(Pr, 60, 13).Status);

    [Fact] public void SameWeight_SameReps_IsTie() =>
        Assert.Equal(PrStatus.Tie, PrPrompts.For(Pr, 60, 12).Status);

    [Fact] public void SameWeight_FewerReps_SaysHowManyMore()
    {
        var p = PrPrompts.For(Pr, 60, 10);
        Assert.Equal(PrStatus.Below, p.Status);
        Assert.Contains("3 more rep(s)", p.Text);
    }
    
    private static readonly DateOnly Today = new(2026, 10, 20);
    private static readonly DateOnly Earlier = new(2026, 10, 13);
    private static SetEntry Saved(DateOnly day, double kg, int reps) => new(day, 1, SetKind.Working, reps, kg);
    private static DraftSet Work(double? kg, int? reps) => new(SetKind.Working, kg, reps);
    private static DraftSet Warm(double? kg, int? reps) => new(SetKind.Warmup, kg, reps);

    private static int? Row(IReadOnlyList<DraftSet> rows, SetEntry[] saved, PrAdjustment[]? adjustments = null) =>
        PrPrompts.NewPrRow(rows, saved, adjustments ?? Array.Empty<PrAdjustment>(), Today);

    [Fact] public void Row_FirstDay_IsTheBaseline_NoRow() =>
        Assert.Null(Row([Work(40, 10), Work(45, 8)], []));

    [Fact] public void Row_ComparesToTheBestBeforeToday() =>
        Assert.Equal(0, Row([Work(62.5, 1)], [Saved(Earlier, 60, 12)]));

    [Fact] public void Row_OnlyTheBestOfTheDay() =>
        Assert.Equal(2, Row([Work(80, 7), Work(82.5, 5), Work(82.5, 6)], [Saved(Earlier, 80, 6)]));

    [Fact] public void Row_TheFirstOfTwoEqualSets() =>
        Assert.Equal(0, Row([Work(65, 5), Work(65, 5)], [Saved(Earlier, 60, 10)]));

    [Fact] public void Row_TyingTheRecord_IsNone() =>
        Assert.Null(Row([Work(60, 12), Work(60, 10)], [Saved(Earlier, 60, 12)]));

    [Fact] public void Row_IgnoresSetsAlreadySavedToday() =>
        // the draft replaces what was saved today, so a saved 100 x 5 must not count
        Assert.Equal(0, Row([Work(60, 13)], [Saved(Earlier, 60, 12), Saved(Today, 100, 5)]));

    [Fact] public void Row_WarmupsAndIncompleteRows_AreIgnored() =>
        Assert.Null(Row([Warm(100, 5), Work(null, 5), Work(70, 0), Work(60, 10)], [Saved(Earlier, 60, 12)]));

    [Fact] public void Row_AnAdjustmentMadeToday_IsTheRecordToBeat()
    {
        var adj = new[] { new PrAdjustment(Today, 55, 10) };
        Assert.Equal(0, Row([Work(57.5, 1)], [Saved(Earlier, 60, 12)], adj));
        Assert.Null(Row([Work(55, 10)], [Saved(Earlier, 60, 12)], adj));
    }
}