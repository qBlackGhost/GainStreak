using GymApp.Core;
using GymApp.Data.Models;

namespace GymApp.Tests;

public class ExerciseGuideTests
{
    private static List<Exercise> BuiltIns()
    {
        using var test = new TestDb();
        using var db = test.CreateDbContext();
        return db.Exercises.Where(e => e.OwnerUserId == null).ToList();
    }

    [Fact] public void EveryBuiltInExercise_HasAnEntry_AndNothingElseDoes()
    {
        var ids = BuiltIns().Select(e => e.Id).Order().ToList();
        Assert.Equal(ids, ExerciseGuide.ById.Keys.Order().ToList());
    }

    [Fact] public void Lines_AreShortAndFinished()
    {
        foreach (var (id, info) in ExerciseGuide.ById)
            foreach (var line in new[] { info.Setup, info.Avoid, info.Breathe })
            {
                Assert.True(line.Length is > 0 and <= ExerciseGuide.MaxLine, $"{id}: {line.Length} characters: {line}");
                Assert.EndsWith(".", line);
            }
    }

    [Fact] public void NearTwins_TrainTheSameMuscle_ExceptDips()
    {
        var group = BuiltIns().ToDictionary(e => e.Id, e => e.MuscleGroup);
        var mixed = ExerciseGuide.ById.GroupBy(x => x.Value.Movement)
            .Where(g => g.Select(x => group[x.Key]).Distinct().Count() > 1)
            .Select(g => g.Key);
        // Wide and close grip dips (chest, triceps); a lunge and a split squat (glutes, quads)
        Assert.Equal(["dip", "lunge"], mixed.Order());
    }

    [Fact] public void EveryMuscleGroup_HasAStaple()
    {
        var staples = BuiltIns().Where(e => ExerciseGuide.ById[e.Id].Tier == ExerciseTier.Staple)
            .Select(e => e.MuscleGroup).ToHashSet();
        Assert.Equal(Enum.GetValues<MuscleGroup>().Order(), staples.Order());
    }

    [Fact] public void CustomExercises_HaveNone() => Assert.Null(ExerciseGuide.For(1, isBuiltIn: false));

    [Theory]
    [InlineData(ExerciseEquipment.Dumbbell, 2)]
    [InlineData(ExerciseEquipment.Barbell, 2.5)]
    [InlineData(ExerciseEquipment.Cable, 2.5)]
    public void DefaultStep_IsSmallerForDumbbells(ExerciseEquipment equipment, double kg) =>
        Assert.Equal(kg, ExerciseGuide.DefaultStepKg(equipment));

    [Fact] public void Rest_IsLongerForCompoundLifts()
    {
        Assert.Equal("Rest 2–3 min", ExerciseGuide.RestText(ExerciseGuide.ById[1].Compound));
        Assert.Equal("Rest about 1 min", ExerciseGuide.RestText(ExerciseGuide.ById[19].Compound));
    }

    [Fact] public void GeneralTips_AreFiveShortOnes()
    {
        Assert.Equal(5, GeneralTips.All.Count);
        Assert.All(GeneralTips.All, t =>
        {
            Assert.True(t.Text.Length <= GeneralTips.MaxText, t.Text);
            Assert.True(t.Text.Count(c => c == '.') <= 2, t.Text);
        });
    }

    [Theory]
    [InlineData(1, 5, "Rest 3–5 min")]
    [InlineData(3, 6, "Rest 3–5 min")]
    [InlineData(6, 8, "Rest 2–3 min")]
    [InlineData(8, 12, "Rest 90 sec – 2 min")]
    [InlineData(12, 15, "Rest 1–1.5 min")]
    [InlineData(15, 20, "Rest 1–1.5 min")]
    [InlineData(20, 30, "Rest about 1 min")]
    public void TheRestLine_FollowsTheRepRange_LowerRepsRestLonger(int min, int max, string expected) =>
        Assert.Equal(expected, ExerciseGuide.RestText(false, new RepRange(min, max)));

    [Fact] public void WithNoRepRange_TheRestLineKeepsTheLiftType()
    {
        Assert.Equal("Rest 2–3 min", ExerciseGuide.RestText(true, null));
        Assert.Equal("Rest about 1 min", ExerciseGuide.RestText(false, null));
    }
}
