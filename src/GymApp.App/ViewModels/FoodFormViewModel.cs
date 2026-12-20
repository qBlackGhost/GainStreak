using System;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymApp.Core;
using GymApp.Services;

namespace GymApp.App.ViewModels;

/// <summary>
/// The New food form (Phase 26), also used to edit a food and to fix a product whose numbers look wrong: name, brand,
/// protein, carbs and fat per 100 g (100 ml) <b>or</b> per serving (all three required, 0 is fine), the serving's name and
/// weight, and whether it is a liquid. There is no calorie field (Phase 27): the calories are worked out from the macros and
/// shown live as "= 330 kcal". Per-serving numbers are converted to per 100 g when saved; the rules are <see cref="FoodRules"/>'s.
/// </summary>
public partial class FoodFormViewModel : ObservableObject
{
    public FoodFormViewModel(FoodInfo? from = null, string title = "New food", string? notice = null)
    {
        Title = title;
        Notice = notice;
        if (from is null) return;
        Original = from;
        Barcode = from.Source == FoodSource.OpenFoodFacts || from.Source == FoodSource.Mine ? from.SourceKey : null;
        Name = from.Name;
        Brand = from.Brand ?? "";
        IsLiquid = from.IsLiquid;
        ProteinText = Text(from.ProteinPer100);
        CarbsText = Text(from.CarbsPer100);
        FatText = Text(from.FatPer100);
        ServingName = from.ServingName ?? "";
        ServingGramsText = from.ServingGrams is { } g ? Text(g) : "";
    }

    /// <summary>The check screen of a scanned label (0.29.0): the numbers the reader found, per 100 g when it has them (calculated
    /// from the serving when that is all the label gave), the gaps left empty and marked, and its notes as the notice. Nothing
    /// is saved until the user taps a button.</summary>
    public static FoodFormViewModel FromLabel(LabelScan scan, string? barcode)
    {
        var perServing = scan.Per100.IsEmpty && scan.PerServing is { IsEmpty: false };
        var v = perServing ? scan.PerServing! : scan.Per100;
        var notes = scan.Notes.ToList();
        var form = new FoodFormViewModel(null, "Check the numbers", notes.Count == 0 ? null : string.Join(" ", notes))
        {
            Barcode = barcode,
            IsFromLabel = true,
            IsLiquid = scan.IsLiquid,
            BasisIndex = perServing ? 1 : 0,
            ProteinText = Text(v.Protein),
            CarbsText = Text(v.Carbs),
            FatText = Text(v.Fat),
        };
        if (scan.ServingGrams is { } g && FoodRules.CheckServing(g) is null)
        {
            form.ServingGramsText = Text(g);
            form.ServingName = "1 serving";
        }
        // The label's own calories (0.29.0): shown in an editable field and kept when the macros are edited; without them the
        // field follows the macros, as for every other food.
        if (v.Kcal is { } labelKcal && labelKcal >= 0)
        {
            form._kcalOwn = true;
            form.KcalText = Text(labelKcal);
        }
        else form.SyncKcal();
        form.MissingProtein = v.Protein is null;
        form.MissingCarbs = v.Carbs is null;
        form.MissingFat = v.Fat is null;
        return form;
    }

    /// <summary>True for the check screen of a scanned label: it shows Save without logging and the edit note.</summary>
    public bool IsFromLabel { get; private init; }

    /// <summary>The main button: "Save and log" for a scanned food (it opens the amount next), else "Save food".</summary>
    public string SaveLabel => IsFromLabel ? "Save and log" : "Save food";
    private bool MissingProtein { get; set; }
    private bool MissingCarbs { get; set; }
    private bool MissingFat { get; set; }

