using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymApp.Core;
using GymApp.Services;

namespace GymApp.App.ViewModels;

/// <summary>One day of an option's 7-day strip: "Wed" over "Pull", marked by how it differs from the plan.</summary>
public class MissedDayStripDayViewModel(WeekPreviewDay day)
{
    public string Weekday { get; } = day.Weekday.ToString()[..3];
    public string Title { get; } = day.Title;
    public bool IsToday => day.Mark == PreviewMark.Today;
    public bool IsChanged => day.Mark == PreviewMark.Changed;
    public bool IsMovedRest => day.Mark == PreviewMark.MovedRest;
    public bool IsSame => day.Mark == PreviewMark.Same;
}

/// <summary>One row on the missed-day card: an option, or a used-up one (greyed, <see cref="IsUsed"/>). Choosing it only
/// asks for confirmation; the card stores it.</summary>
public partial class MissedDayOptionViewModel : ObservableObject
{
    private readonly MissedDayViewModel _owner;

    public MissedDayOptionViewModel(MissedDayViewModel owner, MissedDayOption option, string tag)
    {
        _owner = owner;
        Option = option;
        Choice = option.Choice;
        Title = option.Title;
        Detail = option.Detail;
        Tag = tag;
        Days = option.Week?.Select(d => new MissedDayStripDayViewModel(d)).ToList() ?? [];
        AccessibleName = string.Join(". ", new[] { Title, Tag, string.Join(", ", Days.Select(d => $"{d.Weekday} {d.Title}")), Detail }
            .Where(t => t.Length > 0));
    }

    public MissedDayOptionViewModel(MissedDayViewModel owner, MissedDayUsed used)
    {
        _owner = owner;
        Choice = used.Choice;
        Title = used.Title;
        Detail = "";
        Tag = used.Text;
        Days = [];
        AccessibleName = $"{Title}. {Tag}";
    }

    /// <summary>Null for a used-up one.</summary>
    public MissedDayOption? Option { get; }
    public MissChoice Choice { get; }
    public bool IsUsed => Option is null;
    public bool IsAvailable => Option is not null;
    public string Title { get; }
    /// <summary>"Back to normal Friday · 2 left this week"</summary>
    public string Detail { get; }

    /// <summary>What happens to the streak ("Keeps streak", "Streak 12 → 0"), or why it can't be picked ("Used this week").</summary>
    public string Tag { get; }
    public bool IsSkip => Choice == MissChoice.Continue;
    public string AccessibleName { get; }

    /// <summary>The option waiting for confirmation.</summary>
    [ObservableProperty] public partial bool IsSelected { get; set; }

    /// <summary>The 7 days from today if this is chosen.</summary>
    public IReadOnlyList<MissedDayStripDayViewModel> Days { get; }
    public bool HasDays => Days.Count > 0;

    [RelayCommand]
    private void Choose()
    {
        if (IsAvailable) _owner.AskToConfirm(this);
    }
}

/// <summary>
/// The card Home shows the day after a missed training day, while a streak is at stake: what today needs, the options
/// with their next 7 days, and the used-up ones greyed. Each option asks for confirmation; the choice is final.
/// </summary>
public partial class MissedDayViewModel : ObservableObject
{
    private readonly MissedDayService _service;
    private readonly int _userId;
    private readonly Func<MissedDayResult, Task> _chosen;

    public MissedDayViewModel(MissedDayService service, int userId, MissedDayPrompt prompt, Func<MissedDayResult, Task> chosen)
    {
        _service = service;
        _userId = userId;
        _chosen = chosen;

        Heading = prompt.HasDayName ? $"You missed {prompt.MissedDayName} yesterday" : "You missed yesterday's workout";
        var ways = prompt.Options.Count(o => o.Choice != MissChoice.Continue);
        (NeedLead, NeedToday, NeedRest) = ways == 0
            ? ($"Your {prompt.StreakAtStake}-day streak can't be saved this week.", "", "")
            : prompt.HasDayName ? ("Do ", $"{prompt.MissedDayName} today", $" to save your {prompt.StreakAtStake}-day streak.")
            : ("", "Train today", $" to save your {prompt.StreakAtStake}-day streak.");

        SaveOptions = prompt.Options.Where(o => o.Choice != MissChoice.Continue)
            .Select(o => new MissedDayOptionViewModel(this, o, "Keeps streak"))
            .Concat(prompt.Used.Select(u => new MissedDayOptionViewModel(this, u)))
            .OrderBy(o => o.Choice == MissChoice.ShiftWeek ? 0 : 1).ToList();
        Skip = new MissedDayOptionViewModel(this, prompt.Options.Single(o => o.Choice == MissChoice.Continue),
            $"Streak {prompt.StreakAtStake} → 0");
        BonusText = !prompt.CanEarnWeekBonus || ways == 0 ? null
            : (ways == 1 ? "If saved" : "Saved either way")
              + $", the week bonus is {PointsCalculator.WeekCompleteGracePoints} pts, not {PointsCalculator.WeekCompletePoints}.";
    }

    public string Heading { get; }

    // "Do {Pull today} to save your 12-day streak.", with the middle in bold
    public string NeedLead { get; }
    public string NeedToday { get; }
    public string NeedRest { get; }
    public string Subheading => NeedLead + NeedToday + NeedRest;

    /// <summary>Shift my week and Use my rest day, in that order, also when used up.</summary>
    public IReadOnlyList<MissedDayOptionViewModel> SaveOptions { get; }
    public bool HasSaveOptions => SaveOptions.Count > 0;
    public MissedDayOptionViewModel Skip { get; }

    /// <summary>"Saved either way, the week bonus is 25 pts, not 50."; null when that week can't earn one anyway, or
    /// nothing can save the streak.</summary>
    public string? BonusText { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConfirming))]
    [NotifyPropertyChangedFor(nameof(ConfirmLabel))]
    [NotifyPropertyChangedFor(nameof(IsConfirmingSave))]
    [NotifyPropertyChangedFor(nameof(IsConfirmingSkip))]
    public partial MissedDayOptionViewModel? Pending { get; set; }

    public bool IsConfirming => Pending is not null;
    /// <summary>The lime button, for a choice that keeps the streak; the red one resets it.</summary>
    public bool IsConfirmingSave => Pending is { IsSkip: false };
    public bool IsConfirmingSkip => Pending is { IsSkip: true };
    /// <summary>The confirm button names the choice: "Shift my week", "Use my rest day", "Reset streak to 0".</summary>
    public string ConfirmLabel => Pending?.Option?.ConfirmLabel ?? "";

    partial void OnPendingChanged(MissedDayOptionViewModel? value)
    {
        foreach (var o in SaveOptions.Append(Skip)) o.IsSelected = o == value;
    }

    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial string? Error { get; set; }

    internal void AskToConfirm(MissedDayOptionViewModel option)
    {
        Error = null;
        Pending = option;
    }

    [RelayCommand] private void Cancel() => Pending = null;

    [RelayCommand]
    private async Task ConfirmAsync()
    {
        if (Pending is not { } option || IsBusy) return;
        IsBusy = true;
        try
        {
            var result = await _service.ChooseAsync(_userId, option.Choice);
            if (!result.Success) { Error = result.Error; Pending = null; return; }
            await _chosen(result);
        }
        catch (Exception)
        {
            Error = "Could not save your choice.";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
