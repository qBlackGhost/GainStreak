using System;
using GymApp.Core;
using Xunit;

namespace GymApp.Tests;

public class WeightHintTests
{
    private static readonly RepRange Mass = new(8, 12);
    private static readonly DateOnly Day = new(2026, 12, 3);

    private static SetEntry Set(int reps, double kg, SetKind kind = SetKind.Working, int? left = null, int? right = null) =>
        new(Day, 1, kind, reps, kg, left, right);

    [Theory]
    [InlineData(12, true, 62.5)]
    [InlineData(15, true, 62.5)]
    [InlineData(7, false, 57.5)]
    public void OutsideTheRange_OneStep(int reps, bool up, double kg) =>
        Assert.Equal(new WeightAdvice(up, kg), WeightHint.After(Set(reps, 60), Mass, 2.5));

    [Theory]
    [InlineData(8)]
    [InlineData(11)]
    public void InsideTheRange_Nothing(int reps) => Assert.Null(WeightHint.After(Set(reps, 60), Mass, 2.5));

    [Fact]
    public void NoSet_WarmUpOrDrop_Nothing()
    {
        Assert.Null(WeightHint.After(null, Mass, 2.5));
        Assert.Null(WeightHint.After(Set(20, 60, SetKind.Warmup), Mass, 2.5));
        Assert.Null(WeightHint.After(Set(3, 60, SetKind.Drop), Mass, 2.5));
    }

    [Fact]
    public void OneSide_UpNeedsBoth_DownIfEither()
    {
        Assert.Null(WeightHint.After(Set(12, 24, left: 12, right: 11), Mass, 2));
        Assert.True(WeightHint.After(Set(12, 24, left: 12, right: 12), Mass, 2)!.Up);
        Assert.False(WeightHint.After(Set(12, 24, left: 7, right: 12), Mass, 2)!.Up);
    }

    [Fact]
    public void NothingOn_OrNothingLeftToTakeOff_WordsOnly()
    {
        Assert.Equal(new WeightAdvice(true, null), WeightHint.After(Set(22, 0), Mass, 2.5));
        Assert.Equal(new WeightAdvice(false, null), WeightHint.After(Set(3, 0), Mass, 2.5));
        Assert.Equal(new WeightAdvice(false, null), WeightHint.After(Set(3, 2), Mass, 2));
    }

    [Fact]
    public void TheSetBefore_IsTodaysLastWorking_ElseLastTimesFirst()
    {
        var last = new[] { Set(10, 20, SetKind.Warmup), Set(12, 60), Set(6, 65) };
        Assert.Equal(60, WeightHint.BeforeNext([Set(10, 30, SetKind.Warmup)], last)!.WeightKg);
        var today = new[] { Set(9, 70), Set(5, 72), Set(8, 40, SetKind.Drop) };
        Assert.Equal(72, WeightHint.BeforeNext(today, last)!.WeightKg);
        Assert.Equal(70, WeightHint.ForNextTime(today, last)!.WeightKg);
        Assert.Equal(60, WeightHint.ForNextTime([], last)!.WeightKg);
        Assert.Null(WeightHint.BeforeNext([], []));
    }

    [Fact]
    public void Texts()
    {
        Assert.Equal("↑ Try 62.5 kg", WeightHint.Text(new(true, 62.5), false));
        Assert.Equal("↑ Try 26 kg per dumbbell", WeightHint.Text(new(true, 26), true));
        Assert.Equal("↓ Try an easier version", WeightHint.Text(new(false, null), false));
        Assert.Equal("↑ Next time try a harder version", WeightHint.Text(new(true, null), false, nextTime: true));
    }

    [Fact]
    public void DefaultStep_TwoForDumbbells()
    {
        Assert.Equal(2.5, WeightHint.DefaultStepKg(1, true, "Bench Press"));
        Assert.Equal(2, WeightHint.DefaultStepKg(3, true, "Dumbbell Bench Press"));
        Assert.Equal(2, WeightHint.DefaultStepKg(9999, false, "My dumbbell thing"));
        Assert.Equal(2.5, WeightHint.DefaultStepKg(9999, false, "My machine"));
    }

    [Fact]
    public void Recommendations()
    {
        var strength = RepRanges.All[1];
        Assert.Equal(new RepRange(4, 6), RepRanges.For(strength, compound: true));
        Assert.Equal(new RepRange(4, 6), RepRanges.For(strength, compound: null));
        Assert.Equal(new RepRange(8, 12), RepRanges.For(strength, compound: false));
        Assert.Equal("Increase mass", RepRanges.Name(new(8, 12), false));
        Assert.Equal("Increase endurance", RepRanges.Name(new(15, 20), true));
        Assert.Equal(RepRanges.Custom, RepRanges.Name(new(6, 9), true));
    }

    [Theory]
    [InlineData(1, 50, true)]
    [InlineData(6, 9, true)]
    [InlineData(0, 5, false)]
    [InlineData(5, 51, false)]
    [InlineData(8, 8, false)]
    [InlineData(12, 8, false)]
    public void ValidRanges(int min, int max, bool valid) => Assert.Equal(valid, RepRanges.IsValid(min, max));
}
