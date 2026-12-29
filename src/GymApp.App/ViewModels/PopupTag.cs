namespace GymApp.App.ViewModels;

/// <summary>One tag of a pop-up (0.29.0, Views/PopupStyles.axaml): red when it names something that is lost.</summary>
public sealed record PopupTag(string Text, bool IsLoss);
