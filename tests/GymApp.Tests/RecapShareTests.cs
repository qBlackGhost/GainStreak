using GymApp.App;
using GymApp.App.ViewModels;
using GymApp.Core;
using GymApp.Services;
using Microsoft.Extensions.DependencyInjection;

namespace GymApp.Tests;

/// <summary>The weekly recap's share image (0.28.0, mockup section 7): what it says in the map and plain versions, and the
/// Share buttons on the recap page and Home's last week card.</summary>
[Collection(DataDirectoryCollection.Name)]
public class RecapShareTests
{
    private static readonly DateOnly Mon = new(2026, 11, 23);
    private static readonly DateOnly Today = new(2026, 12, 4);

    private static RecapWeek Week(DateOnly monday, WeekRing ring, MuscleSummary? muscles = null, int streak = 29,
        IReadOnlyList<RecapPr>? prs = null, IReadOnlyList<RecapDay>? days = null) =>
        new(monday, Today, new DateOnly(2026, 9, 7),
            days ?? Enumerable.Range(0, 7).Select(i => new RecapDay(monday.AddDays(i), WeekChipKind.Done, false, i < 4, false)).ToList(),
            ring, streak, 4, null, muscles ?? MuscleMap.Count([], monday, monday.AddDays(6)), prs ?? [], 26680, 69, 72, []);

    /// <summary>The mockup's week: Back 5, Chest 4, Shoulders 3, Quads 2, Hamstrings 2 and four muscles at 1.</summary>
    private static MuscleSummary MockupMuscles()
    {
        var counts = new Dictionary<Muscle, int>
        {
            [Muscle.Chest] = 4, [Muscle.Back] = 5, [Muscle.Shoulders] = 3, [Muscle.Biceps] = 1, [Muscle.Triceps] = 1,
            [Muscle.Quads] = 2, [Muscle.Hamstrings] = 2, [Muscle.Glutes] = 1, [Muscle.Core] = 1
        };
        var exercise = 0;
        var sets = counts.SelectMany(kv => Enumerable.Range(0, kv.Value).Select(i => new MuscleSet(Mon.AddDays(i), ++exercise, kv.Key, SetKind.Working)));
        return MuscleMap.Count(sets, Mon, Mon.AddDays(6));
    }

    private static readonly RecapPr[] ThreePrs =
        [new(1, "Bench Press", Mon, 82.5, 6), new(2, "Barbell Row", Mon.AddDays(1), 70, 8), new(3, "Romanian Deadlift", Mon.AddDays(3), 100, 8)];

    [Fact] public void TheMapVersion_ReadsAsTheMockup()
    {
        var image = RecapShareImage.From(Week(Mon, new WeekRing(4, 4, 0), MockupMuscles(), prs: ThreePrs), withMap: true);
        Assert.True(image.WithMap);
        Assert.Equal(("WEEK", "23 – 29 Nov 2026", "4/4", "Every training day done"), (image.Kicker, image.RangeText, image.RingText, image.Headline));
        Assert.Equal(("29", "3", "new PRs"), (image.StreakText, image.PrCountText, image.PrLabel));
        Assert.Equal(["Back 5", "Chest 4", "Shoulders 3", "Quads 2", "Hamstrings 2", "+ 4 more 1"],
            image.MuscleRows.Select(r => $"{r.Name} {r.Count}"));
        Assert.Equal(["Bench Press 82.5 kg × 6", "Barbell Row 70 kg × 8", "Romanian Deadlift 100 kg × 8"],
            image.Prs.Select(p => $"{p.Exercise} {p.Value}"));
        Assert.Null(image.MorePrsText);
        Assert.Equal("Once a day · helper muscles count half · no warm-ups", image.Footer);
        Assert.Equal("GainStreak-week-2026-11-23.png", image.FileName);
    }

    [Fact] public void ThePlainVersion_HasTheDayStrip()
    {
        RecapDay Day(int i, WeekChipKind kind, bool workout = false) => new(Mon.AddDays(i), kind, false, workout, false);
        var image = RecapShareImage.From(Week(Mon, new WeekRing(3, 4, 1), prs: ThreePrs, days:
            [Day(0, WeekChipKind.Done, true), Day(1, WeekChipKind.MadeUp, true), Day(2, WeekChipKind.Missed), Day(3, WeekChipKind.Done, true),
             Day(4, WeekChipKind.Vacation), Day(5, WeekChipKind.Rest, true), Day(6, WeekChipKind.Rest)]), withMap: false);
        Assert.False(image.WithMap);
        Assert.Equal(("3/4", "WORKOUTS"), (image.RingText, image.RingCaption));
        Assert.Equal("MTWTFSS", string.Concat(image.Days.Select(d => d.Letter)));
        Assert.Equal([RecapShareDayLook.Done, RecapShareDayLook.Done, RecapShareDayLook.Plain, RecapShareDayLook.Done,
            RecapShareDayLook.Vacation, RecapShareDayLook.Done, RecapShareDayLook.Plain], image.Days.Select(d => d.Look));
        Assert.Equal("Warm-ups not counted", image.Footer);
    }

