using GymApp.Core;

namespace GymApp.Tests;

/// <summary>The Helper's rules (0.28.0, backlog 5d): focus, how many fit, slots, near-twins, tiers, recency and the
/// suggestions.</summary>
public class WorkoutBuilderTests
{
    private static readonly IReadOnlyList<BuilderExercise> All = LoadBuiltIns();
    private static readonly IReadOnlySet<int> None = new HashSet<int>();

    private static IReadOnlyList<BuilderExercise> LoadBuiltIns()
    {
        using var db = new TestDb();
        using var ctx = db.CreateDbContext();
        return ctx.Exercises.Where(e => e.OwnerUserId == null).ToList()
            .Select(e => (e, g: ExerciseGuide.For(e.Id, true)!))
            .Select(x => new BuilderExercise(x.e.Id, x.e.Name, (Muscle)(int)x.e.MuscleGroup, x.g.Compound, x.g.Tier, x.g.Movement))
            .ToList();
    }

    private static BuilderExercise Ex(int id) => All.Single(e => e.Id == id);
    private static BuiltWorkout Build(BuilderFocus focus, int? minutes, int seed = 1, IReadOnlySet<int>? recent = null, double pace = 3) =>
        WorkoutBuilder.Build(All, focus, minutes, pace, recent ?? None, new Random(seed));
    private static DayItem Day(int id, int sets = 3) =>
        new(id, Ex(id).Muscle, Ex(id).Compound, Ex(id).Movement, sets);

    [Fact] public void TheMuscleEnum_MatchesTheAppsMuscleGroups() =>
        Assert.Equal(Enum.GetNames<GymApp.Data.Models.MuscleGroup>(), Enum.GetNames<Muscle>());

    [Theory]
    [InlineData("Pull", FocusPreset.Pull)]
    [InlineData("Push", FocusPreset.Push)]
    [InlineData("Legs", FocusPreset.Legs)]
    [InlineData("Upper A", FocusPreset.Upper)]
    [InlineData("lower body", FocusPreset.Lower)]
    [InlineData("Full Body", FocusPreset.FullBody)]
    public void TheDaysName_PicksAPreset(string name, FocusPreset preset) =>
        Assert.Equal(preset, WorkoutBuilder.FocusFromName(name)!.Preset);

    [Fact] public void TheDaysName_PicksMuscles_OrNothing()
    {
        Assert.Equal([Muscle.Chest, Muscle.Back], WorkoutBuilder.FocusFromName("Chest & Back")!.Muscles);
        Assert.Equal([Muscle.Biceps, Muscle.Triceps], WorkoutBuilder.FocusFromName("Arms")!.Muscles);
        Assert.Equal([Muscle.Forearms], WorkoutBuilder.FocusFromName("Forearms")!.Muscles);
        Assert.Equal([Muscle.Shoulders, Muscle.Core], WorkoutBuilder.FocusFromName("Shoulders + abs")!.Muscles);
        Assert.Null(WorkoutBuilder.FocusFromName("Day 1"));
        Assert.Null(WorkoutBuilder.FocusFromName(""));
        Assert.Equal("Biceps & Triceps", WorkoutBuilder.FocusFromName("Arms")!.Name);
        Assert.Equal("Full body", BuilderFocus.Of(FocusPreset.FullBody).Name);
        Assert.Equal("3 muscles", BuilderFocus.OfMuscles([Muscle.Calves, Muscle.Chest, Muscle.Core])!.Name);
    }

    [Theory]
    [InlineData(30, 3.0, 3)]
    [InlineData(45, 3.0, 5)]
    [InlineData(60, 3.0, 6)]
    [InlineData(75, 3.0, 8)]
    [InlineData(45, 2.0, 7)]
    [InlineData(30, 6.0, 3)]   // never under 3
    [InlineData(75, 1.5, 8)]   // never over 8
    public void TheTime_DecidesHowManyFit(int minutes, double pace, int expected) =>
        Assert.Equal(expected, WorkoutBuilder.TargetCount(BuilderFocus.Of(FocusPreset.Upper), minutes, pace));

