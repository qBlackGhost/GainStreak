using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GymApp.Core;
using GymApp.Services;

namespace GymApp.App.ViewModels;

public enum AddFoodPage { Search, Amount, Form, Quick, Barcode, Label, Recipe }

/// <summary>How the add food model is shown: the sheet (desktop, a past day's list), the phones' add page (0.29.0), or the
/// phones' sheet that edits one entry from the Calories tab.</summary>
public enum AddFoodHost { Popup, Page, EntrySheet }

/// <summary>One of Breakfast / Lunch / Dinner / Snacks in the sheet's pill.</summary>
public partial class MealOptionViewModel(Meal meal, AddFoodViewModel owner) : ObservableObject
{
    public Meal Meal { get; } = meal;
    public string Name => MealDefaults.DisplayName(Meal);
    [ObservableProperty] public partial bool IsSelected { get; set; }
    [RelayCommand] private void Pick() => owner.PickMeal(Meal);
}

/// <summary>A food in the search results, Recent or Favourites: tap for the amount, "+" for the last amount used.</summary>
public partial class FoodRowViewModel(FoodInfo info, AddFoodViewModel owner) : ObservableObject
{
    public FoodInfo Info { get; } = info;
    public string Name => Info.Name;

    /// <summary>The brand or where it comes from, then kcal per serving (per 100 g without one).</summary>
    /// <summary>The Frequent list's "Lunch ×14" (0.29.0), before the rest of the line.</summary>
    public string? UsePrefix { get; init; }

    public string Subtitle => (UsePrefix is { } prefix ? prefix + " · " : "") + Detail;

    private string Detail => Info.NeedsEdit
        ? $"{Info.Origin} · check the numbers first"
        : $"{Info.Origin} · " + (Info.HasServing
            ? $"{CalorieGoals.K(Info.Kcal)} kcal · {Info.ServingName}"
            : $"{CalorieGoals.K((int)Math.Round(Info.KcalPer100))} kcal / {(Info.IsLiquid ? "100 ml" : "100 g")}");

    /// <summary>"Open Food Facts" under its foods.</summary>
    public string? Attribution => Info.Attribution;

    public bool IsFavourite => Info.IsFavourite;
    public bool CanQuickAdd => !Info.NeedsEdit;

    /// <summary>Phones' add page (0.29.0): logged from this page, so the "+" shows a tick (another tap adds it again).</summary>
    [ObservableProperty] public partial bool IsLogged { get; set; }

    [RelayCommand] private Task Open() => owner.OpenFoodAsync(Info);
    [RelayCommand] private Task QuickAdd() => owner.QuickLogAsync(Info);
}

/// <summary>One entry of the day: in the sheet's "Logged today" list, and in the Calories tab's meals on phones (0.29.0).
/// Tap to edit it (today only); <paramref name="edit"/> null makes it read-only.</summary>
/// <paramref name="delete"/>: the phones' swipe-left Delete on the Calories tab (0.29.0); null, no swipe.
public partial class LoggedEntryViewModel(FoodEntryInfo entry, Func<FoodEntryInfo, Task>? edit, Func<FoodEntryInfo, Task>? delete = null)
    : ObservableObject
{
    public FoodEntryInfo Entry { get; } = entry;
    public string Name => Entry.Name;
    public string Detail => Entry.IsQuickAdd ? QuickDetail(Entry) : AmountText(Entry);

    /// <summary>"Quick add" with the macros it was typed with; a Quick add without a label is already called that.</summary>
    private static string QuickDetail(FoodEntryInfo e)
    {
        var macros = e.Protein is { } p && e.Carbs is { } c && e.Fat is { } f
            ? $"{FoodAmountViewModel.Format(p)} P · {FoodAmountViewModel.Format(c)} C · {FoodAmountViewModel.Format(f)} F"
            : null;
        return e.Name == "Quick add" ? macros ?? "" : macros is null ? "Quick add" : "Quick add · " + macros;
    }
    public string KcalText => CalorieGoals.K(Entry.Kcal);
    public bool CanEdit { get; } = edit is not null;

    private static string AmountText(FoodEntryInfo e)
    {
        var unit = e.IsLiquid ? "ml" : "g";
        var grams = e.Grams is { } g ? $"{FoodAmountViewModel.Format(g)} {unit}" : "";
        return e.Servings is { } s && e.ServingName is { } name
            ? $"{FoodAmountViewModel.Format(s)} × {name} · {grams}"
            : grams;
    }

    [RelayCommand] private Task Edit() => edit is not null ? edit(Entry) : Task.CompletedTask;

    /// <summary>Swiping the row left reveals Delete (phones, today only). The edit pop-up's Delete stays the way without a gesture.</summary>
    public bool CanSwipe => delete is not null;

    [RelayCommand] private Task Delete() => delete is not null ? delete(Entry) : Task.CompletedTask;
}

/// <summary>One meal of the day's list with its entries and kcal.</summary>
public class LoggedMealViewModel(Meal meal, IReadOnlyList<LoggedEntryViewModel> entries)
{
    public Meal Meal { get; } = meal;
    public string Name => MealDefaults.DisplayName(Meal);
    public IReadOnlyList<LoggedEntryViewModel> Entries { get; } = entries;
    public string KcalText => CalorieGoals.K(Entries.Sum(e => e.Entry.Kcal));
}

/// <summary>
/// The Add food sheet (Phase 26, a popup; a sheet from the bottom on phones). One view model with four pages: the search
/// (user's foods, then Open Food Facts after a pause; Recent and Favourites while the box is
/// empty), the amount, the New food form and the Quick add. Opened for a meal (the time of day decides which one it starts
/// on) or for an existing entry of today to edit. Every change tells the screen under it, which reloads.
/// </summary>
public partial class AddFoodViewModel : ViewModelBase
{
    private readonly FoodService _food;
    private readonly ProfileService _profiles;
    private readonly SessionService _session;
    private readonly CalorieService? _calories;
    private Action _closePopup;
    private readonly IBarcodeScanner _scanner;
    private readonly ILabelTextReader _labelReader;
    private AddFoodPage _labelBackTo = AddFoodPage.Search;
    private string? _labelBarcode;
    private readonly HashSet<string> _loggedNames = new(StringComparer.OrdinalIgnoreCase);

    // "After this" (0.29.0): today's goal and what is eaten; an edited entry's own numbers don't count twice
    private int? _goalKcal, _proteinTarget;
    private int _eatenKcal;
    private double _eatenProtein;
    private (int Kcal, double Protein) _editedEntry;
    private Func<FoodResult, Task> _changed = _ => Task.CompletedTask;
    private CancellationTokenSource? _search;
    private UnitSystem _units = UnitSystem.Metric;
    private int? _entryId;
    private AddFoodPage _backTo = AddFoodPage.Search;
    private DateOnly? _pastDay;