    /// <summary>Amber until the user fills in what the scan could not read.</summary>
    public bool ProteinAmber => MissingProtein && string.IsNullOrWhiteSpace(ProteinText);
    public bool CarbsAmber => MissingCarbs && string.IsNullOrWhiteSpace(CarbsText);
    public bool FatAmber => MissingFat && string.IsNullOrWhiteSpace(FatText);
    partial void OnProteinTextChanged(string value) { OnPropertyChanged(nameof(ProteinAmber)); SyncKcal(); }
    partial void OnCarbsTextChanged(string value) { OnPropertyChanged(nameof(CarbsAmber)); SyncKcal(); }
    partial void OnFatTextChanged(string value) { OnPropertyChanged(nameof(FatAmber)); SyncKcal(); }

    // The calories field of a scanned label. _kcalOwn: the label's figure or the user's own typing, so editing protein, carbs
    // or fat never recomputes it; otherwise it follows the macros.
    private bool _kcalOwn;
    private bool _settingKcal;
    [ObservableProperty] public partial string KcalText { get; set; } = "";
    partial void OnKcalTextChanged(string value)
    {
        if (_settingKcal) return;
        _kcalOwn = !string.IsNullOrWhiteSpace(value);   // emptied again: back to following the macros
        if (!_kcalOwn) SyncKcal();
    }
    private void SyncKcal()
    {
        if (!IsFromLabel || _kcalOwn) return;
        _settingKcal = true;
        KcalText = FoodAmountViewModel.TryParse(ProteinText, out var p) && FoodAmountViewModel.TryParse(CarbsText, out var c) && FoodAmountViewModel.TryParse(FatText, out var f)
            ? FoodRules.KcalFromMacros(p, c, f).ToString(CultureInfo.InvariantCulture) : "";
        _settingKcal = false;
    }

    /// <summary>True when the check screen shows the calories field (a scanned label).</summary>
    public bool ShowKcalField => IsFromLabel;
    public bool ShowKcalPreview => !IsFromLabel;

    /// <summary>Under the buttons of a scanned food.</summary>
    public string LabelFooter => string.IsNullOrEmpty(Barcode)
        ? "You can edit this food later."
        : "You can edit this food later. Next time, scanning this barcode finds it.";

    /// <summary>The food being edited, or null for a new one.</summary>
    public FoodInfo? Original { get; }

    /// <summary>A barcode to save the food under (the scanned one), or null.</summary>
    public string? Barcode { get; init; }

    /// <summary>"Barcode 5941000010000" while a barcode is being saved with the food, else null.</summary>
    public string? BarcodeLine => string.IsNullOrEmpty(Barcode) ? null : $"Barcode {Barcode}";

    public string Title { get; }
    public string? Notice { get; }

