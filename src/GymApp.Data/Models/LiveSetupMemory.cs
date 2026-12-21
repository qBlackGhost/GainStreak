namespace GymApp.Data.Models;

/// <summary>What a user chose last time for an exercise they added to (or swapped into) a live workout (0.29.0): its
/// warm-up and working sets. <see cref="ReplacesExerciseId"/> null is a plain add; set, a swap of that exercise for
/// <see cref="ExerciseId"/>, remembered per pair. The other settings (rep range, how weight is typed, one side at a
/// time, hint step) are the exercise's own and live in <see cref="ExerciseBarSetting"/>.</summary>
public class LiveSetupMemory
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public int ExerciseId { get; set; }
    public Exercise Exercise { get; set; } = null!;
    public int? ReplacesExerciseId { get; set; }
    public Exercise? ReplacesExercise { get; set; }
    public int WarmupSets { get; set; }
    public int WorkingSets { get; set; } = 3;
}