    /// <param name="closePopup">Closes the sheet (the shell's ClosePopup).</param>
    /// <param name="calories">Today's goal, for the amount's "After this" line; none without it.</param>
    public AddFoodViewModel(FoodService food, ProfileService profiles, SessionService session, IBarcodeScanner scanner, Action closePopup,
        CalorieService? calories = null, ILabelTextReader? labelReader = null)
    {
        _labelReader = labelReader ?? new NoLabelTextReader();
        _food = food;
        _profiles = profiles;
        _session = session;
        _calories = calories;
        _closePopup = closePopup;
        _scanner = scanner;
        MealOptions = Enum.GetValues<Meal>().Select(m => new MealOptionViewModel(m, this)).ToList();
        PickMeal(MealDefaults.ForTime(TimeOnly.FromDateTime(AppClock.Now)));
    }

    private int? UserId => _session.CurrentUser?.Id;

    /// <summary>How long the typing has to stop before Open Food Facts is asked (500 ms; tests set it to zero).</summary>
    public TimeSpan OnlineDelay { get; set; } = TimeSpan.FromMilliseconds(500);

    /// <summary>The latest search, for tests to await.</summary>
    public Task SearchTask { get; private set; } = Task.CompletedTask;

    public IReadOnlyList<MealOptionViewModel> MealOptions { get; }
    [ObservableProperty] public partial int SelectedMealIndex { get; set; }
    public Meal SelectedMeal => MealOptions[SelectedMealIndex].Meal;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSearchPage), nameof(IsAmountPage), nameof(IsFormPage), nameof(IsRecipePage), nameof(IsQuickPage), nameof(IsBarcodePage), nameof(IsLabelPage), nameof(Title),
        nameof(ShowMealPill), nameof(CanGoBack), nameof(PageTitle), nameof(ShowPageList), nameof(CanChangeMeal), nameof(ShowMoreRow))]
    public partial AddFoodPage Page { get; set; }

    // ===== Phones (0.29.0): a full add page pushed from a meal's "+", and the entry sheet over the Calories tab =====

    /// <summary>Where it is shown: the sheet (the desktop, a past day), the phones' add page, or the phones' entry sheet.</summary>
    public AddFoodHost Host { get; private set; } = AddFoodHost.Popup;
    public bool IsPage => Host == AddFoodHost.Page;

    /// <summary>"Add to Lunch"; tapping it opens the meal pill to change meal.</summary>
    public string MealTitle => $"Add to {MealDefaults.DisplayName(SelectedMeal)}";
    public string PageTitle => ShowPageList ? MealTitle : Title;

    /// <summary>The page's list stays behind the amount pop-up.</summary>
    public bool ShowPageList => Page is AddFoodPage.Search or AddFoodPage.Amount;
    public bool CanChangeMeal => Page == AddFoodPage.Search;

    [ObservableProperty] public partial bool IsMealPickerOpen { get; set; }

    /// <summary>The search box has the focus (the keyboard is up): the bottom row hides so the results get the room.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowMoreRow))]
    public partial bool IsSearchFocused { get; set; }
    public bool ShowMoreRow => ShowPageList && !IsSearchFocused;

    // ===== The add page's lists (0.29.0, B2): Frequent (for the meal), Recent, Starred =====
    public static readonly string[] SuggestionTabs = ["Frequent", "Recent", "Starred"];
    [ObservableProperty] public partial IReadOnlyList<FoodRowViewModel> Frequent { get; set; } = [];

    /// <summary>0 Frequent (the default), 1 Recent, 2 Starred.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Suggestions), nameof(SuggestionsEmptyText), nameof(HasSuggestions), nameof(IsFrequentTab),
        nameof(IsRecentTab), nameof(IsStarredTab))]
    public partial int SuggestionIndex { get; set; }
    public bool IsFrequentTab => SuggestionIndex == 0;
    public bool IsRecentTab => SuggestionIndex == 1;
    public bool IsStarredTab => SuggestionIndex == 2;

    public IReadOnlyList<FoodRowViewModel> Suggestions => SuggestionIndex switch { 1 => Recents, 2 => Favourites, _ => Frequent };
    public bool HasSuggestions => Suggestions.Count > 0;
    public string SuggestionsEmptyText => SuggestionIndex switch
    {
        1 => "Foods you log appear here.",
        2 => "Star a food to keep it here.",
        _ => "Foods you log often appear here."
    };

    [RelayCommand] private void ShowFrequent() => SuggestionIndex = 0;
    [RelayCommand] private void ShowRecent() => SuggestionIndex = 1;
    [RelayCommand] private void ShowStarred() => SuggestionIndex = 2;

    /// <summary>The amount pop-up's "After this: 1,040 kcal left · protein 61 / 160 g", with a goal.</summary>
    [ObservableProperty] public partial string? AfterThisText { get; set; }

    public bool IsSearchPage => Page == AddFoodPage.Search;
    public bool IsAmountPage => Page == AddFoodPage.Amount;
    public bool IsFormPage => Page == AddFoodPage.Form;
    public bool IsQuickPage => Page == AddFoodPage.Quick;
    public bool IsRecipePage => Page == AddFoodPage.Recipe;
    public bool IsBarcodePage => Page == AddFoodPage.Barcode;
    public bool IsLabelPage => Page == AddFoodPage.Label;
    public bool ShowMealPill => Page != AddFoodPage.Form && Page != AddFoodPage.Recipe && !IsReadOnlyDay;
    public bool CanGoBack => Page != AddFoodPage.Search;

    public string Title => Page switch
    {
        AddFoodPage.Amount => _entryId is null ? "Add food" : "Edit food",
        AddFoodPage.Form => Form?.Title ?? "New food",
        AddFoodPage.Recipe => Recipe?.Title ?? "New recipe",
        AddFoodPage.Quick => _entryId is null ? "Quick add" : "Edit quick add",
        AddFoodPage.Barcode => "Scan barcode",
        AddFoodPage.Label => "Scan label",
        _ => IsReadOnlyDay ? PastDayTitle : "Manage food"
    };

    [ObservableProperty] public partial string? Notice { get; set; }
    [ObservableProperty] public partial string? Error { get; set; }

    // ===== Search =====
    [ObservableProperty] public partial string SearchText { get; set; } = "";
    [ObservableProperty] public partial IReadOnlyList<FoodRowViewModel> Results { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<FoodRowViewModel> Recents { get; set; } = [];
    [ObservableProperty] public partial IReadOnlyList<FoodRowViewModel> Favourites { get; set; } = [];
    [ObservableProperty] public partial bool IsSearchingOnline { get; set; }
    [ObservableProperty] public partial bool IsOffline { get; set; }
    [ObservableProperty] public partial string? OnlineMessage { get; set; }

    public bool ShowSuggestions => string.IsNullOrWhiteSpace(SearchText);
    public bool ShowResults => !ShowSuggestions;
    public bool HasRecents => Recents.Count > 0;
    public bool HasFavourites => Favourites.Count > 0;
    public bool NoResults => ShowResults && Results.Count == 0 && !IsSearchingOnline && OnlineMessage is null;
    public bool ShowOfflineNote => IsOffline && ShowResults;

    // ===== Logged today (Phase 27): the day's food by meal, moved here from the Calories screen =====
    [ObservableProperty] public partial IReadOnlyList<LoggedMealViewModel> LoggedMeals { get; set; } = [];
    [ObservableProperty] public partial string LoggedTotalText { get; set; } = "";
    [ObservableProperty] public partial bool HasLogged { get; set; }
    [ObservableProperty] public partial bool LoggedIsTotalOnly { get; set; }
    [ObservableProperty] public partial bool LoggedIsEmpty { get; set; }
    [ObservableProperty] public partial string LoggedMacroText { get; set; } = "";
    [ObservableProperty] public partial bool HasLoggedMacros { get; set; }

    /// <summary>Bumps when the sheet should scroll to "Logged today" (opened from "N items logged today").</summary>
    [ObservableProperty] public partial int ScrollToLoggedRequest { get; set; }

    /// <summary>A past day's food, read-only: no search, no add, entries can't be opened (Phase 26 decision 3).</summary>
    public bool IsReadOnlyDay => _pastDay is not null;
    public bool ShowSearchTools => !IsReadOnlyDay;
    public string PastDayTitle => _pastDay is { } d ? d.ToString("dddd, d MMMM", CultureInfo.InvariantCulture) : "";
    public string LoggedTitle => IsReadOnlyDay ? "FOOD LOGGED" : "LOGGED TODAY";
    public string LoggedEmptyText => IsReadOnlyDay ? "Nothing was logged this day." : "Nothing logged yet today.";

    // ===== Amount =====
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(EditFoodText))] public partial FoodAmountViewModel? Amount { get; set; }
    public string EditFoodText => Amount?.Food.IsRecipe == true ? "Edit this recipe" : "Edit this food";
    [ObservableProperty] public partial bool IsFavourite { get; set; }
    public bool IsEditingEntry => _entryId is not null;
    public bool CanEditFood => _entryId is null;
    public string LogLabel => Amount?.Kcal is { } k
        ? $"{(_entryId is null ? "Log" : "Save")} {CalorieGoals.K(k)} kcal"
        : (_entryId is null ? "Log" : "Save");

    // ===== New food form =====
    [ObservableProperty] public partial FoodFormViewModel? Form { get; set; }

    /// <summary>The recipe editor (0.29.0), while its page is open.</summary>
    [ObservableProperty] public partial RecipeFormViewModel? Recipe { get; set; }

    // ===== Barcode (Phase 26d) =====

    /// <summary>The camera button shows only where the head can scan (the phones); typing a number works everywhere.</summary>
    public bool CanScan => _scanner.IsSupported;
    public bool CanScanLabel => _labelReader.IsSupported;

    [ObservableProperty] public partial string BarcodeText { get; set; } = "";
    [ObservableProperty] public partial string? BarcodeError { get; set; }
    [ObservableProperty] public partial bool IsLookingUp { get; set; }

    /// <summary>Set when a barcode isn't in Open Food Facts or the user's foods: "We couldn't find this barcode."</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnknownBarcode))]
    public partial string? UnknownBarcode { get; set; }

    public bool HasUnknownBarcode => UnknownBarcode is not null;

    // ===== Quick add =====
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(QuickKcalPreview))] public partial string QuickProteinText { get; set; } = "";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(QuickKcalPreview))] public partial string QuickCarbsText { get; set; } = "";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(QuickKcalPreview))] public partial string QuickFatText { get; set; } = "";

    /// <summary>"= 330 kcal", worked out from the three macros (grams for the whole thing); "= — kcal" until all three are numbers.</summary>
    public string QuickKcalPreview =>
        FoodAmountViewModel.TryParse(QuickProteinText, out var p) && FoodAmountViewModel.TryParse(QuickCarbsText, out var c) && FoodAmountViewModel.TryParse(QuickFatText, out var f)
            ? $"= {CalorieGoals.K(FoodRules.KcalFromMacros(p, c, f))} kcal"
            : "= — kcal";
    [ObservableProperty] public partial string QuickLabel { get; set; } = "";
    [ObservableProperty] public partial string? QuickError { get; set; }

    // ===== Opening =====

    /// <summary>A new entry. <paramref name="meal"/> null: the meal for the time of day.</summary>
    public void Load(Meal? meal, Func<FoodResult, Task> changed, bool scrollToLogged = false)
    {
        _changed = changed;
        _entryId = null;
        _pastDay = null;
        OnPropertyChanged(nameof(IsReadOnlyDay));
        OnPropertyChanged(nameof(ShowSearchTools));
        OnPropertyChanged(nameof(LoggedTitle));
        OnPropertyChanged(nameof(LoggedEmptyText));
        OnPropertyChanged(nameof(ShowMealPill));
        if (scrollToLogged) ScrollToLoggedRequest++;
        PickMeal(meal ?? MealDefaults.ForTime(TimeOnly.FromDateTime(AppClock.Now)));
        Page = AddFoodPage.Search;
        _ = LoadAsync();
    }

    /// <summary>Phones (0.29.0): the full add page for <paramref name="meal"/> (null: the meal for the time of day).
    /// <paramref name="leave"/> goes back from the page.</summary>
    public void LoadPage(Meal? meal, Func<FoodResult, Task> changed, Action leave)
    {
        Host = AddFoodHost.Page;
        _closePopup = leave;
        OnPropertyChanged(nameof(IsPage));
        Load(meal, changed);
    }

    /// <summary>Phones (0.29.0): one of today's entries, tapped on the Calories tab, in a sheet that closes after Save or Delete.</summary>
    public Task LoadEntrySheetAsync(FoodEntryInfo entry, Func<FoodResult, Task> changed)
    {
        Host = AddFoodHost.EntrySheet;
        return LoadEntryAsync(entry, changed);
    }

    /// <summary>A past day's food, read-only (the past-day popup's "See what you ate").</summary>
    public async Task LoadPastDayAsync(DateOnly date)
    {
        _entryId = null;
        _pastDay = date;
        OnPropertyChanged(nameof(IsReadOnlyDay));
        OnPropertyChanged(nameof(ShowSearchTools));
        OnPropertyChanged(nameof(PastDayTitle));
        OnPropertyChanged(nameof(LoggedTitle));
        OnPropertyChanged(nameof(LoggedEmptyText));
        OnPropertyChanged(nameof(ShowMealPill));
        Page = AddFoodPage.Search;
        OnPropertyChanged(nameof(Title));
        await LoadLoggedAsync();
    }

    /// <summary>Edits one of today's entries: a food entry opens at its amount, a Quick add at its calories.</summary>
    public async Task LoadEntryAsync(FoodEntryInfo entry, Func<FoodResult, Task> changed)
    {
        _changed = changed;
        _entryId = entry.Id;
        _editedEntry = (entry.Kcal, entry.Protein ?? 0);
        PickMeal(entry.Meal);
        OnPropertyChanged(nameof(IsEditingEntry));
        OnPropertyChanged(nameof(CanEditFood));
        await LoadUnitsAsync();
        await LoadBudgetAsync();

        if (entry.IsQuickAdd)
        {
            QuickProteinText = MacroText(entry.Protein);
            QuickCarbsText = MacroText(entry.Carbs);
            QuickFatText = MacroText(entry.Fat);
            QuickLabel = entry.Name == "Quick add" ? "" : entry.Name;
            Page = AddFoodPage.Quick;
            return;
        }

        var info = entry.FoodId is { } id && UserId is { } me ? await _food.GetFoodAsync(me, id) : null;
        info ??= FromSnapshot(entry);   // the food is gone: the entry's own numbers, per 100 g
        IsFavourite = info.IsFavourite;
        Amount = new FoodAmountViewModel(info, _units, entry.Servings, entry.Grams);
        WatchAmount();
        Page = AddFoodPage.Amount;
    }

    private static FoodInfo FromSnapshot(FoodEntryInfo e)
    {
        var grams = e.Grams is > 0 ? e.Grams.Value : 100;
        double Per100(double v) => Math.Round(v * 100 / grams, 2);
        return new FoodInfo(null, FoodSource.Mine, null, e.Name, e.Brand, e.IsLiquid, Math.Round(e.Kcal * 100.0 / grams, 1),
            e.Protein is { } p ? Per100(p) : null, e.Carbs is { } c ? Per100(c) : null, e.Fat is { } f ? Per100(f) : null,
            null, null);
    }

    private static string MacroText(double? v) => v is { } x ? FoodAmountViewModel.Format(x) : "";

    private async Task LoadAsync()
    {
        await LoadUnitsAsync();
        await LoadSuggestionsAsync();
        await LoadLoggedAsync();
        await LoadBudgetAsync();
    }

    /// <summary>Today's goal and what is eaten so far, for "After this" (only with the calorie service and a goal).</summary>
    private async Task LoadBudgetAsync()
    {
        if (_calories is null || UserId is not { } me) return;
        try
        {
            if (await _calories.GetAsync(me) is not { } o) return;
            _goalKcal = o.Today?.Goal ?? o.Goal.Goal;
            _proteinTarget = o.Goal.MacroTargets().Protein;
            _eatenKcal = o.Today?.Consumed ?? 0;
            _eatenProtein = (await _food.GetDayMacrosAsync(me, AppClock.Today)).Protein;
        }
        catch (Exception) { _goalKcal = null; }
        UpdateAfterThis();
    }

    private void UpdateAfterThis()
    {
        if (Amount is not { } a) { AfterThisText = null; return; }
        var editing = _entryId is not null ? _editedEntry : (0, 0);
        var protein = a.IsValid && a.Grams is { } g && a.Food.ProteinPer100 is { } p ? FoodRules.Scale(p, g) : 0;
        AfterThisText = AfterThisLine(_goalKcal, _eatenKcal - editing.Kcal, a.Kcal ?? 0, _proteinTarget, _eatenProtein - editing.Protein, protein);
    }

    /// <summary>"After this: 1,040 kcal left · protein 61 / 160 g" (or "120 kcal over"); the protein part only with a protein
    /// target; null without a calorie goal.</summary>
    public static string? AfterThisLine(int? goalKcal, int eatenKcal, int addKcal, int? proteinTarget, double eatenProtein, double addProtein)
    {
        if (goalKcal is not { } goal) return null;
        var left = goal - Math.Max(0, eatenKcal) - addKcal;
        var kcal = left >= 0 ? $"{CalorieGoals.K(left)} kcal left" : $"{CalorieGoals.K(-left)} kcal over";
        var protein = proteinTarget is > 0 and var t
            ? $" · protein {Math.Round(Math.Max(0, eatenProtein) + addProtein, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture)} / {t} g"
            : "";
        return $"After this: {kcal}{protein}";
    }

    /// <summary>The day's entries by meal (only the meals that have some), the total and the macros.</summary>
    private async Task LoadLoggedAsync()
    {
        if (UserId is not { } me) return;
        try
        {
            var date = _pastDay ?? AppClock.Today;
            var day = await _food.GetDayAsync(me, date);
            var editable = !IsReadOnlyDay;
            LoggedIsTotalOnly = day.TotalOnly;
            LoggedIsEmpty = !day.TotalOnly && day.Entries.Count == 0;
            LoggedTotalText = $"{CalorieGoals.K(day.Kcal)} kcal";
            HasLogged = day.TotalOnly || day.Entries.Count > 0;
            HasLoggedMacros = day.Entries.Count > 0;
            LoggedMacroText = HasLoggedMacros
                ? $"Protein {Grams(day.Protein)} · Carbs {Grams(day.Carbs)} · Fat {Grams(day.Fat)}"
                : "";
            LoggedMeals = day.TotalOnly
                ? []
                : Enum.GetValues<Meal>()
                    .Select(m => new LoggedMealViewModel(m, day.In(m).Select(e => new LoggedEntryViewModel(e, editable ? EditEntryAsync : null)).ToList()))
                    .Where(g => g.Entries.Count > 0)
                    .ToList();
        }
        catch (Exception) { Error = "Could not load the food list."; }
    }

    private static string Grams(double g) => g.ToString("0.#", CultureInfo.InvariantCulture) + " g";

    /// <summary>Opens one of today's entries from the list: its amount page, with Save and Remove from today.</summary>
    internal Task EditEntryAsync(FoodEntryInfo entry) => LoadEntryAsync(entry, _changed);

    private async Task LoadUnitsAsync()
    {
        try
        {
            if (UserId is { } me && await _profiles.GetAsync(me) is { } s) _units = s.Profile.Units;
        }
        catch (Exception) { /* metric */ }
    }

    private async Task LoadSuggestionsAsync()
    {
        _suggestionsLoaded = true;
        if (UserId is not { } me) return;
        try
        {
            Recents = (await _food.RecentsAsync(me)).Select(f => Row(f)).ToList();
            Favourites = (await _food.FavouritesAsync(me)).Select(f => Row(f)).ToList();
        }
        catch (Exception) { Error = "Could not load your recent foods."; }
        if (IsPage)
        {
            try
            {
                Frequent = (await _food.FrequentAsync(me, SelectedMeal))
                    .Select(f => Row(f.Food, $"{(f.Meal is { } m ? MealDefaults.DisplayName(m) : "All meals")} ×{f.Count}")).ToList();
            }
            catch (Exception) { Error = "Could not load your frequent foods."; }
        }
        OnPropertyChanged(nameof(HasRecents));
        OnPropertyChanged(nameof(HasFavourites));
        OnPropertyChanged(nameof(Suggestions));
        OnPropertyChanged(nameof(HasSuggestions));
    }

    public void PickMeal(Meal meal)
    {
        for (var i = 0; i < MealOptions.Count; i++) MealOptions[i].IsSelected = MealOptions[i].Meal == meal;
        SelectedMealIndex = MealOptions.ToList().FindIndex(o => o.Meal == meal);
        OnPropertyChanged(nameof(SelectedMeal));
        OnPropertyChanged(nameof(MealTitle));
        OnPropertyChanged(nameof(PageTitle));
        IsMealPickerOpen = false;
        if (IsPage && _suggestionsLoaded && SearchText.Trim().Length == 0) _ = LoadSuggestionsAsync();   // Frequent is per meal
    }

    private bool _suggestionsLoaded;

    /// <summary>The add page's title: opens (or closes) the meal pill under it.</summary>
    [RelayCommand]
    private void ToggleMealPicker() => IsMealPickerOpen = !IsMealPickerOpen && CanChangeMeal;

    /// <summary>A row for a food; one logged from the add page keeps its tick when the lists reload.</summary>
    private FoodRowViewModel Row(FoodInfo f, string? usePrefix = null) =>
        new(f, this) { IsLogged = _loggedNames.Contains(f.Name), UsePrefix = usePrefix };

    private void MarkLogged(string name)
    {
        _loggedNames.Add(name);
        foreach (var row in Results.Concat(Recents).Concat(Favourites).Concat(Frequent))
            if (string.Equals(row.Name, name, StringComparison.OrdinalIgnoreCase)) row.IsLogged = true;
    }

    /// <summary>"Added Chicken breast · 330 kcal", plus the points it earned.</summary>
    private static string AddedText(string name, int kcal, FoodResult r)
    {
        var points = r.Points?.Added.Sum(a => a.Amount) ?? 0;
        return $"Added {name} · {CalorieGoals.K(kcal)} kcal" + (points > 0 ? $" · +{points} pts" : "");
    }

    /// <summary>The add page's back chevron (and the phones' back button): closes the meal pill, then the amount or a
    /// sub-page, then leaves the page. False when there was nothing open on the page.</summary>
    public bool StepBack()
    {
        if (IsMealPickerOpen) { IsMealPickerOpen = false; return true; }
        if (Page == AddFoodPage.Search) return false;
        if (Page == AddFoodPage.Recipe && Recipe is { IsNutrition: true } nutrition) { nutrition.BackToEditCommand.Execute(null); return true; }
        if (Page == AddFoodPage.Recipe && Recipe is { IsPicking: true } picking) { picking.CancelPickCommand.Execute(null); return true; }
        Back();
        return true;
    }

    [RelayCommand]
    private void PageBack()
    {
        if (!StepBack()) _closePopup();
    }

    // ===== Search =====

    partial void OnSearchTextChanged(string value)
    {
        OnPropertyChanged(nameof(ShowSuggestions));
        OnPropertyChanged(nameof(ShowResults));
        SearchTask = RunSearchAsync(value);
    }

    partial void OnFrequentChanged(IReadOnlyList<FoodRowViewModel> value) => NotifySuggestions();
    partial void OnRecentsChanged(IReadOnlyList<FoodRowViewModel> value) => NotifySuggestions();
    partial void OnFavouritesChanged(IReadOnlyList<FoodRowViewModel> value) => NotifySuggestions();

    private void NotifySuggestions()
    {
        OnPropertyChanged(nameof(Suggestions));
        OnPropertyChanged(nameof(HasSuggestions));
    }

    partial void OnResultsChanged(IReadOnlyList<FoodRowViewModel> value) => OnPropertyChanged(nameof(NoResults));
    partial void OnIsSearchingOnlineChanged(bool value) => OnPropertyChanged(nameof(NoResults));
    partial void OnOnlineMessageChanged(string? value) => OnPropertyChanged(nameof(NoResults));
    partial void OnIsOfflineChanged(bool value) => OnPropertyChanged(nameof(ShowOfflineNote));

    private async Task RunSearchAsync(string raw)
    {
        _search?.Cancel();
        var cts = _search = new CancellationTokenSource();
        var ct = cts.Token;
        var text = (raw ?? "").Trim();
        IsOffline = false;
        OnlineMessage = null;
        IsSearchingOnline = false;
        Error = null;

        if (UserId is not { } me) return;
        try
        {
            if (text.Length == 0)
            {
                Results = [];
                await LoadSuggestionsAsync();
                return;
            }

            // A typed barcode looks that product up (the scanner comes in 26d)
            if (OpenFoodFactsClient.IsBarcode(text))
            {
                IsSearchingOnline = true;
                var r = await _food.LookupBarcodeAsync(me, text, Language(), ct);
                if (ct.IsCancellationRequested) return;
                Results = r.Food is { } f ? [Row(f)] : [];
                OnlineMessage = r.Status switch
                {
                    LookupStatus.NotFound => "We couldn't find this barcode.",
                    LookupStatus.Offline => "Offline: can't look up barcodes right now.",
                    LookupStatus.Failed => r.Error ?? "Open Food Facts could not answer right now.",
                    _ => null
                };
                IsOffline = r.Status == LookupStatus.Offline;
                return;
            }

            var local = await _food.SearchLocalAsync(me, text);
            if (ct.IsCancellationRequested) return;
            var rows = local.Select(f => Row(f)).ToList();
            Results = rows;
            if (text.Length < OpenFoodFactsClient.MinSearchLength) return;

            await Task.Delay(OnlineDelay, ct);
            IsSearchingOnline = true;
            var online = await _food.SearchOnlineAsync(me, text, Language(), ct);
            if (ct.IsCancellationRequested) return;

            var seen = new HashSet<(FoodSource, string?)>(local.Select(f => (f.Source, f.SourceKey)));
            var merged = new List<FoodRowViewModel>(rows);
            foreach (var f in online.Foods)
                if (f.SourceKey is null || seen.Add((f.Source, f.SourceKey))) merged.Add(Row(f));
            Results = merged;
            IsOffline = online.Offline;
            OnlineMessage = online.Success ? null : online.Offline ? null : online.Error;
        }
        catch (OperationCanceledException) { /* typed on */ }
        catch (Exception)
        {
            if (!ct.IsCancellationRequested) Error = "Could not search your foods.";
        }
        finally
        {
            if (ReferenceEquals(_search, cts)) IsSearchingOnline = false;
        }
    }

    private static string? Language() => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName is { Length: 2 } l ? l : null;

    // ===== Choosing and logging =====

    internal async Task OpenFoodAsync(FoodInfo info)
    {
        Error = null;
        Notice = null;
        if (info.NeedsEdit)
        {
            OpenForm(new FoodFormViewModel(info, "Check this food", info.Problem));
            return;
        }
        IsFavourite = info.IsFavourite;
        Amount = new FoodAmountViewModel(info, _units);
        WatchAmount();
        _backTo = AddFoodPage.Search;
        Page = AddFoodPage.Amount;
        await Task.CompletedTask;
    }

    private void WatchAmount()
    {
        if (Amount is null) return;
        Amount.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(FoodAmountViewModel.KcalText) or nameof(FoodAmountViewModel.Kcal))
            {
                OnPropertyChanged(nameof(LogLabel));
                UpdateAfterThis();
            }
        };
        OnPropertyChanged(nameof(LogLabel));
        OnPropertyChanged(nameof(IsEditingEntry));
        OnPropertyChanged(nameof(CanEditFood));
        UpdateAfterThis();
    }

    /// <summary>The "+" on a row: logs the amount last used for that food, in the meal the sheet is on, and stays open.</summary>
    internal async Task QuickLogAsync(FoodInfo info)
    {
        if (UserId is not { } me) return;
        // One tap, one entry: a second "+" while the first is saving, or a repeat of the same food within a second (a
        // tap delivered twice), is dropped
        var now = AppClock.Now;
        if (_saving || (_lastQuick is { } last && last.Name == info.Name && now - last.At < TimeSpan.FromSeconds(1))) return;
        _lastQuick = (info.Name, now);
        _saving = true;
        try { await QuickLogCoreAsync(me, info); }
        finally { _saving = false; }
    }

    private bool _saving;
    private (string Name, DateTime At)? _lastQuick;

    private async Task QuickLogCoreAsync(int me, FoodInfo info)
    {
        Error = null;
        Notice = null;
        try
        {
            var r = await _food.QuickLogAsync(me, info, SelectedMeal);
            if (!r.Success) { Error = r.Error; return; }
            Notice = IsPage ? AddedText(info.Name, r.Entry?.Kcal ?? 0, r) : $"Added {info.Name} · {CalorieGoals.K(r.Entry?.Kcal ?? 0)} kcal";
            if (IsPage) _loggedNames.Add(info.Name);
            await _changed(r);
            if (SearchText.Trim().Length == 0) await LoadSuggestionsAsync();
            if (IsPage) MarkLogged(info.Name);
            await LoadLoggedAsync();
            if (IsPage) await LoadBudgetAsync();
        }
        catch (Exception) { Error = "Could not save your food."; }
    }

    [RelayCommand]
    private async Task LogAmountAsync()
    {
        try
        {
            if (UserId is not { } me || Amount is null) return;
            Error = null;
            if (Amount.ToAmount() is not { } a) { Error = Amount.Error ?? "Enter an amount first."; return; }

            var r = _entryId is { } id
                ? await _food.EditEntryAsync(me, id, SelectedMeal, a.Amount, a.Unit)
                : await _food.LogAsync(me, Amount.Food, SelectedMeal, a.Amount, a.Unit);
            if (!r.Success) { Error = r.Error; return; }
            await _changed(r);
            if (Host == AddFoodHost.EntrySheet) _closePopup();
            else if (_entryId is not null) await BackToListAsync(r.Entry is { } e ? $"Saved {e.Name} · {CalorieGoals.K(e.Kcal)} kcal" : null);
            else if (IsPage) await BackToPageAsync(Amount.Food.Name, r);
            else _closePopup();
        }
        catch (Exception) { Error = "Could not save your food."; }
    }

    /// <summary>The add page after a log (0.29.0): the pop-up closes, the page stays with "Added …" and the row's tick.</summary>
    private async Task BackToPageAsync(string name, FoodResult r)
    {
        Amount = null;
        Form = null;
        AfterThisText = null;
        Page = AddFoodPage.Search;
        Notice = AddedText(r.Entry?.Name ?? name, r.Entry?.Kcal ?? 0, r);
        _loggedNames.Add(name);
        if (SearchText.Trim().Length == 0) await LoadSuggestionsAsync();
        MarkLogged(name);
        await LoadLoggedAsync();
        await LoadBudgetAsync();
    }

    /// <summary>After editing or removing an entry from the list: back to the search page with the list reloaded.</summary>
    private async Task BackToListAsync(string? notice)
    {
        _entryId = null;
        Amount = null;
        OnPropertyChanged(nameof(IsEditingEntry));
        OnPropertyChanged(nameof(CanEditFood));
        Page = AddFoodPage.Search;
        Notice = notice;
        await LoadLoggedAsync();
    }

    [RelayCommand]
    private async Task DeleteEntryAsync()
    {
        try
        {
            if (UserId is not { } me || _entryId is not { } id) return;
            var r = await _food.DeleteEntryAsync(me, id);
            if (!r.Success) { Error = r.Error; return; }
            await _changed(r);
            if (Host == AddFoodHost.EntrySheet) _closePopup();
            else await BackToListAsync("Removed from today");
        }
        catch (Exception) { Error = "Could not delete that."; }
    }

    [RelayCommand]
    private async Task ToggleFavouriteAsync()
    {
        try
        {
            if (UserId is not { } me || Amount is null) return;
            var r = await _food.SetFavouriteAsync(me, Amount.Food, !IsFavourite);
            if (!r.Success) { Error = r.Error; return; }
            IsFavourite = r.Food!.IsFavourite;
            // Later saves must point to the saved row (the star was the first save)
            Amount = new FoodAmountViewModel(r.Food, _units, Amount.ToAmount() is { Unit: AmountUnit.Servings } s ? s.Amount : null,
                Amount.Grams);
            WatchAmount();
        }
        catch (Exception) { Error = "Could not save that."; }
    }

    // ===== Form =====

    [RelayCommand]
    private void NewFood()
    {
        Error = null;
        Notice = null;
        var typed = SearchText.Trim();
        var barcode = OpenFoodFactsClient.IsBarcode(typed) ? typed : null;   // "Add it as my food" under the typed barcode
        var form = new FoodFormViewModel(null, "New food") { Barcode = barcode };
        if (barcode is null && typed.Length > 0) form.Name = typed;
        OpenForm(form);
    }

    [RelayCommand]
    private void EditFood()
    {
        if (Amount is null) return;
        if (Amount.Food.IsRecipe) { OpenRecipe(Amount.Food); return; }
        OpenForm(new FoodFormViewModel(Amount.Food, Amount.Food.Source == FoodSource.Mine ? "Edit food" : "Edit as your own food"));
    }

    private void OpenForm(FoodFormViewModel form)
    {
        _backTo = Page == AddFoodPage.Amount ? AddFoodPage.Search : Page;   // back from "Edit this food" must not land on the pop-up again
        Form = form;
        Page = AddFoodPage.Form;
    }

    [RelayCommand]
    private async Task SaveFormAsync()
    {
        try
        {
            if (UserId is not { } me || Form is null) return;
            if (Form.TryBuild() is not { } input) return;

            var r = Form.Original is { } original
                ? await _food.SaveTypedFoodEditAsync(me, original, input)
                : await _food.CreateTypedFoodAsync(me, input);
            if (!r.Success) { Form.Error = r.Error; return; }

            Form = null;
            await OpenFoodAsync(r.Food!);
        }
        catch (Exception) { if (Form is not null) Form.Error = "Could not save that food."; }
    }

    // ===== Recipe (0.29.0) =====

    [RelayCommand]
    private void NewRecipe()
    {
        Notice = null;
        OpenRecipe(null);
        if (SearchText.Trim() is { Length: > 0 } typed && !OpenFoodFactsClient.IsBarcode(typed)) Recipe!.Name = typed;
    }

    private void OpenRecipe(FoodInfo? from)
    {
        Error = null;
        Recipe = new RecipeFormViewModel(async (text, ct) =>
        {
            var me = UserId ?? throw new InvalidOperationException();
            return (await _food.SearchAsync(me, text, Language(), ct)).Foods;
        }, from);
        _backTo = Page == AddFoodPage.Amount ? AddFoodPage.Search : Page;   // back from "Edit this recipe" must not land on the pop-up again
        Page = AddFoodPage.Recipe;
    }

    [RelayCommand]
    private void PickIngredient(FoodInfo food) => Recipe?.AddIngredient(food);

    [RelayCommand]
    private async Task SaveRecipeAsync()
    {
        try
        {
            if (UserId is not { } me || Recipe?.TryBuild() is not var (name, servingName, data)) return;
            var r = await _food.SaveRecipeAsync(me, Recipe.Original, name, servingName, data);
            if (!r.Success) { Recipe.Error = r.Error; return; }
            Recipe = null;
            await OpenFoodAsync(r.Food!);
        }
        catch (Exception) { if (Recipe is not null) Recipe.Error = "Could not save that recipe."; }
    }

    [RelayCommand]
    private async Task DeleteRecipeAsync()
    {
        try
        {
            if (UserId is not { } me || Recipe?.Original?.FoodId is not { } id) return;
            var r = await _food.DeleteFoodAsync(me, id);
            if (!r.Success) { Recipe.Error = r.Error; return; }
            Recipe = null;
            Page = AddFoodPage.Search;
            Notice = "Recipe deleted. Days you logged it on keep their numbers.";
            await LoadSuggestionsAsync();
        }
        catch (Exception) { if (Recipe is not null) Recipe.Error = "Could not delete that recipe."; }
    }

    // ===== Quick add =====

    [RelayCommand]
    private void ShowQuick()
    {
        Error = null;
        Notice = null;
        QuickError = null;
        QuickProteinText = QuickCarbsText = QuickFatText = "";
        QuickLabel = "";
        _backTo = Page;
        Page = AddFoodPage.Quick;
    }

    [RelayCommand]
    private async Task SaveQuickAsync()
    {
        try
        {
            if (UserId is not { } me) return;
            QuickError = null;
            if (!TryQuick(QuickProteinText, "protein", out var protein) || !TryQuick(QuickCarbsText, "carbs", out var carbs) ||
                !TryQuick(QuickFatText, "fat", out var fat)) return;
            var r = _entryId is { } id
                ? await _food.EditQuickAddMacrosAsync(me, id, SelectedMeal, protein, carbs, fat, QuickLabel)
                : await _food.QuickAddMacrosAsync(me, protein, carbs, fat, QuickLabel, SelectedMeal);
            if (!r.Success) { QuickError = r.Error; return; }
            await _changed(r);
            if (Host == AddFoodHost.EntrySheet) _closePopup();
            else if (_entryId is not null) await BackToListAsync("Saved");
            else if (IsPage) await BackToPageAsync(r.Entry?.Name ?? "Quick add", r);
            else _closePopup();
        }
        catch (Exception) { QuickError = "Could not save your calories."; }
    }

    private bool TryQuick(string text, string what, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) { QuickError = $"Enter the {what} (0 is fine)."; return false; }
        if (!FoodAmountViewModel.TryParse(text, out value)) { QuickError = $"The {what} must be a number, e.g. 12.5."; return false; }
        return true;
    }


    // ===== Scan label (0.29.0) =====

    /// <summary>Why the last scan gave nothing ("No nutrition table found. …", or the camera is off); null otherwise.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasLabelProblem))] public partial string? LabelProblem { get; set; }
    public bool HasLabelProblem => !string.IsNullOrEmpty(LabelProblem);
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanPickLabelPhoto))] public partial bool IsReadingLabel { get; set; }
    public bool CanPickLabelPhoto => !IsReadingLabel;

    public const string NoTableText = "No nutrition table found. Try again with the table filling the frame, flat and without glare.";

    /// <summary>"Scan label": the photo choice. Opened from the barcode page's "We couldn't find this barcode", it keeps that barcode
    /// for the new food.</summary>
    [RelayCommand]
    private void ShowScanLabel()
    {
        Error = null;
        Notice = null;
        LabelProblem = null;
        _labelBarcode = Page == AddFoodPage.Barcode ? UnknownBarcode : null;
        _labelBackTo = Page == AddFoodPage.Label ? AddFoodPage.Search : Page;
        Page = AddFoodPage.Label;
    }

    [RelayCommand] private Task LabelFromCameraAsync() => ReadLabelAsync(LabelPhotoSource.Camera);
    [RelayCommand] private Task LabelFromPhotosAsync() => ReadLabelAsync(LabelPhotoSource.Photos);

    private async Task ReadLabelAsync(LabelPhotoSource source)
    {
        if (IsReadingLabel) return;
        try
        {
            LabelProblem = null;
            IsReadingLabel = true;
            var text = await _labelReader.ReadAsync(source);
            if (text is null)
            {
                LabelProblem = _labelReader.Problem;   // a cancel says nothing
                return;
            }
            var scan = NutritionLabelParser.Parse(text);
            if (!scan.FoundAnything) { LabelProblem = NoTableText; return; }
            LabelProblem = null;
            OpenForm(FoodFormViewModel.FromLabel(scan, _labelBarcode));
        }
        catch (Exception) { LabelProblem = "Could not read that photo. Try again, or enter it by hand."; }
        finally { IsReadingLabel = false; }
    }

    /// <summary>"Enter it by hand" after a scan that found nothing: the New food form, with the barcode if there was one.</summary>
    [RelayCommand]
    private void EnterLabelByHand()
    {
        LabelProblem = null;
        OpenForm(new FoodFormViewModel(null, "New food") { Barcode = _labelBarcode });
    }

    /// <summary>"Save without logging" on a scanned food: it joins the user's foods (search, Recent) and the page returns to the search.</summary>
    [RelayCommand]
    private async Task SaveFormOnlyAsync()
    {
        try
        {
            if (UserId is not { } me || Form is null) return;
            if (Form.TryBuild() is not { } input) return;
            var r = Form.Original is { } original
                ? await _food.SaveTypedFoodEditAsync(me, original, input)
                : await _food.CreateTypedFoodAsync(me, input);
            if (!r.Success) { Form.Error = r.Error; return; }

            Form = null;
            ResetBarcode();
            SearchText = "";
            Page = AddFoodPage.Search;
            Notice = $"Saved {r.Food!.Name} to your foods.";
            if (IsPage) await LoadSuggestionsAsync();
        }
        catch (Exception) { if (Form is not null) Form.Error = "Could not save that food."; }
    }

    // ===== Barcode =====

    /// <summary>The camera button: scans, then looks the code up. Without a scanner it opens the page to type the number.</summary>
    [RelayCommand]
    private async Task ScanAsync()
    {
        try
        {
            Error = null;
            Notice = null;
            if (!_scanner.IsSupported) { ShowBarcode(); return; }

            var code = await _scanner.ScanAsync();
            if (code is null)
            {
                // Cancelled: stay where we were. "Type barcode": the number box. Refused: say why, with that box
                if (_scanner.TypeRequested) ShowBarcode();
                else if (_scanner.Problem is { } problem)
                {
                    ResetBarcode();
                    BarcodeError = problem;
                    Page = AddFoodPage.Barcode;
                }
                return;
            }
            BarcodeText = code.Trim();
            await LookUpCodeAsync(BarcodeText);
        }
        catch (Exception) { Error = "Could not scan that."; }
    }

    /// <summary>The barcode page with its number box: from the scanner's "Type barcode" (phones) or the desktop's link.</summary>
    [RelayCommand]
    private void ShowBarcode()
    {
        Error = null;
        Notice = null;
        ResetBarcode();
        if (Page != AddFoodPage.Barcode) BarcodeText = "";   // A fresh visit starts empty; a failed lookup keeps its number
        _backTo = Page == AddFoodPage.Barcode ? AddFoodPage.Search : Page;
        Page = AddFoodPage.Barcode;
    }

    private void ResetBarcode()
    {
        BarcodeError = null;
        UnknownBarcode = null;
        IsLookingUp = false;
    }

    [RelayCommand]
    private async Task LookUpNumberAsync()
    {
        try
        {
            var text = BarcodeText.Trim();
            if (!OpenFoodFactsClient.IsBarcode(text))
            {
                UnknownBarcode = null;
                BarcodeError = "Enter the 8 to 14 digits printed under the barcode.";
                return;
            }
            await LookUpCodeAsync(text);
        }
        catch (Exception) { BarcodeError = "Could not look that up."; }
    }

    /// <summary>The user's own food with that barcode first, then Open Food Facts. A product opens at its amount (or its
    /// form, when its numbers look wrong); anything else stays on the barcode page and says why.</summary>
    private async Task LookUpCodeAsync(string code)
    {
        if (UserId is not { } me) return;
        ResetBarcode();
        if (!OpenFoodFactsClient.IsBarcode(code))
        {
            BarcodeError = "That doesn't look like a food barcode.";
            Page = AddFoodPage.Barcode;
            return;
        }

        IsLookingUp = true;
        Page = AddFoodPage.Barcode;
        BarcodeText = code;
        try
        {
            var r = await _food.LookupBarcodeAsync(me, code, Language());
            switch (r.Status)
            {
                case LookupStatus.Found when r.Food is { } food:
                    IsLookingUp = false;
                    await OpenFoodAsync(food);   // Back from its amount returns to the search
                    break;
                case LookupStatus.NotFound:
                    UnknownBarcode = code;
                    break;
                case LookupStatus.Offline:
                    BarcodeError = "Offline: can't look up barcodes right now. Check your connection and try again, or add the food yourself.";
                    break;
                default:
                    BarcodeError = r.Error ?? "Open Food Facts could not answer right now. Try again in a minute.";
                    break;
            }
        }
        finally { IsLookingUp = false; }
    }

    /// <summary>After "We couldn't find this barcode": a food of your own that the next scan finds.</summary>
    [RelayCommand]
    private void AddAsMyFood()
    {
        if (UnknownBarcode is not { } code) return;
        OpenForm(new FoodFormViewModel(null, "New food") { Barcode = code });
    }

    /// <summary>After "We couldn't find this barcode": back to the search box.</summary>
    [RelayCommand]
    private void SearchByName()
    {
        ResetBarcode();
        BarcodeText = "";
        SearchText = "";
        Page = AddFoodPage.Search;
    }

    // ===== Navigation =====

    [RelayCommand]
    private void Back()
    {
        Error = null;
        Form = null;
        Recipe = null;
        if (Page == AddFoodPage.Label)
        {
            LabelProblem = null;
            Page = _labelBackTo;
            return;
        }
        if (_entryId is not null)
        {
            _entryId = null;
            Amount = null;
            OnPropertyChanged(nameof(IsEditingEntry));
            OnPropertyChanged(nameof(CanEditFood));
            Page = AddFoodPage.Search;
            return;
        }
        Page = _backTo == AddFoodPage.Form || _backTo == AddFoodPage.Quick ? AddFoodPage.Search : _backTo;
        if (Page == AddFoodPage.Search) ResetBarcode();
    }

    [RelayCommand]
    private void Close() => _closePopup();
}
