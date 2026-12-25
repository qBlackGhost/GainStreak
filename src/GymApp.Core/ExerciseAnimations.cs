namespace GymApp.Core;

/// <summary>
/// The built-in exercises with a looping animation (0.29.0), shown in How to do it. The app's assets hold one sheet per
/// theme with <see cref="Poses"/> poses of one rep (tools/exercise-anims/pack.py); here is which exercises have one and
/// how long each pose stays.
/// </summary>
public static class ExerciseAnimations
{
    public const int Poses = 16;
    /// <summary>The sheet is a square grid of this many poses a side, read left to right, top to bottom.</summary>
    public const int Columns = 4;
    /// <summary>One loop: out through every pose and back through the ones between the two ends.</summary>
    public const int Steps = Poses * 2 - 2;

    // True: the way out is the lift, so it is the fast half
    private static readonly IReadOnlyDictionary<int, bool> FastOut = new Dictionary<int, bool>()
        .Concat(new[] { 5, 7, 8, 10, 14, 15, 16, 18, 20, 21, 22, 29, 33, 34, 36, 38, 40, 41, 42, 44, 45, 52, 54, 56, 57, 59, 63, 64, 65, 66, 67, 73, 82, 84, 20001 }.Select(id => KeyValuePair.Create(id, true)))
        .Concat(new[] { 1, 4, 23, 25, 26, 27, 28, 32, 39, 43, 50 }.Select(id => KeyValuePair.Create(id, false)))
        .ToDictionary();

    public static IEnumerable<int> Ids => FastOut.Keys;

    public static bool Has(int exerciseId, bool isBuiltIn) => isBuiltIn && FastOut.ContainsKey(exerciseId);

    /// <summary>The pose shown at a step of the loop.</summary>
    public static int PoseAt(int step) => step < Poses ? step : Steps - step;

    /// <summary>How long a step stays: a pause at both ends, the lift quicker than the way down.</summary>
    public static int DelayMs(int exerciseId, int step)
    {
        if (step == 0) return 300;
        if (step == Poses - 1) return 150;
        var fast = FastOut.GetValueOrDefault(exerciseId);
        return step < Poses - 1 == fast ? 40 : 60;
    }
}
