using GymApp.Core;

namespace GymApp.Tests;

/// <summary>The starred exercises and the How to do it animations (0.29.0).</summary>
public class ExerciseHighlightsTests
{
    [Fact] public void EveryStarredAndAnimatedId_IsABuiltInExercise()
    {
        using var test = new TestDb();
        using var db = test.CreateDbContext();
        var builtIns = db.Exercises.Where(e => e.OwnerUserId == null).Select(e => e.Id).ToHashSet();
        Assert.Equal(23, RecommendedExercises.Ids.Count);
        Assert.Subset(builtIns, RecommendedExercises.Ids.ToHashSet());
        Assert.Subset(builtIns, ExerciseAnimations.Ids.ToHashSet());
        Assert.Subset(ExerciseAnimations.Ids.ToHashSet(), RecommendedExercises.Ids.ToHashSet());
    }

    [Fact] public void EveryAnimatedExercise_HasBothSheets_AndEverySheetIsUsed()
    {
        var expected = ExerciseAnimations.Ids.SelectMany(id => new[] { $"{id}-dark.webp", $"{id}-light.webp" }).Order().ToList();
        var folder = Path.Combine(Root(), "src", "GymApp.App", "Assets", "ExerciseAnimations");
        Assert.Equal(expected, Directory.GetFiles(folder).Select(Path.GetFileName).Order().ToList()!);
    }

    [Fact] public void OneLoop_GoesToTheOtherEndAndBack()
    {
        var poses = Enumerable.Range(0, ExerciseAnimations.Steps).Select(ExerciseAnimations.PoseAt).ToList();
        Assert.Equal(Enumerable.Range(0, 16).Concat(Enumerable.Range(1, 14).Reverse()), poses);
    }

    [Fact] public void TheLift_IsTheQuickHalf()
    {
        Assert.Equal((300, 60, 40), (ExerciseAnimations.DelayMs(1, 0), ExerciseAnimations.DelayMs(1, 1), ExerciseAnimations.DelayMs(1, 20)));   // Bench Press
        Assert.Equal((40, 150, 60), (ExerciseAnimations.DelayMs(8, 1), ExerciseAnimations.DelayMs(8, 15), ExerciseAnimations.DelayMs(8, 20)));  // Lat Pulldown
    }

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "Directory.Build.props"))) dir = dir.Parent;
        return dir.FullName;
    }
}
