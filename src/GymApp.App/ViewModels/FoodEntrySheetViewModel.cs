using System;
using System.Threading.Tasks;
using GymApp.Core;
using GymApp.Services;

namespace GymApp.App.ViewModels;

/// <summary>
/// Phones (0.29.0): one of today's entries tapped on the Calories tab, in a sheet from the bottom: the amount (or a Quick
/// add's macros) with Save and Delete. It closes after either.
/// </summary>
public class FoodEntrySheetViewModel(AddFoodViewModel add) : ViewModelBase
{
    public AddFoodViewModel Add { get; } = add;

    public Task LoadAsync(FoodEntryInfo entry, Func<FoodResult, Task> changed) => Add.LoadEntrySheetAsync(entry, changed);
}
