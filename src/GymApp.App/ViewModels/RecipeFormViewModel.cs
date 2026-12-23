using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymApp.Core;
using GymApp.Services;

namespace GymApp.App.ViewModels;

/// <summary>One ingredient row of the recipe editor: a food's name and numbers (a snapshot) with an editable amount in grams.</summary>
public partial class RecipeIngredientViewModel : ObservableObject
{
    private readonly RecipeFormViewModel _owner;

    public RecipeIngredientViewModel(RecipeIngredient ingredient, RecipeFormViewModel owner)
    {
        _owner = owner;
        Ingredient = ingredient;
        GramsText = ingredient.Grams.ToString("0.##", CultureInfo.InvariantCulture);
    }

    public RecipeIngredient Ingredient { get; }
    public string Name => Ingredient.Name;
    public string Sub => $"{CalorieGoals.K((int)Math.Round(Ingredient.KcalPer100))} kcal / 100 g";
    [ObservableProperty] public partial string GramsText { get; set; }
    partial void OnGramsTextChanged(string value) => _owner.Recalculate();

    /// <summary>The ingredient with the grams as typed; 0 while the box is empty or not a number.</summary>
    public RecipeIngredient Current => Ingredient with { Grams = FoodAmountViewModel.TryParse(GramsText, out var g) ? g : 0 };

    [RelayCommand] private void Remove() => _owner.Remove(this);
}

/// <summary>One ingredient's card on the Nutrition screen: its numbers for the chosen basis.</summary>
public record NutritionCard(string Name, string Grams, string Kcal, string Protein, string Carbs, string Fat);

/// <summary>The recipe editor (0.29.0): a name, ingredients with grams (found through the food search), servings and an optional
/// cooked weight. It shows the totals as they change and builds the <see cref="RecipeData"/> the service saves as a food.</summary>
public partial class RecipeFormViewModel : ObservableObject
{
    private readonly Func<string, CancellationToken, Task<IReadOnlyList<FoodInfo>>> _search;
    private CancellationTokenSource? _searching;

    public RecipeFormViewModel(Func<string, CancellationToken, Task<IReadOnlyList<FoodInfo>>> search, FoodInfo? from = null)
    {
        _search = search;
        Original = from;
        Title = from is null ? "New recipe" : "Edit recipe";
        if (from?.RecipeJson is null) { Recalculate(); return; }
        Name = from.Name;
        ServingName = from.ServingName ?? "";
        if (RecipeRules.FromJson(from.RecipeJson) is { } data)
        {
            foreach (var i in data.Ingredients) Rows.Add(new RecipeIngredientViewModel(i, this));
            ServingsText = data.Servings.ToString("0.##", CultureInfo.InvariantCulture);
            CookedText = data.CookedGrams is { } c ? c.ToString("0.##", CultureInfo.InvariantCulture) : "";
        }
        Recalculate();
    }

    public FoodInfo? Original { get; }
    public bool IsEditing => Original is not null;
    public string Title { get; }
    public ObservableCollection<RecipeIngredientViewModel> Rows { get; } = [];

    [ObservableProperty] public partial string Name { get; set; } = "";
    [ObservableProperty] public partial string ServingsText { get; set; } = "1";
    [ObservableProperty] public partial string CookedText { get; set; } = "";
    [ObservableProperty] public partial string ServingName { get; set; } = "";
    [ObservableProperty] public partial string? Error { get; set; }
    partial void OnNameChanged(string value) { if (Error is not null && !string.IsNullOrWhiteSpace(value)) Error = null; }
    partial void OnServingsTextChanged(string value) => Recalculate();
    partial void OnCookedTextChanged(string value) => Recalculate();

