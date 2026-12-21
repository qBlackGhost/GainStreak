using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace GymApp.Core;

/// <summary>One ingredient of a recipe (0.29.0): a snapshot of the food at the time (name and numbers per 100 g) with its grams, so
/// deleting or editing the original food never changes the recipe.</summary>
public record RecipeIngredient(string Name, string? Brand, double Grams, double KcalPer100, double ProteinPer100, double CarbsPer100, double FatPer100);

/// <summary>What a recipe is made of: the ingredients, how many servings it makes and, optionally, its cooked weight in grams
/// (when it loses or gains water). Stored as JSON on the recipe's own food.</summary>
public record RecipeData(IReadOnlyList<RecipeIngredient> Ingredients, double Servings = 1, double? CookedGrams = null);

/// <summary>The sums of a recipe. All numbers are unrounded; round only to show them.</summary>
public record RecipeTotals(double Kcal, double Protein, double Carbs, double Fat, double IngredientGrams, double WeightGrams, double Servings)
{
    public double KcalPer100 => Kcal * 100 / WeightGrams;
    public double ProteinPer100 => Protein * 100 / WeightGrams;
    public double CarbsPer100 => Carbs * 100 / WeightGrams;
    public double FatPer100 => Fat * 100 / WeightGrams;
    public double ServingGrams => WeightGrams / Servings;
    public double ServingKcal => Kcal / Servings;
    public double ServingProtein => Protein / Servings;
    public double ServingCarbs => Carbs / Servings;
    public double ServingFat => Fat / Servings;
}

/// <summary>The maths and limits of recipes (0.29.0). A recipe's weight is the cooked weight when given, else the sum of its
/// ingredients' grams; per 100 g is the total over that weight, and a serving is the weight over the servings.</summary>
public static class RecipeRules
{
    public const int MaxIngredients = 40;
    public const double MaxServings = 100;
    public const double MaxIngredientGrams = 10000;
    public const double MaxCookedGrams = 20000;

    /// <summary>The sums, or null when there are no ingredients or the servings or cooked weight are not usable.</summary>
    public static RecipeTotals? Compute(RecipeData data)
    {
        if (data.Ingredients.Count == 0 || !(data.Servings > 0) || double.IsInfinity(data.Servings)) return null;
        var grams = data.Ingredients.Sum(i => i.Grams);
        if (!(grams > 0)) return null;
        var weight = data.CookedGrams ?? grams;
        if (!(weight > 0)) return null;
        double K(Func<RecipeIngredient, double> per100) => data.Ingredients.Sum(i => per100(i) * i.Grams / 100);
        return new RecipeTotals(K(i => i.KcalPer100), K(i => i.ProteinPer100), K(i => i.CarbsPer100), K(i => i.FatPer100), grams, weight, data.Servings);
    }

    /// <summary>The first problem, as a sentence for the screen, or null when the recipe can be saved.</summary>
    public static string? Check(RecipeData data)
    {
        if (data.Ingredients.Count == 0) return "Add at least one ingredient.";
        if (data.Ingredients.Count > MaxIngredients) return $"A recipe can have at most {MaxIngredients} ingredients.";
        foreach (var i in data.Ingredients)
            if (!(i.Grams > 0) || i.Grams > MaxIngredientGrams) return $"{i.Name}: the grams must be more than 0 and at most {MaxIngredientGrams:#,0}.";
        if (!(data.Servings > 0) || data.Servings > MaxServings) return $"Servings must be more than 0 and at most {MaxServings:0}.";
        if (data.CookedGrams is { } c && (!(c > 0) || c > MaxCookedGrams)) return $"The cooked weight must be more than 0 and at most {MaxCookedGrams:#,0} g.";
        var t = Compute(data);
        if (t is null) return "Add at least one ingredient.";
        if (t.ServingGrams < FoodRules.MinServingGrams || t.ServingGrams > FoodRules.MaxServingGrams)
            return $"One serving would weigh {t.ServingGrams:0.#} g. A serving must be between {FoodRules.MinServingGrams:0} and {FoodRules.MaxServingGrams:#,0} g: change the servings.";
        if (t.KcalPer100 > FoodRules.MaxKcalPer100 || t.ProteinPer100 + t.CarbsPer100 + t.FatPer100 > FoodRules.MaxMacroPer100 + FoodRules.MacroSumSlack)
            return "The cooked weight is too low for these ingredients (more than 100 g of food in 100 g). Check it.";
        return null;
    }

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public static string ToJson(RecipeData data) => JsonSerializer.Serialize(data, Json);

    /// <summary>The recipe stored on a food, or null when there is none or it can't be read.</summary>
    public static RecipeData? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<RecipeData>(json, Json) is { Ingredients: not null } d ? d : null; }
        catch (JsonException) { return null; }
    }
}
