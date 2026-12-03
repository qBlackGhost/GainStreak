using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.Input;
using GymApp.Core;

namespace GymApp.App.ViewModels;

/// <summary>Tips (0.28.0, backlog 5b): the five general tips, all visible, and the disclaimer. Opened from the "i"
/// beside the Workouts title on phones; back goes to Workouts.</summary>
public partial class TipsViewModel(Func<MainViewModel> shell) : ViewModelBase
{
    public IReadOnlyList<GeneralTip> Tips => GeneralTips.All;
    public string Disclaimer => GeneralTips.Disclaimer;

    [RelayCommand] private void Back() => shell().GoBack();
}
