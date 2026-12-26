using System;
using System.IO;
using System.Linq;
using Celeste.Mod.WonderMods.StreakSessions;
using Xunit;

public sealed class StreakPlansTests : IDisposable
{
    readonly TempDir dir = new();
    readonly FakeGame game = new();
    readonly StreakPlans plans;

    static readonly StreakCategory Arb = new()
    {
        Id = "arb", Title = "All Red Berries", Sheet = "arb, asides",
        Segments =
        {
            new CategorySegment { Name = "Start", Chapter = "2A", Start = "Start" },
            new CategorySegment { Name = "Awake", Chapter = "2A", Start = "Awake" },
            new CategorySegment { Name = "Rescue", Chapter = "5A", Start = "Rescue" },
        },
        Routes = { new RouteChoice { Choice = "Mirror", Options = { ["Fast"] = new() { "Start" }, ["Safe"] = new() { "Awake" } } } },
    };
    static readonly StreakCategory Any = new() { Id = "any%", Title = "Any%", Segments = { new CategorySegment { Name = "Prologue", Chapter = "Prologue", Start = "Start" } } };

    public StreakPlansTests() => plans = Open();
    public void Dispose() => dir.Dispose();

    StreakPlans Open() => new(game, new[] { Arb, Any }, dir.File("plans"), dir.File("standards"), dir.File("export"));

    string PlanFile(string name) => dir.File("plans", name + ".yaml");

    void Write(string folder, string file, string text)
    {
        Directory.CreateDirectory(dir.File(folder));
        File.WriteAllText(dir.File(folder, file), text);
    }

    // a standards tab with one segment's times
    void Tab(string name, string segment, string gold, string pink) =>
        Write("standards", name + ".csv", $"Chapter,Checkpoint,Gold,Pink\n2A,{segment},{gold},{pink}\n");

    string[] Names => plans.Lists.Select(l => $"{l.Name} {l.Method}").ToArray();
    static string[] Played(StreakList list) => list.Segments.Select(s => s.Name).ToArray();

    [Fact]
    public void A_new_player_gets_a_plan_for_each_category_with_a_list_per_method()
    {
        plans.Read();
        Assert.Equal(new[] { "any% Streaks", "any% RankPass", "arb Streaks", "arb RankPass" }, Names);
        Assert.Equal(new[] { PlanFile("any%"), PlanFile("arb") }, Directory.GetFiles(dir.File("plans")).OrderBy(f => f, StringComparer.Ordinal));
        Assert.All(plans.Lists, l => Assert.Equal((null, PlanFile(l.Name)), (l.Error, l.Path)));
        Assert.Equal(new[] { "Start", "Rescue" }, Played(plans.Find("arb", PracticeMethod.Streaks)));
        Assert.True(File.Exists(dir.File("export", "arb.csv")) && File.Exists(dir.File("export", "any%.csv")));
        Assert.Null(plans.Find("arb 2", PracticeMethod.Streaks));
        Assert.Empty(game.Said());
    }

    [Fact]
    public void A_plan_that_cant_be_read_says_why_and_is_left_alone()
    {
        const string broken = "Category: [arb\nMethods:";
        Write("plans", "arb.yaml", broken);
        Write("plans", "other.yaml", "Category: chess\n");
        plans.Read();
        Assert.Equal(new[] { "any% Streaks", "any% RankPass", "arb Streaks", "arb RankPass", "other Streaks", "other RankPass" }, Names);
        Assert.All(plans.Lists.Where(l => l.Name == "arb"), l => Assert.True(l.Error.Length > 0 && l.All.Count == 0));
        Assert.Equal("Category: 'chess'", plans.Find("other", PracticeMethod.RankPass).Error);
        Assert.Equal(broken, File.ReadAllText(PlanFile("arb")));
        Assert.False(File.Exists(dir.File("export", "arb.csv")));

        Assert.Null(plans.Edit(plans.Find("arb", PracticeMethod.Streaks), plan => plan.Category = "arb"));
        Assert.Equal(broken, File.ReadAllText(PlanFile("arb")));

        File.WriteAllText(PlanFile("arb"), "Category: arb\n");   // put right by hand
        plans.Read();
        Assert.Null(plans.Find("arb", PracticeMethod.Streaks).Error);
    }

    [Fact]
    public void A_plan_under_any_name_is_enough_for_its_category()
    {
        Write("plans", "mine.yaml", "Category: arb\n");
        Write("plans", "Other.yaml", "Category: arb\nSegments:\n  Rescue: { Played: no }\n");
        plans.Read();
        Assert.Equal(new[] { "any%", "mine", "Other" }, plans.Lists.Select(l => l.Name).Distinct());
        Assert.False(File.Exists(PlanFile("arb")));
        Assert.Equal(new[] { "Start" }, Played(plans.Find("Other", PracticeMethod.Streaks)));
        Assert.Equal(new[] { "Start", "Rescue" }, Played(plans.Find("mine", PracticeMethod.Streaks)));
    }