    [Fact] public void NoLimit_IsAFullSession_ThreePerBigMuscle_TwoPerSmall_TenInAll()
    {
        Assert.Equal(10, WorkoutBuilder.TargetCount(BuilderFocus.Of(FocusPreset.Upper), null, 3));   // 3+3+2+2+2, capped
        Assert.Equal(7, WorkoutBuilder.TargetCount(BuilderFocus.Of(FocusPreset.Push), null, 3));
        Assert.Equal(2, WorkoutBuilder.TargetCount(BuilderFocus.OfMuscles([Muscle.Calves])!, null, 3));
        var upper = Build(BuilderFocus.Of(FocusPreset.Upper), null);
        Assert.Equal(10, upper.Exercises.Count);
        Assert.Null(upper.ShortNote);
        Assert.True(upper.Exercises.Count(e => e.Muscle == Muscle.Chest) <= 3);
        Assert.True(upper.Exercises.Count(e => e.Muscle == Muscle.Biceps) <= 2);
    }

    [Fact] public void TheSameSeed_GivesTheSameList_AndShuffleDrawsAnother()
    {
        var focus = BuilderFocus.Of(FocusPreset.Pull);
        Assert.Equal(Build(focus, 45, seed: 7).Exercises, Build(focus, 45, seed: 7).Exercises);
        var lists = Enumerable.Range(0, 20).Select(s => string.Join(",", Build(focus, 45, seed: s).Exercises.Select(e => e.Id))).Distinct();
        Assert.True(lists.Count() > 1);
    }

    [Fact] public void Never_Tier3_NorTwoOfOneMovement()
    {
        foreach (var preset in Enum.GetValues<FocusPreset>())
            for (var seed = 0; seed < 40; seed++)
            {
                var list = Build(BuilderFocus.Of(preset), seed % 2 == 0 ? null : 75, seed).Exercises;
                Assert.DoesNotContain(list, e => e.Tier == ExerciseTier.Advanced);
                Assert.Equal(list.Count, list.Select(e => e.Movement).Distinct().Count());
                Assert.All(list, e => Assert.Contains(e.Muscle, BuilderFocus.Of(preset).Muscles));
            }
    }

    [Fact] public void SlotsAreShared_BigMusclesFirst_EachWithACompoundLift()
    {
        for (var seed = 0; seed < 30; seed++)
        {
            var list = Build(BuilderFocus.Of(FocusPreset.Upper), 45, seed).Exercises;   // 5 slots, 5 muscles: one each
            Assert.Equal(5, list.Count);
            Assert.Equal(5, list.Select(e => e.Muscle).Distinct().Count());
            Assert.True(list.Single(e => e.Muscle == Muscle.Chest).Compound);
            Assert.True(list.Single(e => e.Muscle == Muscle.Back).Compound);

            var push = Build(BuilderFocus.Of(FocusPreset.Push), 45, seed).Exercises;   // round two: chest, then shoulders
            Assert.Equal([2, 2, 1], new[] { Muscle.Chest, Muscle.Shoulders, Muscle.Triceps }.Select(m => push.Count(e => e.Muscle == m)));
        }
    }

    [Fact] public void TheOrder_IsCompounds_ThenIsolation_ThenCore()
    {
        for (var seed = 0; seed < 30; seed++)
        {
            var list = Build(BuilderFocus.Of(FocusPreset.Lower), null, seed).Exercises;
            var rank = list.Select(e => e.Muscle == Muscle.Core ? 2 : e.Compound ? 0 : 1).ToList();
            Assert.Equal(rank.Order(), rank);
        }
    }

    [Fact] public void AtMostOneCore_UnlessOnlyCoreIsPicked()
    {
        for (var seed = 0; seed < 30; seed++)
        {
            Assert.True(Build(BuilderFocus.Of(FocusPreset.Lower), null, seed).Exercises.Count(e => e.Muscle == Muscle.Core) <= 1);
            Assert.True(Build(BuilderFocus.OfMuscles([Muscle.Core, Muscle.Calves])!, 75, seed).Exercises.Count(e => e.Muscle == Muscle.Core) <= 1);
            Assert.True(Build(BuilderFocus.OfMuscles([Muscle.Core])!, 45, seed).Exercises.Count > 1);
        }
    }