    // ----- The Nutrition screen (0.29.0): opened by Next, shows the result for 100 g, one serving or the whole recipe -----
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowEditor), nameof(ShowEditorAndEditing))] public partial bool IsNutrition { get; set; }
    [ObservableProperty] public partial bool HasTotals { get; set; }
    [ObservableProperty] public partial string? Hint { get; set; }
    [ObservableProperty] public partial string Subtitle { get; set; } = "";
    [ObservableProperty] public partial string BasisLabel { get; set; } = "";
    [ObservableProperty] public partial string BigKcal { get; set; } = "0";
    [ObservableProperty] public partial string ProteinText { get; set; } = "";
    [ObservableProperty] public partial string CarbsText { get; set; } = "";
    [ObservableProperty] public partial string FatText { get; set; } = "";
    [ObservableProperty] public partial string ProteinPercent { get; set; } = "";
    [ObservableProperty] public partial string CarbsPercent { get; set; } = "";
    [ObservableProperty] public partial string FatPercent { get; set; } = "";
    [ObservableProperty] public partial GridLength ProteinWidth { get; set; } = new(1, GridUnitType.Star);
    [ObservableProperty] public partial GridLength CarbsWidth { get; set; } = new(1, GridUnitType.Star);
    [ObservableProperty] public partial GridLength FatWidth { get; set; } = new(1, GridUnitType.Star);
    [ObservableProperty] public partial IReadOnlyList<NutritionCard> Cards { get; set; } = [];

    /// <summary>The editor shows unless the ingredient search or the Nutrition screen is open.</summary>
    public bool ShowEditor => !IsPicking && !IsNutrition;
    public bool ShowEditorAndEditing => ShowEditor && IsEditing;

    /// <summary>0 per 100 g, 1 per serving (the default), 2 the whole recipe.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsPer100Tab), nameof(IsServingTab), nameof(IsWholeTab))]
    public partial int BasisIndex { get; set; } = 1;
    public bool IsPer100Tab => BasisIndex == 0;
    public bool IsServingTab => BasisIndex == 1;
    public bool IsWholeTab => BasisIndex == 2;
    partial void OnBasisIndexChanged(int value) => Recalculate();
    [RelayCommand] private void ShowPer100() => BasisIndex = 0;
    [RelayCommand] private void ShowServing() => BasisIndex = 1;
    [RelayCommand] private void ShowWhole() => BasisIndex = 2;

    [RelayCommand] private void ShowNutrition() { if (TryBuild() is not null) IsNutrition = true; }
    [RelayCommand] private void BackToEdit() => IsNutrition = false;

    /// <summary>The recipe as typed, or null when the servings or cooked weight are not numbers.</summary>
    private RecipeData? Read(out string? problem)
    {
        problem = null;
        double servings = 1;
        if (!string.IsNullOrWhiteSpace(ServingsText) && !FoodAmountViewModel.TryParse(ServingsText, out servings)) { problem = "Servings must be a number, e.g. 2."; return null; }
        double? cooked = null;
        if (!string.IsNullOrWhiteSpace(CookedText))
        {
            if (!FoodAmountViewModel.TryParse(CookedText, out var c)) { problem = "The cooked weight must be a number, e.g. 620."; return null; }
            cooked = c;
        }
        return new RecipeData(Rows.Select(r => r.Current).ToList(), servings, cooked);
    }

    internal void Recalculate()
    {
        var data = Read(out var problem);
        var t = data is null || data.Ingredients.Any(i => !(i.Grams > 0)) ? null : RecipeRules.Compute(data);
        HasTotals = t is not null;
        Hint = problem ?? (data is { Ingredients.Count: > 0 } && t is null && problem is null ? "Enter the grams of each ingredient." : null);
        if (t is null) { Cards = []; return; }
        var cooked = data!.CookedGrams is not null;
        if (cooked) Hint = $"Per 100 g uses the cooked weight. Clear it to use the ingredients' {Fmt(t.IngredientGrams)} g.";

        // What one "unit" of the chosen basis is, as a factor on each ingredient's own amounts
        var (perIngredient, label) = BasisIndex switch
        {
            0 => (100 / t.WeightGrams, "per 100 g"),
            2 => (1.0, $"whole recipe ({Fmt(t.WeightGrams)} g)"),
            _ => (1 / t.Servings, $"per serving ({Fmt(t.ServingGrams)} g)")
        };
        BasisLabel = label;
        Subtitle = $"{(cooked ? "Cooked" : "Whole recipe")} {Fmt(t.WeightGrams)} g · {Fmt(t.Servings)} {(t.Servings == 1 ? "serving" : "servings")} of {Fmt(t.ServingGrams)} g";
        double kcal = t.Kcal * perIngredient, p = t.Protein * perIngredient, c = t.Carbs * perIngredient, f = t.Fat * perIngredient;
        BigKcal = CalorieGoals.K((int)Math.Round(kcal));
        ProteinText = $"{Fmt(p)} g";
        CarbsText = $"{Fmt(c)} g";
        FatText = $"{Fmt(f)} g";
        var energy = p * FoodRules.KcalPerGramProtein + c * FoodRules.KcalPerGramCarbs + f * FoodRules.KcalPerGramFat;
        double Share(double kcalOfMacro) => energy > 0 ? kcalOfMacro / energy : 0;
        double sp = Share(p * FoodRules.KcalPerGramProtein), sc = Share(c * FoodRules.KcalPerGramCarbs), sf = Share(f * FoodRules.KcalPerGramFat);
        ProteinPercent = $"{Math.Round(sp * 100):0}%";
        CarbsPercent = $"{Math.Round(sc * 100):0}%";
        FatPercent = $"{Math.Round(sf * 100):0}%";
        ProteinWidth = new GridLength(sp, GridUnitType.Star);
        CarbsWidth = new GridLength(sc, GridUnitType.Star);
        FatWidth = new GridLength(sf, GridUnitType.Star);
        Cards = data.Ingredients.Select(i => new NutritionCard(i.Name, GramsLine(i.Grams * perIngredient),
            $"{CalorieGoals.K((int)Math.Round(i.KcalPer100 * i.Grams / 100 * perIngredient))} kcal",
            $"{Fmt(i.ProteinPer100 * i.Grams / 100 * perIngredient)} g", $"{Fmt(i.CarbsPer100 * i.Grams / 100 * perIngredient)} g",
            $"{Fmt(i.FatPer100 * i.Grams / 100 * perIngredient)} g")).ToList();
    }

    /// <summary>The ingredient's grams for what is shown: "100 g in a serving", "52.6 g in 100 g", "200 g in the recipe".</summary>
    private string GramsLine(double grams) => $"{Fmt(grams)} g " + BasisIndex switch { 0 => "in 100 g", 2 => "in the recipe", _ => "in a serving" };

    private static string Fmt(double v) => Math.Round(v, 1).ToString("0.#", CultureInfo.InvariantCulture);

    internal void Remove(RecipeIngredientViewModel row)
    {
        Rows.Remove(row);
        Recalculate();
    }

    // ----- Adding an ingredient: the food search inside the page -----
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowEditor), nameof(ShowEditorAndEditing))] public partial bool IsPicking { get; set; }
    [ObservableProperty] public partial string PickText { get; set; } = "";
    [ObservableProperty] public partial IReadOnlyList<FoodInfo> PickResults { get; set; } = [];
    [ObservableProperty] public partial string? PickMessage { get; set; }
    public bool CanAddIngredient => Rows.Count < RecipeRules.MaxIngredients;

    /// <summary>The latest ingredient search, for tests to await.</summary>
    public Task PickTask { get; private set; } = Task.CompletedTask;

    [RelayCommand] private void StartPick() { PickText = ""; PickResults = []; PickMessage = null; IsPicking = true; }
    [RelayCommand] private void Pick(FoodInfo food) => AddIngredient(food);
    [RelayCommand] private void CancelPick() { _searching?.Cancel(); IsPicking = false; }
    partial void OnPickTextChanged(string value) => PickTask = RunPickAsync(value);

    private async Task RunPickAsync(string text)
    {
        _searching?.Cancel();
        var cts = _searching = new CancellationTokenSource();
        PickMessage = null;
        if (string.IsNullOrWhiteSpace(text)) { PickResults = []; return; }
        try
        {
            await Task.Delay(250, cts.Token);
            var found = await _search(text, cts.Token);
            if (cts.IsCancellationRequested) return;
            PickResults = found.Where(f => !f.IsRecipe || f.FoodId != Original?.FoodId).ToList();
            PickMessage = PickResults.Count == 0 ? "No foods found." : null;
        }
        catch (OperationCanceledException) { }
        catch (Exception) { PickMessage = "Could not search."; }
    }

    /// <summary>Adds a found food as an ingredient. Its amount starts at one serving, or 100 g. False (with the reason in
    /// <see cref="PickMessage"/>) when the food lacks the numbers a recipe needs.</summary>
    public bool AddIngredient(FoodInfo food)
    {
        if (food.Problem is not null || food.ProteinPer100 is null || food.CarbsPer100 is null || food.FatPer100 is null)
        {
            PickMessage = $"{food.Name} has no protein, carbs and fat yet. Open it from the search and fix it first.";
            return false;
        }
        if (!CanAddIngredient) { PickMessage = $"A recipe can have at most {RecipeRules.MaxIngredients} ingredients."; return false; }
        var grams = food.HasServing ? food.ServingGrams!.Value : 100;
        Rows.Add(new RecipeIngredientViewModel(new RecipeIngredient(food.Name, food.Brand, grams, food.KcalPer100,
            food.ProteinPer100.Value, food.CarbsPer100.Value, food.FatPer100.Value), this));
        _searching?.Cancel();
        IsPicking = false;
        OnPropertyChanged(nameof(CanAddIngredient));
        Recalculate();
        return true;
    }

    /// <summary>What the service saves, or null with <see cref="Error"/> set.</summary>
    public (string Name, string? ServingName, RecipeData Data)? TryBuild()
    {
        Error = null;
        if (string.IsNullOrWhiteSpace(Name)) { Error = "Give the recipe a name."; return null; }
        var data = Read(out var problem);
        if (data is null) { Error = problem; return null; }
        Error = RecipeRules.Check(data);
        return Error is null ? (Name.Trim(), string.IsNullOrWhiteSpace(ServingName) ? null : ServingName.Trim(), data) : null;
    }
}