    [Fact]
    public void Goals_come_from_the_rank_sheets_as_they_are_now()
    {
        Write("plans", "arb.yaml", "Category: arb\nMethods:\n  Rank pass: { Goal: Pink }\n");
        long? Goal(PracticeMethod method) => plans.Find("arb", method).Find("Start").GoalTicks;

        plans.Read();
        Assert.Null(Goal(PracticeMethod.RankPass));   // no sheet yet

        Tab("asides", "Start", "0:58.000", "1:04.000");
        plans.Read();
        Assert.Equal(StreakTime.Parse("1:04"), Goal(PracticeMethod.RankPass));
        Assert.Null(Goal(PracticeMethod.Streaks));    // it has no goal
        Assert.Equal("Pink", plans.Find("arb", PracticeMethod.Streaks).Find("Start").RankOf(StreakTime.Parse("1:04").Value));

        Tab("asides", "Start", "0:58.000", "1:03.000");
        File.SetLastWriteTimeUtc(dir.File("standards", "asides.csv"), DateTime.UtcNow.AddMinutes(1));
        plans.Read();
        Assert.Equal(StreakTime.Parse("1:03"), Goal(PracticeMethod.RankPass));
    }

    [Fact]
    public void An_edit_is_written_and_changes_both_methods_lists()
    {
        plans.Read();
        var (any, before) = (plans.Find("any%", PracticeMethod.Streaks), plans.Find("arb", PracticeMethod.RankPass));
        File.AppendAllText(PlanFile("arb"), "Segments:\n  Rescue: { Played: no }\n");   // by hand, since it was read

        var fresh = plans.Edit(before, plan => plan.Segment("Awake").Played = "yes");
        Assert.Same(fresh, plans.Find("arb", PracticeMethod.RankPass));
        Assert.NotSame(before, fresh);
        Assert.Equal(new[] { "Start", "Awake" }, Played(fresh));
        Assert.Equal(new[] { "Start", "Awake" }, Played(plans.Find("arb", PracticeMethod.Streaks)));
        Assert.Same(any, plans.Find("any%", PracticeMethod.Streaks));
        Assert.Equal(new[] { "any% Streaks", "any% RankPass", "arb Streaks", "arb RankPass" }, Names);

        var again = Open();
        again.Read();
        Assert.Equal(new[] { "Start", "Awake" }, Played(again.Find("arb", PracticeMethod.Streaks)));
        Assert.Empty(game.Said());
    }

    [Fact]
    public void A_rank_goal_without_standards_is_said()
    {
        plans.Read();
        var list = plans.Edit(plans.Find("arb", PracticeMethod.RankPass), plan => plan.Method(PracticeMethod.RankPass).Goal = "Pink");
        Assert.Equal(new[] { StreakText.T("SAY_NO_STANDARDS", "All Red Berries") }, game.Said());
        Tab("arb", "Start", "0:58.000", "1:04.000");
        plans.Edit(list, plan => plan.Method(PracticeMethod.RankPass).Goal = "Gold");
        Assert.Empty(game.Said());
        Assert.Equal(StreakTime.Parse("0:58"), plans.Find("arb", PracticeMethod.RankPass).Find("Start").GoalTicks);
    }

    [Fact]
    public void An_edit_that_cant_be_written_changes_nothing()
    {
        plans.Read();
        var list = plans.Find("arb", PracticeMethod.Streaks);
        File.Delete(PlanFile("arb"));
        Assert.Null(plans.Edit(list, plan => plan.Segment("Rescue").Played = "no"));
        Assert.Equal(new[] { StreakText.T("SAY_FILE_ERROR", "arb.yaml") }, game.Said());
        Assert.Same(list, plans.Find("arb", PracticeMethod.Streaks));
        Assert.Null(plans.Edit(null, _ => { }));
    }

    [Fact]
    public void Picking_a_route_switches_its_segments_back_to_following_it()
    {
        plans.Read();
        StreakList Now() => plans.Find("arb", PracticeMethod.Streaks);
        plans.SetPlayed(Now(), "Start", false);
        plans.SetPlayed(Now(), "Rescue", false);
        Assert.Empty(Played(Now()));
        plans.PickRoute(Now(), Now().Routes[0].Choice, "Safe");
        Assert.Equal(new[] { "Awake" }, Played(Now()));
        plans.PickRoute(Now(), Now().Routes[0].Choice, "Fast");
        Assert.Equal(new[] { "Start" }, Played(Now()));      // no longer switched off by itself
    }

    [Fact]
    public void An_edit_drops_route_picks_the_category_no_longer_has()
    {
        Write("plans", "arb.yaml", "Category: arb\nRoutes:\n  Mirror: Safe\n  Gone: Fast\n");
        plans.Read();
        Assert.Equal(new[] { "Routes: Gone" }, plans.Find("arb", PracticeMethod.Streaks).Problems);
        var list = plans.Edit(plans.Find("arb", PracticeMethod.Streaks), plan => plan.Method(PracticeMethod.Streaks).Target = 5);
        Assert.Empty(list.Problems);
        Assert.Equal(new[] { "Mirror" }, StreakPlan.Load(PlanFile("arb")).Routes.Keys);
    }

    [Fact]
    public void A_folder_that_cant_be_used_is_said_and_leaves_no_lists()
    {
        File.WriteAllText(dir.File("plans"), "a file where the folder should be");
        plans.Read();
        Assert.Empty(plans.Lists);
        Assert.Equal(new[] { StreakText.T("SAY_FILE_ERROR", "plans") }, game.Said());
    }
}