    [Fact] public void APullDay_GetsRearShoulders_APushDayNever()
    {
        var rear = new[] { "face-pull", "rear-delt" };
        for (var seed = 0; seed < 30; seed++)
        {
            Assert.All(Build(BuilderFocus.Of(FocusPreset.Pull), null, seed).Exercises.Where(e => e.Muscle == Muscle.Shoulders),
                e => Assert.Contains(e.Movement, rear));
            Assert.All(Build(BuilderFocus.Of(FocusPreset.Push), null, seed).Exercises.Where(e => e.Muscle == Muscle.Shoulders),
                e => Assert.DoesNotContain(e.Movement, rear));
        }
    }

    [Fact] public void NotDoneLately_ComesFirst_ThenStaples()
    {
        var chest = BuilderFocus.OfMuscles([Muscle.Chest])!;
        var recent = new HashSet<int> { 1, 2, 3, 4, 5, 6, 66, 67 };   // every chest staple
        for (var seed = 0; seed < 20; seed++)
        {
            var list = Build(chest, 30, seed, recent).Exercises;
            Assert.All(list, e => Assert.DoesNotContain(e.Id, recent));   // the variations not done lately: Smith, dips, fly
        }
        // With nothing done lately, staples come before variations
        for (var seed = 0; seed < 20; seed++)
            Assert.All(Build(chest, 30, seed).Exercises, e => Assert.Equal(ExerciseTier.Staple, e.Tier));
    }

    [Fact] public void TooFew_GivesFewerExercises_AndALine()
    {
        var calves = Build(BuilderFocus.OfMuscles([Muscle.Calves])!, 45);
        Assert.Equal(3, calves.Exercises.Count);
        Assert.Equal(5, calves.Target);
        Assert.Equal("Only 3 exercises train Calves, so this is shorter than 45 min. Add a muscle for more.", calves.ShortNote);

        var two = Build(BuilderFocus.OfMuscles([Muscle.Calves, Muscle.Forearms])!, 75);
        Assert.StartsWith("Only 6 exercises fit these muscles, so this is shorter than 75 min.", two.ShortNote);
        Assert.Null(Build(BuilderFocus.Of(FocusPreset.Push), 45).ShortNote);
    }

    [Fact] public void TheSummary_IsTheSetsAndTheTime()
    {
        Assert.Equal("≈ 45 min · 15 sets", WorkoutBuilder.SummaryText(5, 3));
        Assert.Equal("≈ 25 min · 9 sets", WorkoutBuilder.SummaryText(3, 3));   // 27, to the nearest 5
        Assert.Equal("≈ 90 min · 30 sets", WorkoutBuilder.SummaryText(10, 3));
        Assert.Equal(5, WorkoutBuilder.EstimateMinutes(1, 1));
    }

    [Fact] public void BuilderReps_KeepIsolationAtMass_ForStrength_AndAnOwnRangeAsTyped()
    {
        var strength = new BuilderReps(RepRanges.All[1], new RepRange(4, 6));
        Assert.Equal((new RepRange(4, 6), new RepRange(8, 12), new RepRange(4, 6)), (strength.For(true), strength.For(false), strength.For(null)));
        var own = new BuilderReps(null, new RepRange(6, 9));
        Assert.Equal((new RepRange(6, 9), new RepRange(6, 9)), (own.For(true), own.For(false)));
    }

    // ===== Suggestions =====

    private static DaySuggestions Suggest(string dayName, IReadOnlyList<DayItem> day, int seed = 1, double pace = 3) =>
        WorkoutBuilder.Suggest(All, WorkoutBuilder.FocusFromName(dayName), day, pace, None, new Random(seed));

