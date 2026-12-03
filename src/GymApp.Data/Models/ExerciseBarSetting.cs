namespace GymApp.Data.Models;

/// <summary>One user's settings for one exercise: how the weight is typed for a bar exercise (the total, or per side
/// plus the bar; the sets still store the total), one side at a time, and the rep range. No row means the defaults.</summary>
public class ExerciseBarSetting
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public int ExerciseId { get; set; }
    public Exercise Exercise { get; set; } = null!;
    public bool PerSide { get; set; }
    public double? BarKg { get; set; }               // null = no bar counted
    /// <summary>"One side at a time" (0.28.0): left and right reps per set. Null = the exercise's default
    /// (<c>PerHand.IsOneSidedByDefault</c>).</summary>
    public bool? OneSided { get; set; }
    /// <summary>This exercise's own rep range (0.28.0, backlog 5c): both or neither. Null = it follows
    /// <c>User.DefaultRepMin</c>, and with no default there's no weight hint.</summary>
    public int? RepRangeMin { get; set; }
    public int? RepRangeMax { get; set; }
    /// <summary>"No rep range": no weight hint here, whatever the default.</summary>
    public bool NoRepRange { get; set; }
    /// <summary>What a hint adds or takes off. Null = the exercise's default (<c>WeightHint.DefaultStepKg</c>).</summary>
    public double? WeightStepKg { get; set; }
}
