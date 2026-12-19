using GymApp.Core;

namespace GymApp.Tests;

/// <summary>The nutrition label reader (0.29.0, step 2) on realistic recognised text: Romanian and English, two columns,
/// kJ-only, serving-only, messy line breaks and recognition slips. The camera cannot be tested in the simulator, so the
/// parser is pinned here with text as Apple Vision and ML Kit return it (one string per line).</summary>
public class NutritionLabelParserTests
{
    private static void Close(double? expected, double? actual, string what)
    {
        Assert.True(expected is null == actual is null, $"{what}: expected {expected}, got {actual}");
        if (expected is { } e) Assert.True(Math.Abs(e - actual!.Value) < 0.06, $"{what}: expected {e}, got {actual}");
    }

    private static void Check(LabelValues v, double? kcal, double? protein, double? carbs, double? fat)
    {
        Close(kcal, v.Kcal, "kcal"); Close(protein, v.Protein, "protein"); Close(carbs, v.Carbs, "carbs"); Close(fat, v.Fat, "fat");
    }

    [Fact] public void Romanian_TwoColumns_Per100ThenPerServing()
    {
        var r = NutritionLabelParser.Parse("""
            Valori nutriționale medii
            per 100 g    per porție (30 g)
            Valoare energetică  1590 kJ / 380 kcal   477 kJ / 114 kcal
            Grăsimi  5,2 g  1,6 g
            din care acizi grași saturați  1,1 g  0,3 g
            Glucide  68 g  20,4 g
            din care zaharuri  24 g  7,2 g
            Fibre  6,1 g  1,8 g
            Proteine  8,5 g  2,6 g
            Sare  0,02 g  0,01 g
            """);
        Check(r.Per100, 380, 8.5, 68, 5.2);
        Check(r.PerServing!, 114, 2.6, 20.4, 1.6);
        Assert.Equal(30, r.ServingGrams);
        Assert.False(r.EnergyFromKj);
        Assert.False(r.IsLiquid);
        Assert.Empty(r.Notes);
    }

    [Fact] public void English_Per100g_SingleColumn()
    {
        var r = NutritionLabelParser.Parse("""
            Nutrition Information
            Typical values per 100g
            Energy 1046kJ/250kcal
            Fat 12g
            of which saturates 5.1g
            Carbohydrate 24g
            of which sugars 3.2g
            Fibre 2.1g
            Protein 11g
            Salt 1.3g
            """);
        Check(r.Per100, 250, 11, 24, 12);
        Assert.Null(r.PerServing);
        Assert.Empty(r.Notes);
    }

    [Fact] public void KjIsNeverReadAsKcal_WhenBothArePrinted()
    {
        var r = NutritionLabelParser.Parse("Energie 2100 kJ (502 kcal)\nProteine 6 g\nGlucide 60 g\nGrasimi 26 g\nper 100 g");
        Assert.Equal(502, r.Per100.Kcal);
        Assert.False(r.EnergyFromKj);
    }

    [Fact] public void KjOnly_IsConverted_AndSaysSo()
    {
        var r = NutritionLabelParser.Parse("per 100 g\nValoare energetica 1674 kJ\nGrasimi 10 g\nGlucide 40 g\nProteine 10 g");
        Assert.Equal(400, r.Per100.Kcal);   // 1674 / 4.184
        Assert.True(r.EnergyFromKj);
        Assert.Contains(r.Notes, n => n.Contains("kJ"));
    }

    [Fact] public void KjThousandsWithSpaceOrDot()
    {
        Assert.Equal(380, NutritionLabelParser.Parse("per 100 g\nEnergie 1 590 kJ / 380 kcal\nProteine 8 g\nGlucide 68 g\nGrasimi 5 g").Per100.Kcal);
        Assert.Equal(380, NutritionLabelParser.Parse("per 100 g\nEnergie 1.590 kJ / 380 kcal\nProteine 8 g\nGlucide 68 g\nGrasimi 5 g").Per100.Kcal);
    }

    [Fact] public void ServingColumnFirst_IsAssignedByTheHeaderOrder()
    {
        var r = NutritionLabelParser.Parse("""
            Per portion (50 g)   Per 100 g
            Energy 300 kcal   600 kcal
            Protein 5 g   10 g
            Carbohydrate 25 g   50 g
            Fat 18 g   36 g
            """);
        Check(r.Per100, 600, 10, 50, 36);
        Check(r.PerServing!, 300, 5, 25, 18);
        Assert.Equal(50, r.ServingGrams);
    }

