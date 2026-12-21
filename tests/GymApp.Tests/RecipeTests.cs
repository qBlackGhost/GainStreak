using GymApp.App.ViewModels;
using GymApp.Core;
using GymApp.Data.Models;
using GymApp.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace GymApp.Tests;

public class RecipeRulesTests
{
    private static RecipeIngredient Ing(string name, double grams, double kcal, double p, double c, double f) => new(name, null, grams, kcal, p, c, f);

    private static RecipeData Bowl(double servings = 2, double? cooked = null) => new(
        [Ing("Chicken", 200, 165, 31, 0, 3.6), Ing("Rice", 250, 130, 2.7, 28, 0.3), Ing("Oil", 10, 884, 0, 0, 100)], servings, cooked);

    [Fact] public void Totals_AddUpTheIngredients_AndWeighTheirGrams()
    {
        var t = RecipeRules.Compute(Bowl())!;
        Assert.Equal(330 + 325 + 88.4, t.Kcal, 3);
        Assert.Equal(62 + 6.75, t.Protein, 3);
        Assert.Equal(70, t.Carbs, 3);
        Assert.Equal(7.2 + 0.75 + 10, t.Fat, 3);
        Assert.Equal(460, t.IngredientGrams);
        Assert.Equal(460, t.WeightGrams);
    }

    [Fact] public void Per100AndPerServing_FollowTheWeightAndTheServings()
    {
        var t = RecipeRules.Compute(Bowl())!;
        Assert.Equal(743.4 / 4.6, t.KcalPer100, 3);
        Assert.Equal(230, t.ServingGrams, 3);
        Assert.Equal(743.4 / 2, t.ServingKcal, 3);
        // A serving's kcal is the same either way you get to it
        Assert.Equal(t.ServingKcal, t.KcalPer100 * t.ServingGrams / 100, 3);
    }

    [Fact] public void CookedWeight_ReplacesTheSumOfIngredients_ForPer100AndServing()
    {
        var t = RecipeRules.Compute(Bowl(2, 620))!;
        Assert.Equal(743.4, t.Kcal, 3);                       // the energy doesn't change
        Assert.Equal(620, t.WeightGrams);
        Assert.Equal(743.4 / 6.2, t.KcalPer100, 3);
        Assert.Equal(310, t.ServingGrams, 3);
        Assert.Equal(460, t.IngredientGrams);
    }

    [Fact] public void Servings_CanBeFractional()
        => Assert.Equal(460 / 1.5, RecipeRules.Compute(Bowl(1.5))!.ServingGrams, 3);

    [Fact] public void NothingToCompute_WithoutIngredientsOrUsableNumbers()
    {
        Assert.Null(RecipeRules.Compute(new RecipeData([], 1)));
        Assert.Null(RecipeRules.Compute(Bowl(0)));
        Assert.Null(RecipeRules.Compute(new RecipeData([Ing("Rice", 0, 130, 2, 28, 0)], 1)));
        Assert.Equal("Add at least one ingredient.", RecipeRules.Check(new RecipeData([], 1)));
    }

    [Fact] public void Check_RefusesLimitsAndImpossibleWeights()
    {
        Assert.Null(RecipeRules.Check(Bowl()));
        Assert.Contains("Servings", RecipeRules.Check(Bowl(0)));
        Assert.Contains("Servings", RecipeRules.Check(Bowl(101)));
        Assert.Contains("cooked weight", RecipeRules.Check(Bowl(2, -5)));
        Assert.Contains("Rice", RecipeRules.Check(new RecipeData([Ing("Rice", 0, 130, 2.7, 28, 0.3)], 1)));
        Assert.Contains("serving", RecipeRules.Check(Bowl(2, 1))!);                // 0.5 g servings
        Assert.Contains("too low", RecipeRules.Check(Bowl(1, 60))!);               // 460 g of food cooked down to 60 g
    }

    [Fact] public void Json_RoundTrips_AndBadJsonIsNoRecipe()
    {
        var back = RecipeRules.FromJson(RecipeRules.ToJson(Bowl(3, 700)))!;
        Assert.Equal(3, back.Servings);
        Assert.Equal(700, back.CookedGrams);
        Assert.Equal(3, back.Ingredients.Count);
        Assert.Equal(Bowl().Ingredients[1], back.Ingredients[1]);
        Assert.Null(RecipeRules.FromJson(null));
        Assert.Null(RecipeRules.FromJson("{ nope"));
    }
}

