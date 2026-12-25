namespace GymApp.Server.Data;

/// <summary>A built-in exercise a user does most of its muscle group (0.29.0), for the "Who uses it" counts. The phone
/// picks them; the ids are the seeded ones, the same on every phone.</summary>
public class MainExercise
{
    public int UserId { get; set; }
    public int ExerciseId { get; set; }
}
