using GymApp.Core;

namespace GymApp.Data.Models;

/// <summary>One logged set. Attached to user + date, not to WorkoutLog, so it never affects the streak.</summary>
public class SetLog
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public int ExerciseId { get; set; }
    public Exercise Exercise { get; set; } = null!;
    public DateOnly Date { get; set; }
    public int SetNumber { get; set; }
    public SetKind Kind { get; set; }
    /// <summary>The reps that count. For a set done one side at a time (0.28.0), the better side.</summary>
    public int Reps { get; set; }
    public double WeightKg { get; set; }
    /// <summary>One side at a time (0.28.0): the left and right reps, both set or both null.</summary>
    public int? RepsLeft { get; set; }
    public int? RepsRight { get; set; }
}