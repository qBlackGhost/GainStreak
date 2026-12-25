namespace GymApp.Core;

/// <summary>The built-in exercises marked with a star in the app (0.29.0). The list is the owner's own choice and is
/// separate from <see cref="ExerciseTier"/>: it changes neither what the Helper picks nor any order. Custom exercises
/// are never on it (their ids are never a built-in's).</summary>
public static class RecommendedExercises
{
    public static IReadOnlySet<int> Ids { get; } = new HashSet<int>
    {
        67, 50, 66,     // Chest: Pec Deck, Incline Smith Press, Machine Chest Press
        8, 52, 54,      // Back: Lat Pulldown, T-Bar Row, Close Grip Cable Row
        73, 15,         // Shoulders: Machine Shoulder Press, Cable Lateral Raise
        21, 57,         // Biceps: Preacher Curl, Preacher Hammer Curl
        25, 59,         // Triceps: JM Bench Press, One Arm Cable Pushdown
        29, 28,         // Quads: Leg Extension, Leg Press
        34, 32,         // Hamstrings: Seated Leg Curl, Romanian Deadlift
        36, 82,         // Glutes: Hip Thrust, Hip Abduction
        40,             // Calves: Standing Calf Raise
        45, 20001,      // Core: Cable Crunch, Captain's Chair Leg Raise
        64, 65,         // Forearms: Wrist Curls, Reverse Wrist Curls
    };

    public static bool Contains(int exerciseId) => Ids.Contains(exerciseId);
}
