using GymApp.Core;

namespace GymApp.Tests;

public class TimeLeftTests
{
    private static (TimeSpan, int) W(int minutes, int sets) => (TimeSpan.FromMinutes(minutes), sets);

    [Fact] public void UnderThreeWorkouts_ThreeMinutesASet() =>
        Assert.Equal(3, TimeLeftRules.MinutesPerSet([W(60, 30), W(60, 30)]));

    [Fact] public void ThePace_IsAllTheMinutesOverAllTheSets() =>
        Assert.Equal(2.5, TimeLeftRules.MinutesPerSet([W(60, 20), W(30, 16), W(60, 24)]));

    [Fact] public void ShortSessions_AndDaysWithoutSets_AreLeftOut() =>
        Assert.Equal(3, TimeLeftRules.MinutesPerSet([W(60, 30), W(60, 30), W(2, 20), W(45, 0)]));

    [Fact] public void OnlyTheLatestTen_Count() =>
        Assert.Equal(2, TimeLeftRules.MinutesPerSet([.. Enumerable.Repeat(W(40, 20), 10), W(200, 20)]));

    [Theory]
    [InlineData(0, 3, null)]
    [InlineData(1, 3, "Almost done")]
    [InlineData(6, 3, "≈ 20 min left")]
    [InlineData(5, 2.5, "≈ 15 min left")]
    [InlineData(2, 2.6, "≈ 5 min left")]
    public void TheText_IsToTheNearestFiveMinutes(int setsLeft, double pace, string? text) =>
        Assert.Equal(text, TimeLeftRules.Text(setsLeft, pace));
}