    [Fact] public void ServingOnly_UsLabel_IsConvertedToPer100()
    {
        var r = NutritionLabelParser.Parse("""
            Nutrition Facts
            Serving size 1 bar (40g)
            Calories 160
            Total Fat 6g
            Saturated Fat 2g
            Total Carbohydrate 20g
            Sugars 8g
            Protein 5g
            """);
        Assert.Equal(40, r.ServingGrams);
        Assert.True(r.Per100Converted);
        Check(r.PerServing!, null, 5, 20, 6);   // "Calories 160" has no unit: energy needs kcal or kJ, so it is left for the user
        Check(r.Per100, null, 12.5, 50, 15);
        Assert.Contains(r.Notes, n => n.Contains("per serving"));
        Assert.Contains(r.Notes, n => n.Contains("calories"));
    }

    [Fact] public void ServingOnly_WithoutWeight_SaysSo()
    {
        var r = NutritionLabelParser.Parse("per portie\nEnergie 200 kcal\nProteine 4 g\nGlucide 30 g\nGrasimi 7 g");
        Assert.True(r.Per100.IsEmpty);
        Assert.NotNull(r.PerServing);
        Assert.Contains(r.Notes, n => n.Contains("weight"));
    }

    [Fact] public void Messy_ValuesOnTheLineBelowTheLabel()
    {
        var r = NutritionLabelParser.Parse("""
            VALORI NUTRITIONALE / 100 g
            Valoare energetica
            1590 kJ / 380 kcal
            Grasimi
            5,2 g
            din care saturate
            1,1 g
            Glucide
            68 g
            din care zaharuri
            24 g
            Proteine
            8,5 g
            """);
        Check(r.Per100, 380, 8.5, 68, 5.2);
    }

    [Fact] public void Messy_RecognitionSlips_UpperCase_NoSpaces_Diacritics()
    {
        var r = NutritionLabelParser.Parse("""
            VALOARE ENERGETICĂ 1 480 kJ/352 kca1
            GRĂSIMI 3,5g
            DIN CARE ACIZI GRAȘI SATURAȚI 0,8g
            GLUCIDE 62g
            DIN CARE ZAHĂR 2,1g
            PROTEINE 12g
            la 100g
            """);
        Check(r.Per100, 352, 12, 62, 3.5);
    }

    [Fact] public void SubNutrientOnTheSameLine_IsCutOff()
    {
        var r = NutritionLabelParser.Parse("per 100 g\nGlucide 56 g din care zaharuri 12 g\nProteine 6 g\nGrasimi 20 g din care saturate 8 g\nEnergie 460 kcal");
        Check(r.Per100, 460, 6, 56, 20);
    }

    [Fact] public void LessThan_IsZero_AndPercentagesAreIgnored()
    {
        var r = NutritionLabelParser.Parse("per 100 g / per portie 25 g\nEnergie 350 kJ / 83 kcal 88 kJ / 21 kcal 1%\nGrasimi <0,5 g <0,5 g\nGlucide 15 g 3,8 g\nProteine 3 g 0,8 g");
        Check(r.Per100, 83, 3, 15, 0);
        Check(r.PerServing!, 21, 0.8, 3.8, 0);
    }

    [Fact] public void Liquid_Per100ml_IsFlagged()
    {
        var r = NutritionLabelParser.Parse("Valori nutritionale per 100 ml\nEnergie 190 kJ / 45 kcal\nGrasimi 1,5 g\nGlucide 5 g\nProteine 3,1 g");
        Assert.True(r.IsLiquid);
        Check(r.Per100, 45, 3.1, 5, 1.5);
    }

    [Fact] public void MissingNutrient_IsLeftEmpty_AndNamed()
    {
        var r = NutritionLabelParser.Parse("per 100 g\nEnergie 380 kcal\nProteine 8 g\nGlucide 68 g");
        Check(r.Per100, 380, 8, 68, null);
        Assert.Contains(r.Notes, n => n.Contains("fat"));
    }

    [Fact] public void CaloriesThatDontMatchTheMacros_AreFlagged()
    {
        var r = NutritionLabelParser.Parse("per 100 g\nEnergie 150 kcal\nProteine 10 g\nGlucide 60 g\nGrasimi 20 g");   // macros give about 460
        Assert.Contains(r.Notes, n => n.Contains("do not match"));
    }