public class RecipeServiceTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 21);
    private readonly TestDb _db = new();
    private readonly CalorieService _calories;
    private readonly PointsService _points;
    private readonly int _alice;

    public RecipeServiceTests()
    {
        _points = new PointsService(_db);
        _calories = new CalorieService(_db, _points);
        _alice = _db.AddUser("alice");
    }

    public void Dispose() { _db.Dispose(); SqliteConnection.ClearAllPools(); }

    private FoodService Svc() => new(_db, new OpenFoodFactsClient(FakeHttpHandler.Json("{\"hits\":[]}"), TimeSpan.Zero, TimeSpan.Zero), _calories, _points);

    private static RecipeIngredient Ing(string name, double grams, double kcal, double p, double c, double f) => new(name, null, grams, kcal, p, c, f);

    private static RecipeData Bowl(double servings = 2, double? cooked = null) => new(
        [Ing("Chicken", 200, 165, 31, 0, 3.6), Ing("Rice", 250, 130, 2.7, 28, 0.3), Ing("Oil", 10, 884, 0, 0, 100)], servings, cooked);

    [Fact] public async Task Save_MakesAFoodOfYourOwn_WithPer100AndServing()
    {
        var r = await Svc().SaveRecipeAsync(_alice, null, "Chicken rice bowl", "1 bowl", Bowl());
        Assert.True(r.Success, r.Error);
        var f = r.Food!;
        Assert.True(f.IsRecipe);
        Assert.Equal(FoodSource.Mine, f.Source);
        Assert.Equal("Recipe", f.Origin);
        Assert.Equal(161.6, f.KcalPer100);                // 743.4 / 4.6
        Assert.Equal(230, f.ServingGrams);
        Assert.Equal("1 bowl", f.ServingName);
        Assert.Equal(372, f.Kcal);                        // one serving, rounded
        Assert.Equal(15.0, f.ProteinPer100!.Value, 1);
    }

    [Fact] public async Task ARecipeIsFoundByName_AndLoggedByServingsOrGrams()
    {
        var saved = (await Svc().SaveRecipeAsync(_alice, null, "Chicken rice bowl", "1 bowl", Bowl())).Food!;
        var found = (await Svc().SearchLocalAsync(_alice, "chicken rice")).Single(f => f.FoodId == saved.FoodId);
        Assert.True(found.IsRecipe);

        var byServing = await Svc().LogAsync(_alice, found, Meal.Dinner, 1.5, AmountUnit.Servings, Today);
        Assert.True(byServing.Success, byServing.Error);
        Assert.Equal(558, byServing.Entry!.Kcal);         // 1.5 x 230 g at 161.6 per 100 g
        Assert.Equal(345, byServing.Entry.Grams);

        var byGrams = await Svc().LogAsync(_alice, found, Meal.Dinner, 100, AmountUnit.Grams, Today);
        Assert.Equal(162, byGrams.Entry!.Kcal);
    }

    [Fact] public async Task ARecipeShowsInRecentsAndStarred()
    {
        var saved = (await Svc().SaveRecipeAsync(_alice, null, "Bowl", null, Bowl())).Food!;
        await Svc().SetFavouriteAsync(_alice, saved, true);
        await Svc().LogAsync(_alice, saved, Meal.Lunch, 1, AmountUnit.Servings, Today);
        Assert.True((await Svc().RecentsAsync(_alice)).Single().IsRecipe);
        Assert.True((await Svc().FavouritesAsync(_alice)).Single().IsRecipe);
    }

    [Fact] public async Task NoServingName_IsOneServing()
        => Assert.Equal("1 serving", (await Svc().SaveRecipeAsync(_alice, null, "Bowl", "  ", Bowl())).Food!.ServingName);

    [Fact] public async Task Editing_ChangesTheRecipe_ButLoggedEntriesKeepTheirNumbers()
    {
        var saved = (await Svc().SaveRecipeAsync(_alice, null, "Bowl", "1 bowl", Bowl())).Food!;
        var logged = (await Svc().LogAsync(_alice, saved, Meal.Dinner, 1, AmountUnit.Servings, Today)).Entry!;
        Assert.Equal(372, logged.Kcal);

        // Twice the oil, three servings
        var data = Bowl(3) with { Ingredients = [.. Bowl().Ingredients.Take(2), Ing("Oil", 30, 884, 0, 0, 100)] };
        var edited = await Svc().SaveRecipeAsync(_alice, saved, "Bowl XL", "1 plate", data);
        Assert.True(edited.Success, edited.Error);
        Assert.Equal(saved.FoodId, edited.Food!.FoodId);           // same food, changed in place
        Assert.Equal("Bowl XL", edited.Food.Name);
        Assert.Equal(480 / 3.0, edited.Food.ServingGrams);

        var day = await Svc().GetDayAsync(_alice, Today);
        Assert.Equal(372, day.Entries.Single().Kcal);              // the entry did not move
        Assert.Equal(372, day.Kcal);
        await using var db = _db.CreateDbContext();
        Assert.Equal(1, await db.Foods.CountAsync(f => f.UserId == _alice && f.RecipeJson != null));
    }

    [Fact] public async Task ADeletedIngredientFood_NeverChangesTheRecipe()
    {
        // The ingredient was a food of the user's own; it is deleted after the recipe is saved
        var flour = (await Svc().CreateTypedFoodAsync(_alice, new FoodInput("Flour", null, false, null, 10, 76, 1, null, null))).Food!;
        var data = new RecipeData([Ing(flour.Name, 200, flour.KcalPer100, 10, 76, 1)], 4);
        var saved = (await Svc().SaveRecipeAsync(_alice, null, "Bread", null, data)).Food!;
        Assert.True((await Svc().DeleteFoodAsync(_alice, flour.FoodId!.Value)).Success);

        var again = (await Svc().GetFoodAsync(_alice, saved.FoodId!.Value))!;
        var back = RecipeRules.FromJson(again.RecipeJson)!;
        Assert.Equal("Flour", back.Ingredients.Single().Name);
        Assert.Equal(saved.KcalPer100, again.KcalPer100);
        // and the recipe can still be edited and saved
        Assert.True((await Svc().SaveRecipeAsync(_alice, again, "Bread", null, back with { Servings = 8 })).Success);
    }

    [Fact] public async Task DeletingARecipe_KeepsTheEntriesAlreadyLogged()
    {
        var saved = (await Svc().SaveRecipeAsync(_alice, null, "Bowl", "1 bowl", Bowl())).Food!;
        await Svc().LogAsync(_alice, saved, Meal.Dinner, 1, AmountUnit.Servings, Today);
        Assert.True((await Svc().DeleteFoodAsync(_alice, saved.FoodId!.Value)).Success);
        Assert.Equal(372, (await Svc().GetDayAsync(_alice, Today)).Kcal);
        Assert.DoesNotContain(await Svc().SearchLocalAsync(_alice, "Bowl"), f => f.FoodId == saved.FoodId);
    }

    [Fact] public async Task BadRecipes_AreRefused_AndNothingIsSaved()
    {
        Assert.False((await Svc().SaveRecipeAsync(_alice, null, " ", null, Bowl())).Success);
        Assert.False((await Svc().SaveRecipeAsync(_alice, null, "Empty", null, new RecipeData([], 1))).Success);
        Assert.False((await Svc().SaveRecipeAsync(_alice, null, "Bowl", null, Bowl(0))).Success);
        Assert.False((await Svc().SaveRecipeAsync(_alice, new FoodInfo(9999, FoodSource.Mine, null, "x", null, false, 1, 1, 1, 1, null, null, RecipeJson: "{}"), "x", null, Bowl())).Success);
        await using var db = _db.CreateDbContext();
        Assert.Empty(db.Foods.Where(f => f.UserId == _alice));
    }

    [Fact] public async Task AnotherUsersRecipe_CantBeEdited()
    {
        var bob = _db.AddUser("bob");
        var saved = (await Svc().SaveRecipeAsync(_alice, null, "Bowl", null, Bowl())).Food!;
        Assert.False((await Svc().SaveRecipeAsync(bob, saved, "Mine now", null, Bowl())).Success);
    }

    [Fact] public async Task SavedNumbers_AreRoundedOnlyForTheFood()
    {
        // 3 x 33.3 g of something at 333.33 kcal: the per 100 g is rounded to 0.1, the stored recipe keeps its grams
        var data = new RecipeData([Ing("Mix", 99.9, 333.33, 10.123, 20.456, 5.789)], 3);
        var f = (await Svc().SaveRecipeAsync(_alice, null, "Mix", null, data)).Food!;
        Assert.Equal(333.3, f.KcalPer100);
        Assert.Equal(10.12, f.ProteinPer100);
        Assert.Equal(33.3, f.ServingGrams);
        Assert.Equal(99.9, RecipeRules.FromJson(f.RecipeJson)!.Ingredients.Single().Grams);
    }
}

