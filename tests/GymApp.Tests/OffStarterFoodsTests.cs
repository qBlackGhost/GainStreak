using GymApp.Core;
using GymApp.Data.Models;
using System.Runtime.CompilerServices;
using GymApp.Services;

namespace GymApp.Tests;

/// <summary>The bundled list is off for every other test (their fake foods would meet real products); the tests below turn it on
/// and run alone, because the switch is static.</summary>
public static class OffStarterOffForTests
{
    [ModuleInitializer] public static void Init() => OffStarterFoods.Enabled = false;
}

[CollectionDefinition("OffStarter", DisableParallelization = true)]
public class OffStarterCollection;

/// <summary>0.29.0: the bundled Open Food Facts starter list (Resources/foods_off.tsv). Removable with OffStarterFoods.</summary>
[Collection("OffStarter")]
public class OffStarterFoodsTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly int _alice;

    public OffStarterFoodsTests() { _alice = _db.AddUser("alice"); OffStarterFoods.Enabled = true; }

    public void Dispose() { OffStarterFoods.Enabled = false; _db.Dispose(); }

    private FoodService Svc()
    {
        var points = new PointsService(_db);
        return new FoodService(_db, new OpenFoodFactsClient(FakeHttpHandler.Json("{\"hits\":[]}"), TimeSpan.Zero, TimeSpan.Zero),
            new CalorieService(_db, points), points);
    }

    private const string Sample =
        "# comment\n" +
        "5941444001954\tLapte 3,5% Grăsime\tPilos\t62\t3\t4.5\t3.5\t200\t1 pahar\t1\n" +
        "4008432043691\tCascaval\tKaufland\t370\t28.2\t0.1\t28.5\t\t\t0\n" +
        "4049728003456\tBrânză Făgăraș\tKaufland\t117\t13\t3.6\t5.6\t\t\t0\n" +
        "bad\tNo barcode\t\t10\t1\t1\t1\t\t\t0\n" +
        "5941000000001\tToo few columns\t10\n";

    [Fact] public void Parse_ReadsRowsSkipsCommentsAndBadLines()
    {
        var all = OffStarterFoods.Parse(Sample);
        Assert.Equal(3, all.Count);
        var milk = all[0].Info;
        Assert.Equal(FoodSource.OpenFoodFacts, milk.Source);
        Assert.Equal("5941444001954", milk.SourceKey);
        Assert.Equal("Pilos", milk.Brand);
        Assert.True(milk.IsLiquid);
        Assert.Equal(200, milk.ServingGrams);
        Assert.Equal("1 pahar", milk.ServingName);
        Assert.Null(all[1].Info.ServingGrams);
        Assert.Null(all[1].Info.Problem);
    }

    [Fact] public void Search_IgnoresDiacriticsAndFindsByBrand_NameFirst()
    {
        var all = OffStarterFoods.Parse(Sample);
        Assert.Equal("Brânză Făgăraș", OffStarterFoods.Search("branza fagaras", all).Single().Name);
        Assert.Equal(2, OffStarterFoods.Search("kaufland", all).Count);
        Assert.Equal("Cascaval", OffStarterFoods.Search("casc", all).Single().Name);
        Assert.Empty(OffStarterFoods.Search("zzzxq", all));
        Assert.Empty(OffStarterFoods.Search("  ", all));
    }

    [Theory]
    [InlineData("7 days oreo")]
    [InlineData("7days oreo")]
    [InlineData("7days oreo croissant")]
    [InlineData("oreo croissant 7days")]
    public void Search_FindsTheOreoCroissant_HoweverItIsTyped(string typed) =>
        Assert.Equal("7622202267468", OffStarterFoods.Search(typed)[0].SourceKey);

    [Fact] public void Search_OneWordMayBeMissing_OnlyFromThreeWords_AndNeverANumber()
    {
        var all = OffStarterFoods.Parse(Sample);
        Assert.Equal("Brânză Făgăraș", OffStarterFoods.Search("branza fagaras oaie", all).Single().Name);
        Assert.Empty(OffStarterFoods.Search("branza oaie", all));
        Assert.Empty(OffStarterFoods.Search("branza oaie vaca", all));
        Assert.Empty(OffStarterFoods.Search("branza fagaras 45", all));
    }

    private const string Drinks =
        "5449000000001\tCoca Cola Zero\tCoca Cola\t1\t0\t0\t0\t\t\t1\n" +
        "5449000000002\tCoca-Cola Zero\tThe Coca Cola Company\t0\t0\t0\t0\t\t\t1\n" +
        "5449000000003\tCoca Cola Zero\tFreeway\t1\t0\t0\t0\t\t\t1\n" +
        "5449000000004\tCoca Cola\tCoca Cola\t42\t0\t10.6\t0\t\t\t1\n" +
        "5449000000005\tCocacola vanilla\tCoca Cola\t45\t0\t11\t0\t\t\t1\n" +
        "5449000000006\tCiocolată neagră\tHeidi\t550\t7\t45\t37\t\t\t0\n" +
        "5449000000007\tCroisant prune\tBoromir\t380\t7\t50\t17\t\t\t0\n" +
        "5449000000008\tCroissant\tLidl\t400\t8\t45\t21\t\t\t0\n" +
        "5449000000009\tIaurt\t\t60\t4\t5\t3\t\t\t0\n" +
        "5449000000010\tIaurt\t\t97\t9\t4\t5\t\t\t0\n";

    [Fact] public void Search_JoinedAndSeparateWordsFindEachOther()
    {
        var all = OffStarterFoods.Parse(Drinks);
        Assert.Equal(4, OffStarterFoods.Search("cocacola", all).Count);
        Assert.Equal("Cocacola vanilla", OffStarterFoods.Search("cocacola", all)[0].Name);   // the exact one first
        Assert.Contains(OffStarterFoods.Search("coca cola vanilla", all), f => f.Name == "Cocacola vanilla");
    }

    [Theory]
    [InlineData("ciocolta")]    // missing
    [InlineData("ciocollata")]  // extra
    [InlineData("ciocoleta")]   // wrong
    [InlineData("cicoolata")]   // swapped
    public void Search_ForgivesOneLetter(string typed) =>
        Assert.Equal("Ciocolată neagră", OffStarterFoods.Search(typed, OffStarterFoods.Parse(Drinks)).Single().Name);

    [Fact] public void Search_TyposComeAfterExactMatches_AndNotInShortWordsOrTheFirstLetter()
    {
        var all = OffStarterFoods.Parse(Drinks);
        Assert.Equal(["Croisant prune", "Croissant"], OffStarterFoods.Search("croisant", all).Select(f => f.Name));
        Assert.Empty(OffStarterFoods.Search("iart", all));
        Assert.Empty(OffStarterFoods.Search("giocolata", all));
        Assert.Empty(OffStarterFoods.Search("cicolta", all));   // two mistakes
    }

    [Fact] public void Search_ListsTheSameProductOnce_ButKeepsOtherBrandsAndNumbers()
    {
        var all = OffStarterFoods.Parse(Drinks);
        Assert.Equal(["5449000000001", "5449000000003"], OffStarterFoods.Search("coca cola zero", all).Select(f => f.SourceKey));
        Assert.Equal(2, OffStarterFoods.Search("iaurt", all).Count);
    }

    [Fact] public void BundledFile_IsThere_AndEveryRowIsUsable()
    {
        var all = OffStarterFoods.All;
        Assert.InRange(all.Count, 10000, 20000);
        Assert.All(all, e => { Assert.Null(e.Info.Problem); Assert.True(OpenFoodFactsClient.IsBarcode(e.Info.SourceKey)); });
        Assert.Equal(all.Count, all.Select(e => e.Info.SourceKey).Distinct().Count());
    }

    [Fact] public void RomanianLetters_RoundTripUnchanged_AndSearchFoldsBothCedillaAndCommaBelow()
    {
        const string name = "Grăsime Pâine Înghețată Șuncă Țuică";
        var all = OffStarterFoods.Parse("5941444001954\t" + name + "\tCăsuța\t62\t3\t4.5\t3.5\t\t\t0\n");
        Assert.Equal(name, all.Single().Info.Name);
        Assert.Equal("Căsuța", all.Single().Info.Brand);
        // comma-below (U+0219/U+021B) and cedilla (U+015F/U+0163) both find it with plain letters
        Assert.Single(OffStarterFoods.Search("sunca tuica", all));
        Assert.Single(OffStarterFoods.Search("\u0218unc\u0103 \u0162uic\u0103", all));
        Assert.Single(OffStarterFoods.Search("\u015Func\u0103 \u021Buic\u0103", all));
    }

    [Fact] public void BundledFile_IsUtf8_NoCedillaLetters_NoBrokenCharacters()
    {
        var milk = OffStarterFoods.Find("5941444001954")!;
        Assert.Equal("Lapte 3,5% Grăsime", milk.Name);          // U+0103, not ä
        Assert.All(OffStarterFoods.All, e =>
        {
            Assert.DoesNotContain(e.Info.Name, c => "\u015F\u0163\u015E\u0162\uFFFD".Contains(c));
            Assert.Equal(e.Info.Name, e.Info.Name.Normalize(System.Text.NormalizationForm.FormC));
        });
    }

    [Fact] public void Find_ByBarcode_AndOffSwitch()
    {
        var any = OffStarterFoods.All[0].Info;
        Assert.Equal(any.Name, OffStarterFoods.Find(any.SourceKey)!.Name);
        Assert.Null(OffStarterFoods.Find("0000000000000"));
        OffStarterFoods.Enabled = false;
        Assert.Null(OffStarterFoods.Find(any.SourceKey));
        Assert.Empty(OffStarterFoods.Search(any.Name));
    }

    [Fact] public async Task SearchLocal_ListsBundledAfterOwnAndGeneric_AndSavedCopyWins()
    {
        var info = OffStarterFoods.All.First(e => e.Info.Brand is not null && e.Info.Name.Length > 6).Info;
        var svc = Svc();
        var first = await svc.SearchLocalAsync(_alice, info.Name);
        Assert.Contains(first, f => f.SourceKey == info.SourceKey && f.Source == FoodSource.OpenFoodFacts && f.FoodId is null);
        // log it once: the next search lists the user's copy, once, not the bundled one as well
        await svc.LogAsync(_alice, first.First(f => f.SourceKey == info.SourceKey), Meal.Lunch, 100, AmountUnit.Grams, AppClock.Today);
        var again = await svc.SearchLocalAsync(_alice, info.Name);
        var copy = Assert.Single(again, f => f.SourceKey == info.SourceKey);
        Assert.NotNull(copy.FoodId);
    }

    [Fact] public async Task BarcodeLookup_FindsBundledOffline()
    {
        var info = OffStarterFoods.All[0].Info;
        var r = await Svc().LookupBarcodeAsync(_alice, info.SourceKey!);
        Assert.Equal(LookupStatus.Found, r.Status);
        Assert.Equal(info.Name, r.Food!.Name);
        Assert.Equal(info.KcalPer100, r.Food.KcalPer100);
    }

    [Fact] public async Task LoggedEntry_SnapshotsKcalAndMacros()
    {
        var info = OffStarterFoods.All.First(e => e.Info.KcalPer100 > 100 && e.Info.ProteinPer100 > 1).Info;
        var svc = Svc();
        await svc.LogAsync(_alice, info, Meal.Dinner, 200, AmountUnit.Grams, AppClock.Today);
        var day = await svc.GetDayAsync(_alice, AppClock.Today);
        var e = Assert.Single(day.Entries);
        Assert.Equal(Math.Round(info.KcalPer100 * 2), Convert.ToDouble(e.Kcal), 0);
    }
}