    [ObservableProperty] public partial string Name { get; set; } = "";
    [ObservableProperty] public partial string Brand { get; set; } = "";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(KcalPreview))] public partial string ProteinText { get; set; } = "";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(KcalPreview))] public partial string CarbsText { get; set; } = "";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(KcalPreview))] public partial string FatText { get; set; } = "";
    [ObservableProperty] public partial string ServingName { get; set; } = "";
    [ObservableProperty] public partial string ServingGramsText { get; set; } = "";
    [ObservableProperty] public partial bool IsLiquid { get; set; }
    [ObservableProperty] public partial string? Error { get; set; }

    /// <summary>0 = numbers are per 100 g (100 ml), 1 = per serving.</summary>
    [ObservableProperty] public partial int BasisIndex { get; set; }

    /// <summary>"= 330 kcal" for the macros as typed (per 100 g or per serving, whichever the pill says); "= — kcal" until all three
    /// are numbers.</summary>
    public string KcalPreview =>
        FoodAmountViewModel.TryParse(ProteinText, out var p) && FoodAmountViewModel.TryParse(CarbsText, out var c) && FoodAmountViewModel.TryParse(FatText, out var f)
            ? $"= {CalorieGoals.K(FoodRules.KcalFromMacros(p, c, f))} kcal"
            : "= — kcal";

    public string BasisUnit => IsLiquid ? "100 ml" : "100 g";
    public bool IsPerServing => BasisIndex == 1;
    public string Per100Label => $"Per {BasisUnit}";

    public bool IsPer100 => BasisIndex == 0;
    [RelayCommand] private void PickPer100() => BasisIndex = 0;
    [RelayCommand] private void PickPerServing() => BasisIndex = 1;

    partial void OnBasisIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsPerServing));
        OnPropertyChanged(nameof(IsPer100));
    }
    partial void OnIsLiquidChanged(bool value)
    {
        OnPropertyChanged(nameof(BasisUnit));
        OnPropertyChanged(nameof(Per100Label));
    }

    /// <summary>The input for <see cref="FoodService"/> (its kcal is worked out from the macros), or null with <see cref="Error"/>
    /// set. The numbers become per 100 g.</summary>
    public FoodInput? TryBuild()
    {
        Error = null;
        if (string.IsNullOrWhiteSpace(Name)) { Error = "Give the food a name."; return null; }
        if (!TryNumber(ProteinText, "Protein", out var protein) ||
            !TryNumber(CarbsText, "Carbs", out var carbs) ||
            !TryNumber(FatText, "Fat", out var fat) ||
            !TryNumber(ServingGramsText, "The serving's weight", out var servingGrams, required: false))
            return null;

        if (servingGrams is not null && servingGrams <= 0) { Error = "The serving's weight must be more than 0."; return null; }
        if (IsPerServing)
        {
            if (servingGrams is not { } sg) { Error = $"Per serving needs the serving's weight in {(IsLiquid ? "ml" : "g")}."; return null; }
            if (FoodRules.CheckServing(sg) is not null) { Error = $"A serving must be between {FoodRules.MinServingGrams:0} and {FoodRules.MaxServingGrams:#,0} g."; return null; }
            if (FoodRules.CheckMacrosPerServing(protein, carbs, fat, sg) is { } servingError) { Error = servingError; return null; }
            protein = FoodRules.To100(protein!.Value, sg);
            carbs = FoodRules.To100(carbs!.Value, sg);
            fat = FoodRules.To100(fat!.Value, sg);
        }
        else if (FoodRules.CheckMacros(protein, carbs, fat) is { } macroError) { Error = macroError; return null; }

        var kcal = Math.Min(FoodRules.KcalFromMacros(protein!.Value, carbs!.Value, fat!.Value), FoodRules.MaxKcalPer100);
        if (IsFromLabel && !string.IsNullOrWhiteSpace(KcalText))
        {
            if (!FoodAmountViewModel.TryParse(KcalText, out var typed) || typed < 0) { Error = "Calories must be a number, e.g. 380."; return null; }
            kcal = Math.Round(IsPerServing ? FoodRules.To100(typed, servingGrams!.Value) : typed, 1);
            if (kcal > FoodRules.MaxKcalPer100) { Error = $"Calories per 100 g must be between 0 and {FoodRules.MaxKcalPer100:0}."; return null; }
        }
        var input = new FoodInput(Name, Brand, IsLiquid, kcal, protein, carbs, fat,
            string.IsNullOrWhiteSpace(ServingName) ? null : ServingName.Trim(), servingGrams, Barcode);
        Error = FoodRules.CheckInput(input.Name, input.Brand, input.Kcal, input.Protein, input.Carbs, input.Fat, input.ServingGrams, input.ServingName);
        return Error is null ? input : null;
    }

    private bool TryNumber(string text, string what, out double? value, bool required = true)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            if (!required) return true;
            Error = $"Enter the {what.ToLowerInvariant()} (0 is fine).";
            return false;
        }
        if (!FoodAmountViewModel.TryParse(text, out var v))
        {
            Error = $"{what} must be a number, e.g. 12.5.";
            return false;
        }
        value = v;
        return true;
    }

    private static string Text(double? v) => v is { } x ? Math.Round(x, 2).ToString("0.##", CultureInfo.InvariantCulture) : "";
}