public class RecipeFormViewModelTests
{
    private static FoodInfo Food(string name, double kcal, double? p, double? c, double? f, double? serving = null, string? problem = null) =>
        new(1, FoodSource.Mine, null, name, null, false, kcal, p, c, f, serving is null ? null : "1 piece", serving, Problem: problem);

    private static RecipeFormViewModel Form(FoodInfo? from = null) => new((_, _) => Task.FromResult<IReadOnlyList<FoodInfo>>([]), from);

    [Fact] public void Empty_ShowsNoTotals_AndCantBeSaved()
    {
        var form = Form();
        Assert.False(form.HasTotals);
        form.Name = "Soup";
        Assert.Null(form.TryBuild());
        Assert.Equal("Add at least one ingredient.", form.Error);
    }

    [Fact] public void AddingIngredients_StartsAtOneServing_OrOneHundredGrams_AndTotalsFollowTheGrams()
    {
        var form = Form();
        Assert.True(form.AddIngredient(Food("Rice", 130, 2.7, 28, 0.3)));
        Assert.True(form.AddIngredient(Food("Egg", 143, 12.6, 0.7, 9.5, serving: 50)));
        Assert.Equal("100", form.Rows[0].GramsText);
        Assert.Equal("50", form.Rows[1].GramsText);
        Assert.Equal("202", form.BigKcal);                      // 130 + 71.5
        form.Rows[0].GramsText = "200";
        Assert.Equal("332", form.BigKcal);
        form.ServingsText = "2";
        Assert.Equal("166", form.BigKcal);                                   // per serving is the default
        form.BasisIndex = 2;
        Assert.Equal("332", form.BigKcal);
        form.BasisIndex = 0;                                              // 332 kcal over 250 g
        Assert.Equal("133", form.BigKcal);
        form.BasisIndex = 1;
        form.CookedText = "200";
        Assert.StartsWith("Cooked 200 g · 2 servings of 100 g", form.Subtitle);
        form.Rows[0].GramsText = "";                                      // not a number yet: no totals
        Assert.False(form.HasTotals);
        form.Name = "Mix";
        Assert.Null(form.TryBuild());
        Assert.Contains("Rice", form.Error);
    }

