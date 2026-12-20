using GymApp.Core;
using GymApp.Services;

namespace GymApp.Tests;

/// <summary>0.29.0: the bundled generic Romanian foods list (<c>Resources/foods_ro.csv</c>).</summary>
public class GenericFoodsTests
{
    [Fact] public void TheFile_HasEnoughFoods_AndEveryLineParses()
    {
        Assert.InRange(GenericFoods.All.Count, 300, 600);
        var lines = typeof(GenericFoods).Assembly.GetManifestResourceStream(GenericFoods.ResourceName)!;
        using var reader = new StreamReader(lines);
        var data = reader.ReadToEnd().Split('\n').Select(l => l.Trim()).Count(l => l.Length > 0 && !l.StartsWith('#') && !l.StartsWith("id,"));
        Assert.Equal(data, GenericFoods.All.Count);
    }

    [Fact] public void EveryFood_PassesTheFoodRules_HasAServing_AndUniqueKeys()
    {
        Assert.Equal(GenericFoods.All.Count, GenericFoods.All.Select(e => e.Info.SourceKey).Distinct().Count());
        foreach (var e in GenericFoods.All)
        {
            var f = e.Info;
            Assert.True(f.SourceKey!.Length <= 30, f.Name);
            Assert.Null(f.Problem);
            Assert.True(f.HasServing, f.Name);
            Assert.True(f.Name.Length <= FoodRules.MaxNameLength);
            Assert.NotNull(f.ProteinPer100); Assert.NotNull(f.CarbsPer100); Assert.NotNull(f.FatPer100);
        }
    }

    [Fact] public void Calories_AgreeWithTheMacros_ExceptWhereFibreOrAlcoholExplainsIt()
    {
        var known = new[] { "Lămâie", "Castravete", "Ardei gras", "Ceapă verde", "Varză roșie", "Varză de Bruxelles", "Broccoli", "Conopidă", "Spanac",
            "Salată verde", "Rucola", "Ciuperci", "Dovleac", "Fasole verde", "Sparanghel", "Oțet", "Cacao pudră", "Ceai neîndulcit", "Cafea neagră",
            "Bere", "Vin roșu", "Vin alb", "Țuică sau vodcă", "Cola zero", "Apă" };
        var off = GenericFoods.All.Select(e => e.Info)
            .Where(f => { var a = 4 * f.ProteinPer100!.Value + 4 * f.CarbsPer100!.Value + 9 * f.FatPer100!.Value; return a > 0 && Math.Abs(f.KcalPer100 - a) / a > 0.15; })
            .Select(f => f.Name).Except(known).ToList();
        Assert.Empty(off);
    }

    [Theory]
    [InlineData("pui", "Piept de pui")]
    [InlineData("piept de pui", "Piept de pui")]
    [InlineData("chicken breast", "Piept de pui")]
    [InlineData("banana", "Banană")]
    [InlineData("BANANĂ", "Banană")]
    [InlineData("mamaliga", "Mămăligă")]
    [InlineData("rosii", "Roșie")]
    [InlineData("cartofi prajiti", "Cartofi prăjiți")]
    [InlineData("rice", "Orez")]
    public void Search_FindsRomanianAndEnglishNames_IgnoringCaseAndDiacritics(string typed, string startsWith) =>
        Assert.StartsWith(startsWith, GenericFoods.Search(typed)[0].Name);

    [Fact] public void Search_NameBeforeAlias_AndAllWordsMustMatch()
    {
        Assert.Equal("Ou crud", GenericFoods.Search("ou crud")[0].Name);
        Assert.Empty(GenericFoods.Search("banana zzz"));
        Assert.Empty(GenericFoods.Search("  "));
        Assert.True(GenericFoods.Search("pui").Count <= GenericFoods.MaxResults);
    }

    [Fact] public void Parse_SkipsCommentsHeaderAndBadLines()
    {
        var list = GenericFoods.Parse("# c\nid,name,aliases,kcal,protein,carbs,fat,serving,serving_g,liquid\nx,Măr,apple,52,0.3,13.8,0.2,1 măr,180,0\nbad,line\n");
        Assert.Single(list);
        Assert.Equal(FoodSource.Generic, list[0].Info.Source);
        Assert.Equal("x", list[0].Info.SourceKey);
        Assert.Equal(94, list[0].Info.Kcal);
    }
}
