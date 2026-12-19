using System;
using System.Threading.Tasks;
using GymApp.Core;
using GymApp.Services;

namespace GymApp.App.ViewModels;

/// <summary>
/// Phones (0.29.0, calories rework A): adding food is a full page pushed from a meal's "+" on the Calories tab (or Home's
/// Manage food), titled "Add to Lunch" with the back chevron beside it. The add food model does the work; this only hosts it
/// as a screen, so the shell's back stack and the phones' back button step through its pop-up and sub-pages first.
/// </summary>
public class AddFoodPageViewModel(AddFoodViewModel add) : ViewModelBase, IClosesOnBack
{
    public AddFoodViewModel Add { get; } = add;

    /// <param name="leave">Goes back from the page (the shell's GoBack).</param>
    public void Load(Meal? meal, Func<FoodResult, Task> changed, Action leave) => Add.LoadPage(meal, changed, leave);

    /// <summary>Closes the meal pill, the amount pop-up or a sub-page first; false leaves the page.</summary>
    public bool CloseOnBack() => Add.StepBack();
}