    [Fact] public void APullDay_WithOnlyBack_GetsBiceps_RearShoulders_AndASecondBiceps()
    {
        for (var seed = 0; seed < 20; seed++)
        {
            var s = Suggest("Pull", [Day(8), Day(9), Day(10)], seed);
            Assert.Equal(["Back 3", "Biceps 0", "Shoulders 0"], s.Counts.Select(c => c.Text));
            Assert.Equal(["No biceps exercise yet", "Nothing for the rear shoulders", "A second biceps movement"], s.Items.Select(i => i.Reason));
            Assert.Equal([Muscle.Biceps, Muscle.Shoulders, Muscle.Biceps], s.Items.Select(i => i.Exercise.Muscle));
            Assert.Contains(s.Items[1].Exercise.Movement, new[] { "face-pull", "rear-delt" });
            Assert.NotEqual(s.Items[0].Exercise.Movement, s.Items[2].Exercise.Movement);
            Assert.False(s.IsComplete);
        }
    }

    [Fact] public void ABigMuscle_WithNoCompound_GetsOne()
    {
        var s = Suggest("Chest", [Day(5)]);   // Cable Fly only
        Assert.Equal("No big chest lift yet", s.Items[0].Reason);
        Assert.True(s.Items[0].Exercise.Compound);
        Assert.Single(s.Items);   // chest has 2 now: nothing else is missing
    }

    [Fact] public void Suggestions_NeverRepeat_AnExercise_OrAMovement_InTheDay()
    {
        var day = new[] { Day(1), Day(13), Day(22) };   // bench, overhead press, pushdown
        for (var seed = 0; seed < 20; seed++)
        {
            var s = Suggest("Push", day, seed);
            var movements = day.Select(d => d.Movement).Concat(s.Items.Select(i => i.Exercise.Movement)).ToList();
            Assert.Equal(movements.Count, movements.Distinct().Count());
            Assert.DoesNotContain(s.Items, i => i.Exercise.Muscle == Muscle.Core);   // no core unless the focus has it
        }
    }

    [Fact] public void NoSuggestions_At8Exercises_OrOver75Minutes()
    {
        var eight = new[] { 8, 9, 10, 18, 20, 17, 11, 76 }.Select(id => Day(id)).ToList();
        var full = Suggest("Pull", eight);
        Assert.True(full.IsComplete);
        Assert.Equal("Pull looks complete", WorkoutBuilder.CompleteTitle("Pull"));
        Assert.Equal("8 exercises · 24 sets · ≈ 70 min. Nothing to add.", WorkoutBuilder.CompleteLine(full));

        var long_ = Suggest("Pull", [Day(8, 9), Day(9, 9), Day(10, 9)]);   // 27 sets × 3 = 81 min
        Assert.True(long_.IsComplete);
    }

    [Fact] public void Suggestions_StopOnceTheDayWouldBeComplete()
    {
        var seven = new[] { 8, 9, 10, 18, 20, 11, 69 }.Select(id => Day(id)).ToList();   // shoulders missing
        var s = Suggest("Pull", seven);
        Assert.Single(s.Items);   // the 8th fills it
        Assert.Equal("Nothing for the rear shoulders", s.Items[0].Reason);
    }

    [Fact] public void WithNoFocusInTheName_TheMusclesAlreadyThereAreTheFocus()
    {
        var s = Suggest("Day A", [Day(1)]);
        Assert.Equal(["Chest 1"], s.Counts.Select(c => c.Text));
        Assert.All(s.Items, i => Assert.Equal(Muscle.Chest, i.Exercise.Muscle));
        Assert.Equal("A second chest movement", s.Items.Single().Reason);
    }

    [Fact] public void ACustomExercise_CountsForItsMuscle_WithoutNagging()
    {
        var s = Suggest("Chest", [new DayItem(999, Muscle.Chest, null, null, 3)]);
        Assert.Equal(["Chest 1"], s.Counts.Select(c => c.Text));
        Assert.Equal("A second chest movement", s.Items.Single().Reason);   // unknown counts as a compound lift
    }
}
