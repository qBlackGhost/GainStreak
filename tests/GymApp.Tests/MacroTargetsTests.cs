using GymApp.Core;
using GymApp.Services;

namespace GymApp.Tests;

/// <summary>0.29.0: the macro bars always measure against a target when there's a calorie goal.</summary>
public class MacroTargetsTests
{
    [Fact] public void WithoutBodyData_TheGoalIsSplit30_40_30()
    {
        var (p, c, f) = MacroPlan.DefaultTargets(2000, null);
        Assert.Equal((150, 200, 67), (p, c, f));   // 600 / 4, 800 / 4, 600 / 9
    }

    [Fact] public void WithBodyData_RecommendedProteinAndFat_AndCarbsFillTheGoal()
    {
        var rec = MacroPlan.Recommend(GoalType.Maintain, Sex.Male, 80, 180, ActivityLevel.Active);
        var (p, c, f) = MacroPlan.DefaultTargets(2500, rec);
        Assert.Equal(rec.Protein, p);
        Assert.Equal(rec.Fat, f);
        Assert.Equal((2500 - p * 4 - f * 9) / 4.0, c, 0);
        Assert.Equal(0, MacroPlan.DefaultTargets(800, rec).Carbs);   // protein and fat already reach a small goal: no carbs, not negative
    }

    private static CalorieGoalInfo Info(int? goal, int? protein = null, int? carbs = null, int? fat = null, MacroInputs? inputs = null) =>
        new(GoalType.Maintain, goal, null, null, false, Sex.Male, protein, carbs, fat, null, inputs);

    [Fact] public void OwnMacroGoals_AreUsedAsTheyAre()
    {
        Assert.Equal((160, 300, 80), Info(2610, 160, 300, 80).MacroTargets());
        Assert.Equal((160, null, null), Info(2610, 160).MacroTargets());
    }

    [Fact] public void OnlyACalorieGoal_GivesWorkedOutTargets_AndNoGoalGivesNone()
    {
        Assert.Equal((150, 200, 67), Info(2000).MacroTargets());
        var inputs = new MacroInputs(Sex.Male, 80, 180, ActivityLevel.Active, 2600);
        var (p, _, f) = Info(2500, inputs: inputs).MacroTargets();
        Assert.Equal(inputs.For(GoalType.Maintain).Protein, p);
        Assert.Equal(inputs.For(GoalType.Maintain).Fat, f);
        Assert.Equal((null, null, null), Info(null).MacroTargets());
    }
}
