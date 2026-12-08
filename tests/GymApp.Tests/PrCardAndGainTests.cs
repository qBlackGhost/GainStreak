using GymApp.App.ViewModels;
using GymApp.Core;

namespace GymApp.Tests;

/// <summary>The PR card's text (0.28.0, docs/mockups/PHASE_28_pr_card.html option B) and what the level card animates
/// (docs/mockups/PHASE_28_points_animation.html).</summary>
public class PrCardAndGainTests
{
    private static readonly DateOnly Today = new(2026, 12, 8);

    [Fact] public void PrCard_ShowsBeforeNowAndTheGain()
    {
        var image = PrShareImage.From("Bench Press", Today, 100, 5, 95, 5, new DateOnly(2026, 11, 2), Today, UnitSystem.Metric);
        Assert.True(image.HasBefore);
        Assert.Equal(("95", "× 5 · 2 Nov"), (image.BeforeValue, image.BeforeSub));
        Assert.Equal(("100", "× 5 · today", "kg"), (image.NowValue, image.NowSub, image.Unit));
        Assert.Equal("+5 kg · +5.3%", image.GainText);
        Assert.Equal("8 December 2026", image.DateText);
        Assert.Equal("GainStreak-pr-bench-press-2026-12-08.png", image.FileName);
    }

    [Fact] public void PrCard_FirstRecordHasNoBefore()
    {
        var image = PrShareImage.From("Squat", Today, 80, 5, null, null, null, Today, UnitSystem.Metric);
        Assert.False(image.HasBefore);
        Assert.Equal("First record", image.GainText);
    }

    [Fact] public void PrCard_FollowsPounds()
    {
        var image = PrShareImage.From("Bench Press", Today, 100, 5, 90, 5, new DateOnly(2026, 11, 2), Today, UnitSystem.Imperial);
        Assert.Equal("lb", image.Unit);
        Assert.Equal(Units.LiftNumber(100, UnitSystem.Imperial), image.NowValue);
        Assert.EndsWith(" lb · +11.1%", image.GainText);
    }

    [Theory]
    [InlineData(100, 6, 100, 5, "+1 rep")]
    [InlineData(100, 8, 100, 5, "+3 reps")]
    [InlineData(100, 5, 100, 5, null)]
    [InlineData(90, 5, 100, 5, null)]   // an edited record can be lower: no gain line
    public void Gain_Text(double kg, int reps, double previousKg, int previousReps, string? expected) =>
        Assert.Equal(expected, PrShareImage.Gain(kg, reps, previousKg, previousReps, UnitSystem.Metric));

    [Fact] public void PointsGain_RunsFromTheOldValueAndKnowsALevelUp()
    {
        var gain = PointsGainInfo.From(1, 0.9, 2, 0.15, 25)!;
        Assert.True(gain.LeveledUp);
        Assert.Equal((1, 0.9, 2, 0.15, 25), (gain.FromLevel, gain.FromProgress, gain.ToLevel, gain.ToProgress, gain.Added));
        Assert.False(PointsGainInfo.From(1, 0.02, 1, 0.27, 25)!.LeveledUp);
    }

    [Fact] public void PointsGain_NothingWhenNoPointsOrTheLevelDropped()
    {
        Assert.Null(PointsGainInfo.From(1, 0.5, 1, 0.5, 0));
        Assert.Null(PointsGainInfo.From(2, 0.1, 1, 0.9, 10));
    }
}
