namespace GymApp.Core;

/// <summary>One tip on the Tips screen: a title and at most two short sentences.</summary>
public record GeneralTip(string Title, string Text);

/// <summary>The general tips for beginners (0.28.0, backlog 5). Few and short, all readable without expanding.</summary>
public static class GeneralTips
{
    public const int MaxText = 110;

    public const string Disclaimer = "General guidance, not medical advice.";

    public static IReadOnlyList<GeneralTip> All { get; } =
    [
        new("Warm up", "Do one or two light sets first."),
        new("Pick a weight", "Choose one you can lift for the whole rep range with good form."),
        new("Form first", "Slow and controlled beats heavy. Stop if something hurts sharply."),
        new("Rest", "Big lifts 2–3 min between sets. Smaller ones about a minute."),
        new("Show up", "Regular training matters most. A short workout still counts."),
    ];
}
