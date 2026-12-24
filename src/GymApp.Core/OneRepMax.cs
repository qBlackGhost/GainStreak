namespace GymApp.Core;

public static class OneRepMax
{
    /// <summary>Epley estimate. A single rep is the weight itself. One side at a time: the
    /// average of the two sides.</summary>
    public static double Epley(double weightKg, double reps) =>
        reps <= 1 ? weightKg : weightKg * (1 + reps / 30.0);
}