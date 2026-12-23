namespace GymApp.Core;

/// <summary>
/// The helper muscles of each built-in exercise (0.28.0, backlog 12), keyed by the seeded exercise ids like
/// <see cref="ExerciseGuide"/>. On the muscle map a secondary muscle counts half an exercise. Isolation lifts have none;
/// custom exercises have none (one muscle group only).
/// </summary>
public static class SecondaryMuscles
{
    private static readonly Muscle[] None = [];

    public static IReadOnlyList<Muscle> For(int exerciseId) => ById.GetValueOrDefault(exerciseId) ?? None;

    private static readonly Dictionary<int, Muscle[]> ById = Build();

    private static Dictionary<int, Muscle[]> Build()
    {
        var d = new Dictionary<int, Muscle[]>();
        void Set(Muscle[] muscles, params int[] ids) { foreach (var id in ids) d[id] = muscles; }
        // Chest presses and push-ups: shoulders and triceps; dips also
        Set([Muscle.Shoulders, Muscle.Triceps], 1, 2, 3, 4, 6, 49, 50, 51, 66, 10004);
        // Pulls: biceps
        Set([Muscle.Biceps], 7, 8, 9, 10, 11, 52, 53, 54, 55, 69, 70, 71, 10006);
        // Deadlift and back extension: glutes and hamstrings
        Set([Muscle.Glutes, Muscle.Hamstrings], 12, 72);
        // Overhead presses: triceps
        Set([Muscle.Triceps], 13, 14, 73, 74);
        // Face pull and rear delts: upper back
        Set([Muscle.Back], 16, 17, 75);
        // Curls: forearms
        Set([Muscle.Forearms], 18, 19, 20, 21, 57, 58, 76, 10012, 10013);
        // Triceps compound lifts
        Set([Muscle.Chest], 25);
        Set([Muscle.Chest, Muscle.Shoulders], 26, 10015);
        // Squats and presses: glutes (the big squats also hamstrings)
        Set([Muscle.Glutes, Muscle.Hamstrings], 27, 31);
        Set([Muscle.Glutes], 28, 30, 60, 79, 10016, 10017);
        // Hinges: glutes
        Set([Muscle.Glutes], 32, 35, 80, 81);
        // Glute work
        Set([Muscle.Hamstrings], 36, 37, 10018);
        Set([Muscle.Quads], 39);
        return d;
    }
}
