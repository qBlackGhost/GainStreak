using GymApp.Core;
using GymApp.Data.Models;
using GymApp.Services;

namespace GymApp.Tests;

/// <summary>0.29.0: search covers the user's own foods (saved from Open Food Facts, a barcode, typed in, or an older catalogue
/// copy); the bundled USDA catalogue is gone.</summary>
public class FoodSearchTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly int _alice;
    private readonly int _bob;

    public FoodSearchTests()
    {
        _alice = _db.AddUser("alice");
        _bob = _db.AddUser("bob");
    }

    public void Dispose() => _db.Dispose();

    private FoodService Svc()
    {
        var points = new PointsService(_db);
        return new FoodService(_db, new OpenFoodFactsClient(FakeHttpHandler.Json("{\"hits\":[]}"), TimeSpan.Zero, TimeSpan.Zero),
            new CalorieService(_db, points), points);
    }

    private void Add(int user, string name, FoodSource source = FoodSource.Mine, bool favourite = false, int uses = 0, bool hidden = false)
    {
        using var db = _db.CreateDbContext();
        db.Foods.Add(new Food { UserId = user, Source = source, Name = name, KcalPer100 = 100, IsFavourite = favourite, UseCount = uses, IsHidden = hidden });
        db.SaveChanges();
    }

    [Fact] public async Task NothingSaved_FindsOnlyTheGenericRomanianList_NoUsda()
    {
        var found = await Svc().SearchLocalAsync(_alice, "chicken");
        Assert.NotEmpty(found);
        Assert.All(found, f => Assert.Equal(FoodSource.Generic, f.Source));
        Assert.Contains("Piept de pui", (await Svc().SearchLocalAsync(_alice, "piept de pui")).First().Name);
        Assert.Empty(await Svc().SearchLocalAsync(_alice, "zzzxq"));
    }

    [Fact] public async Task GenericFoods_AfterTheUsersOwn_AndNotListedTwiceOnceSaved()
    {
        Add(_alice, "Banana bread");
        var first = (await Svc().SearchLocalAsync(_alice, "banana")).ToList();
        Assert.Equal("Banana bread", first[0].Name);
        Assert.Equal("Banană", first[1].Name);
        Assert.Equal(FoodSource.Generic, first[1].Source);

        // Logging copies it to the user's table; the saved copy is listed instead of the bundled one.
        var food = first[1];
        var logged = await Svc().LogAsync(_alice, food, Meal.Snacks, 1, AmountUnit.Servings, new DateOnly(2026, 12, 19));
        Assert.True(logged.Success, logged.Error);
        var after = (await Svc().SearchLocalAsync(_alice, "banana")).ToList();
        Assert.NotNull(Assert.Single(after, f => f.Name == "Banană").FoodId);
    }

    [Fact] public async Task OnlyTheUsersOwnFoods_FavouritesFirst_ThenMostUsed()
    {
        Add(_alice, "Chicken wrap", uses: 1);
        Add(_alice, "Chicken soup", uses: 9);
        Add(_alice, "Chicken pie", favourite: true);
        Add(_alice, "Chicken curry", hidden: true);
        Add(_bob, "Chicken kebab");
        var names = (await Svc().SearchLocalAsync(_alice, "chicken")).Where(f => f.Source != FoodSource.Generic).Select(f => f.Name).ToList();
        Assert.Equal(["Chicken pie", "Chicken soup", "Chicken wrap"], names);
    }

    [Fact] public async Task AnOlderCatalogueCopy_StaysSearchable()
    {
        Add(_alice, "Rice, white, cooked", FoodSource.Usda);
        var found = (await Svc().SearchLocalAsync(_alice, "rice")).Where(f => f.Source != FoodSource.Generic);
        Assert.Equal(FoodSource.Usda, Assert.Single(found).Source);
    }

    [Fact] public async Task AnOldCatalogueFoodLoggedOnce_ComesAfterTheGenericList_ButAKeptOneStaysFirst()
    {
        Add(_alice, "Bananas, raw", FoodSource.Usda, uses: 1);
        var once = (await Svc().SearchLocalAsync(_alice, "banana")).ToList();
        Assert.Equal("Banană", once[0].Name);
        Assert.Equal("Bananas, raw", once[^1].Name);   // still found, just not first

        Add(_alice, "Apples, raw", FoodSource.Usda, uses: 3);
        Add(_alice, "Pears, raw", FoodSource.Usda, favourite: true, uses: 1);
        Assert.Equal("Apples, raw", (await Svc().SearchLocalAsync(_alice, "apples")).First().Name);
        Assert.Equal("Pears, raw", (await Svc().SearchLocalAsync(_alice, "pears")).First().Name);
    }

    [Fact] public async Task BlankText_FindsNothing() => Assert.Empty(await Svc().SearchLocalAsync(_alice, "  "));
}
