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

    [Fact] public async Task NothingSaved_FindsNothing_NoCatalogue()
    {
        Assert.Empty(await Svc().SearchLocalAsync(_alice, "chicken"));
        Assert.Empty(await Svc().SearchLocalAsync(_alice, "piept de pui"));
    }

    [Fact] public async Task OnlyTheUsersOwnFoods_FavouritesFirst_ThenMostUsed()
    {
        Add(_alice, "Chicken wrap", uses: 1);
        Add(_alice, "Chicken soup", uses: 9);
        Add(_alice, "Chicken pie", favourite: true);
        Add(_alice, "Chicken curry", hidden: true);
        Add(_bob, "Chicken kebab");
        var names = (await Svc().SearchLocalAsync(_alice, "chicken")).Select(f => f.Name).ToList();
        Assert.Equal(["Chicken pie", "Chicken soup", "Chicken wrap"], names);
    }

    [Fact] public async Task AnOlderCatalogueCopy_StaysSearchable()
    {
        Add(_alice, "Rice, white, cooked", FoodSource.Usda);
        var found = await Svc().SearchLocalAsync(_alice, "rice");
        Assert.Equal(FoodSource.Usda, Assert.Single(found).Source);
    }

    [Fact] public async Task BlankText_FindsNothing() => Assert.Empty(await Svc().SearchLocalAsync(_alice, "  "));
}