    [Fact] public void ThisWeek_ReadsSoFar()
    {
        var thisMonday = PointsCalculator.MondayOf(Today);
        var image = RecapShareImage.From(Week(thisMonday, new WeekRing(2, 4, 0)), withMap: false);
        Assert.True(image.IsSoFar);
        Assert.Equal(("WEEK · SO FAR", "SO FAR", "2 of 4 done so far"), (image.Kicker, image.RingCaption, image.Headline));
        Assert.Equal("VACATION", RecapShareImage.From(Week(Mon, new WeekRing(0, 0, 4)), false).RingCaption);
        Assert.Equal("1", RecapShareImage.From(Week(Mon, new WeekRing(4, 4, 0), prs: [ThreePrs[0]]), true).PrCountText);
        Assert.Equal("new PR", RecapShareImage.From(Week(Mon, new WeekRing(4, 4, 0), prs: [ThreePrs[0]]), true).PrLabel);
    }

    [Fact] public void LongLists_EndWithMore()
    {
        var five = Enumerable.Range(0, 5).Select(i => new RecapPr(i, $"Lift {i}", Mon, 50, 5)).ToList();
        var image = RecapShareImage.From(Week(Mon, new WeekRing(4, 4, 0), prs: five), true);
        Assert.Equal(3, image.Prs.Count);
        Assert.Equal("+ 2 more PRs", image.MorePrsText);
        var four = RecapShareImage.From(Week(Mon, new WeekRing(4, 4, 0), prs: five.Take(4).ToList()), true);
        Assert.Equal(4, four.Prs.Count);   // never "+ 1 more"
        Assert.Null(four.MorePrsText);

        // Six trained muscles all show; none trained, no rows
        var six = MuscleMap.Count(new[] { Muscle.Chest, Muscle.Back, Muscle.Quads, Muscle.Core, Muscle.Calves, Muscle.Glutes }
            .Select((m, i) => new MuscleSet(Mon, i, m, SetKind.Working)), Mon, Mon.AddDays(6));
        Assert.Equal(6, RecapShareImage.MuscleRowsOf(six).Count);
        Assert.DoesNotContain(RecapShareImage.MuscleRowsOf(six), r => r.Name.StartsWith('+'));
        Assert.Empty(RecapShareImage.MuscleRowsOf(MuscleMap.Count([], Mon, Mon.AddDays(6))));
        // Warm-ups don't count
        var warm = MuscleMap.Count([new MuscleSet(Mon, 1, Muscle.Chest, SetKind.Warmup)], Mon, Mon.AddDays(6));
        Assert.Empty(RecapShareImage.MuscleRowsOf(warm));
    }

    [Fact] public async Task ThePage_SharesTheImage()
    {
        var platform = new FakePlatform { HasRecap = true, HasBadges = true, CanShareImage = true };
        using var sp = AppServices.Create(localSocial: true, platform).BuildServiceProvider();
        var vm = sp.GetRequiredService<RecapViewModel>();
        RecapShareImage? drawn = null;
        vm.RenderImage = image => { drawn = image; return [1, 2, 3]; };
        vm.Apply(Week(Mon, new WeekRing(4, 4, 0), MockupMuscles(), prs: ThreePrs));
        Assert.True(vm.CanShareImage);
        Assert.Equal("Share recap", vm.ShareLabel);
        await vm.ShareCommand.ExecuteAsync(null);
        Assert.Equal(RecapViewModel.HasMuscleMap, drawn!.WithMap);
        var shared = Assert.Single(platform.SharedImages);
        Assert.Equal(("GainStreak-week-2026-11-23.png", (string?)null), (shared.FileName, shared.Text));
        Assert.Equal([1, 2, 3], shared.Png);
        Assert.Null(vm.Error);

        vm.Apply(Week(PointsCalculator.MondayOf(Today), new WeekRing(2, 4, 0)));
        Assert.Equal("Share so far", vm.ShareLabel);
        platform.FailToShareImage = true;
        await vm.ShareCommand.ExecuteAsync(null);
        Assert.Equal("Could not share your recap.", vm.Error);
        Assert.False(vm.IsSharing);
    }

    [Fact] public void WithoutImageSharing_NoShareButton()
    {
        using var sp = AppServices.Create(localSocial: true, new FakePlatform { HasRecap = true }).BuildServiceProvider();
        var vm = sp.GetRequiredService<RecapViewModel>();
        vm.Apply(Week(Mon, new WeekRing(4, 4, 0)));
        Assert.False(vm.CanShareImage);
        Assert.False(new RecapHomeCardViewModel(Week(Mon, new WeekRing(4, 4, 0)), () => { }, () => Task.CompletedTask).CanShare);
    }

    [Fact] public async Task TheHomeCard_SharesLastWeek()
    {
        var shared = new List<string>();
        var card = new RecapHomeCardViewModel(Week(Mon, new WeekRing(4, 4, 0), prs: ThreePrs), () => { }, () => Task.CompletedTask,
            (png, name) => { shared.Add(name); return Task.CompletedTask; }) { RenderImage = _ => [0] };
        Assert.True(card.CanShare);
        await card.ShareCommand.ExecuteAsync(null);
        Assert.Equal(["GainStreak-week-2026-11-23.png"], shared);
        Assert.Null(card.ShareError);

        var failing = new RecapHomeCardViewModel(Week(Mon, new WeekRing(4, 4, 0)), () => { }, () => Task.CompletedTask,
            (_, _) => throw new InvalidOperationException()) { RenderImage = _ => [0] };
        await failing.ShareCommand.ExecuteAsync(null);
        Assert.Equal("Could not share your recap.", failing.ShareError);
    }
}