    [Fact] public void Nutrition_CardsAddUpToTheBigNumbers_ForEveryBasis_AndTheBarFollowsTheCalories()
    {
        var form = Form();
        form.Name = "Bowl";
        form.AddIngredient(Food("Chicken", 120, 22.5, 0, 2.6));
        form.AddIngredient(Food("Rice", 130, 2.8, 28, 0.3));
        form.Rows[0].GramsText = "200";
        form.Rows[1].GramsText = "180";
        form.ServingsText = "2";
        foreach (var basis in new[] { 0, 1, 2 })
        {
            form.BasisIndex = basis;
            var kcal = form.Cards.Sum(c => int.Parse(c.Kcal.Replace(" kcal", "").Replace(",", "")));
            Assert.InRange(kcal - int.Parse(form.BigKcal.Replace(",", "")), -1, 1);   // each card is rounded on its own
            var protein = form.Cards.Sum(c => double.Parse(c.Protein.Replace(" g", ""), System.Globalization.CultureInfo.InvariantCulture));
            Assert.InRange(protein - double.Parse(form.ProteinText.Replace(" g", ""), System.Globalization.CultureInfo.InvariantCulture), -0.11, 0.11);
        }
        // The bar is the share of calories (4 / 4 / 9 per gram), whole recipe: P 49.9 g, C 50.4 g, F 5.7 g
        form.BasisIndex = 2;
        Assert.Equal(199.6 / 452.5, form.ProteinWidth.Value, 1);
        Assert.Equal(1.0, form.ProteinWidth.Value + form.CarbsWidth.Value + form.FatWidth.Value, 3);
        Assert.Equal("44%", form.ProteinPercent);
        Assert.False(form.IsNutrition);
        form.ShowNutritionCommand.Execute(null);
        Assert.True(form.IsNutrition);
        Assert.False(form.ShowEditor);
        form.BackToEditCommand.Execute(null);
        Assert.True(form.ShowEditor);
    }