    [Fact] public void NoHeader_FirstColumnIsPer100_WithANote()
    {
        var r = NutritionLabelParser.Parse("Energie 380 kcal\nProteine 8 g\nGlucide 68 g\nGrasimi 5 g");
        Check(r.Per100, 380, 8, 68, 5);
        Assert.Contains(r.Notes, n => n.Contains("did not say per 100"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Ingrediente: faina de grau, zahar, ulei de palmier. Poate contine urme de nuci.")]
    public void NoTable_FindsNothing(string text)
    {
        var r = NutritionLabelParser.Parse(text);
        Assert.False(r.FoundAnything);
        Assert.Contains(r.Notes, n => n == NutritionLabelParser.NoPer100);
    }

    [Fact] public void NullText_IsSafe() => Assert.False(NutritionLabelParser.Parse(null).FoundAnything);
}

public class OcrRowsTests
{
    [Fact] public void CellsOnTheSameRow_AreJoinedLeftToRight_RowsTopToBottom()
    {
        var text = OcrRows.ToText(
        [
            new("8,5 g", 0.55, 0.402, 0.02), new("Glucide", 0.05, 0.300, 0.02), new("Proteine", 0.05, 0.40, 0.02),
            new("68 g", 0.55, 0.299, 0.02), new("per 100 g", 0.55, 0.20, 0.02),
        ]);
        Assert.Equal("per 100 g\nGlucide  68 g\nProteine  8,5 g", text);
    }

    [Fact] public void AJoinedTable_ParsesAfterwards()
    {
        var text = OcrRows.ToText(
        [
            new("per 100 g", 0.5, 0.10, 0.02), new("Valoare energetica", 0.05, 0.20, 0.02), new("1590 kJ / 380 kcal", 0.5, 0.2005, 0.02),
            new("Grasimi", 0.05, 0.25, 0.02), new("5,2 g", 0.5, 0.251, 0.02), new("Glucide", 0.05, 0.30, 0.02), new("68 g", 0.5, 0.299, 0.02),
            new("Proteine", 0.05, 0.35, 0.02), new("8,5 g", 0.5, 0.352, 0.02),
        ]);
        var r = NutritionLabelParser.Parse(text);
        Assert.Equal(380, r.Per100.Kcal);
        Assert.Equal(8.5, r.Per100.Protein);
    }
}

public class WrappedCellTests
{
    [Fact] public void ARealVisionResult_WithWrappedCells_ParsesLikeThePrintedTable()
    {
        // The boxes Apple Vision returned for the Romanian test label (x, y of the middle, height, width), cells wrapped under "kcal"
        var text = OcrRows.ToText(
        [
            new("Valoare energetică", 0.039, 0.358, 0.062, 0.30), new("Grăsimi", 0.039, 0.450, 0.054, 0.12),
            new("din care acizi grași", 0.058, 0.523, 0.062, 0.34), new("saturați", 0.036, 0.590, 0.070, 0.15),
            new("Glucide", 0.042, 0.646, 0.056, 0.12), new("din care zaharuri", 0.061, 0.715, 0.054, 0.30),
            new("Fibre", 0.038, 0.783, 0.063, 0.08), new("Proteine", 0.039, 0.852, 0.057, 0.14), new("Sare", 0.039, 0.917, 0.060, 0.06),
            new("per 100 g", 0.547, 0.227, 0.062, 0.18), new("per porție (30", 0.713, 0.200, 0.065, 0.2), new("g)", 0.918, 0.263, 0.058, 0.05),
            new("1590 kJ / 380", 0.487, 0.323, 0.054, 0.155), new("477 kJ / 114", 0.758, 0.321, 0.050, 0.14),
            new("kcal", 0.642, 0.387, 0.050, 0.07), new("kcal", 0.892, 0.387, 0.050, 0.07),
            new("5,2 g", 0.624, 0.460, 0.065, 0.1), new("1,6 g", 0.876, 0.458, 0.062, 0.1),
            new("1,1 g", 0.626, 0.556, 0.065, 0.1), new("0,3 g", 0.876, 0.556, 0.058, 0.1),
            new("68 g", 0.634, 0.650, 0.068, 0.09), new("20,4 g", 0.855, 0.654, 0.062, 0.12),
            new("24 g", 0.631, 0.718, 0.073, 0.09), new("7,2 g", 0.876, 0.723, 0.062, 0.1),
            new("6,1 g", 0.626, 0.788, 0.062, 0.1), new("1,8 g", 0.876, 0.788, 0.054, 0.1),
            new("8,5 g", 0.624, 0.856, 0.058, 0.1), new("2,6 g", 0.876, 0.856, 0.058, 0.1),
            new("0,02 g", 0.603, 0.925, 0.065, 0.12), new("0,01 g", 0.855, 0.923, 0.062, 0.12),
        ]);
        var r = NutritionLabelParser.Parse(text);
        Assert.Equal(380, r.Per100.Kcal);
        Assert.Equal(8.5, r.Per100.Protein);
        Assert.Equal(68, r.Per100.Carbs);
        Assert.Equal(5.2, r.Per100.Fat);
        Assert.Equal(114, r.PerServing!.Kcal);
        Assert.Equal(30, r.ServingGrams);
        Assert.False(r.EnergyFromKj);
    }

    [Fact] public void KcalThatDisagreesWithKj_IsDropped_AndTheKjIsUsed()
    {
        // The second kcal ended up on the wrong cell: 114 after only one kJ pair would otherwise be read as per 100 g
        var r = NutritionLabelParser.Parse("per 100 g\nValoare energetica 1590 kJ 477 kJ 114 kcal\nProteine 8 g\nGlucide 68 g\nGrasimi 5 g");
        Assert.Equal(380, r.Per100.Kcal);
        Assert.True(r.EnergyFromKj);
    }
}


public class DeviceVisionTests
{
    // What Apple Vision on an iPhone simulator returned for a photographed Romanian label with wrapped cells: x, y, height, width, text
    private const string Raw = """
0.037 0.097 0.072 0.456 Valori nutriționale medii
0.037 0.358 0.062 0.316 Valoare energetică
0.039 0.450 0.054 0.134 Grăsimi
0.058 0.523 0.062 0.316 din care acizi grași
0.036 0.588 0.068 0.130 saturați
0.037 0.648 0.060 0.132 Glucide
0.061 0.715 0.054 0.282 din care zaharuri
0.038 0.783 0.063 0.094 Fibre
0.039 0.852 0.054 0.143 Proteine
0.037 0.919 0.062 0.087 Sare
0.542 0.212 0.141 0.424 per 100 g per porție (30
0.918 0.263 0.058 0.045 g)
0.487 0.323 0.054 0.226 1590 kJ / 380
0.761 0.321 0.050 0.203 477 kJ / 114
0.642 0.385 0.046 0.071 kcal
0.892 0.387 0.050 0.074 kcal
0.624 0.458 0.062 0.089 5,2 g
0.876 0.458 0.062 0.087 1,6 g
0.626 0.556 0.065 0.084 1,1 g
0.876 0.556 0.058 0.087 0,3 g
0.634 0.652 0.064 0.080 68 g
0.855 0.652 0.065 0.108 20,4 g
0.632 0.717 0.064 0.082 24 g
0.876 0.723 0.062 0.087 7,2 g
0.624 0.788 0.062 0.087 6,1 g
0.879 0.790 0.058 0.084 1,8 g
0.624 0.858 0.062 0.087 8,5 g
0.876 0.856 0.058 0.087 2,6 g
0.600 0.925 0.073 0.113 0,02 g
0.855 0.923 0.062 0.108 0,01 g
""";

    private static string Rows() => OcrRows.ToText(Raw.Split('\n').Select(l =>
    {
        var p = l.Split(' ', 5);
        return new OcrBox(p[4], double.Parse(p[0], System.Globalization.CultureInfo.InvariantCulture), double.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture),
            double.Parse(p[2], System.Globalization.CultureInfo.InvariantCulture), double.Parse(p[3], System.Globalization.CultureInfo.InvariantCulture));
    }));

    [Fact] public void TheRealPhoto_ParsesToTheLabelsNumbers()
    {
        var r = NutritionLabelParser.Parse(Rows());
        Assert.Equal(380, r.Per100.Kcal);
        Assert.Equal(8.5, r.Per100.Protein);
        Assert.Equal(68, r.Per100.Carbs);
        Assert.Equal(5.2, r.Per100.Fat);
        Assert.Equal(114, r.PerServing!.Kcal);
        Assert.Equal(30, r.ServingGrams);
        Assert.False(r.EnergyFromKj);
        Assert.Empty(r.Notes);
    }
}