    [Fact] public void Nutrition_IngredientGrams_FollowTheSwitch()
    {
        var form = Form();
        form.AddIngredient(Food("Chicken", 120, 22.5, 0, 2.6));
        form.AddIngredient(Food("Rice", 130, 2.8, 28, 0.3));
        form.Rows[0].GramsText = "200";
        form.Rows[1].GramsText = "180";
        form.ServingsText = "2";
        Assert.Equal("100 g in a serving", form.Cards[0].Grams);
        Assert.Equal("90 g in a serving", form.Cards[1].Grams);
        form.BasisIndex = 2;
        Assert.Equal("200 g in the recipe", form.Cards[0].Grams);
        form.BasisIndex = 0;                                   // 200 of 380 g
        Assert.Equal("52.6 g in 100 g", form.Cards[0].Grams);
        Assert.Equal("47.4 g in 100 g", form.Cards[1].Grams);
    }

    [Fact] public void AmountSheet_ShowsEachMacrosShareOfTheCalories()
    {
        var f = Food("Bowl", 125, 13.1, 13.3, 1.5);
        var vm = new FoodAmountViewModel(f, UnitSystem.Metric);
        Assert.Equal("44%", vm.ProteinPercent);
        Assert.Equal("45%", vm.CarbsPercent);
        Assert.Equal("11%", vm.FatPercent);
        Assert.Equal("", new FoodAmountViewModel(Food("Mystery", 100, null, null, null), UnitSystem.Metric).ProteinPercent);
    }

    [Fact] public void Next_NeedsANameAndValidNumbers_ElseStaysOnTheEditor()
    {
        var form = Form();
        form.AddIngredient(Food("Rice", 130, 2.7, 28, 0.3));
        form.ShowNutritionCommand.Execute(null);
        Assert.False(form.IsNutrition);
        Assert.Equal("Give the recipe a name.", form.Error);
    }

    [Fact] public void AFoodWithoutMacrosOrWithAProblem_IsNotAnIngredient()
    {
        var form = Form();
        Assert.False(form.AddIngredient(Food("Mystery", 100, null, null, null)));
        Assert.False(form.AddIngredient(Food("Odd", 100, 1, 1, 1, problem: FoodRules.LooksWrong)));
        Assert.Empty(form.Rows);
        Assert.NotNull(form.PickMessage);
    }

    [Fact] public void RemovingAnIngredient_UpdatesTheTotals()
    {
        var form = Form();
        form.AddIngredient(Food("Rice", 130, 2.7, 28, 0.3));
        form.AddIngredient(Food("Oil", 884, 0, 0, 100));
        form.Rows[1].RemoveCommand.Execute(null);
        Assert.Equal("130", form.BigKcal);
    }

    [Fact] public void EditingARecipe_ReopensItsIngredientsServingsAndCookedWeight()
    {
        var data = new RecipeData([new("Rice", null, 250, 130, 2.7, 28, 0.3)], 2, 600);
        var food = Food("Rice bowl", 54, 1, 12, 0.1, 300) with { RecipeJson = RecipeRules.ToJson(data), ServingName = "1 bowl" };
        var form = Form(food);
        Assert.True(form.IsEditing);
        Assert.Equal("Rice bowl", form.Name);
        Assert.Equal("1 bowl", form.ServingName);
        Assert.Equal("250", form.Rows.Single().GramsText);
        Assert.Equal("2", form.ServingsText);
        Assert.Equal("600", form.CookedText);
        var built = form.TryBuild()!.Value;
        Assert.Equal(data, built.Data with { Ingredients = built.Data.Ingredients.ToList() }, new RecipeDataComparer());
    }

    private sealed class RecipeDataComparer : IEqualityComparer<RecipeData>
    {
        public bool Equals(RecipeData? a, RecipeData? b) => a!.Servings == b!.Servings && a.CookedGrams == b.CookedGrams && a.Ingredients.SequenceEqual(b.Ingredients);
        public int GetHashCode(RecipeData d) => 0;
    }
}
