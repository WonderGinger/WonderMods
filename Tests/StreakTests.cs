using System.Collections.Generic;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Celeste.Mod.WonderMods.StreakSessions;
using Xunit;
using static Fixture;

static class Fixture
{
    public static readonly DateTime T0 = new(2027, 1, 4, 18, 0, 0);
    public static long Ticks(string time) => StreakTime.Parse(time).Value;
}

/// A new temp folder, deleted when disposed.
sealed class TempDir : IDisposable
{
    public readonly string Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "streaks-" + Guid.NewGuid().ToString("N"));
    public TempDir() => Directory.CreateDirectory(Path);
    public string File(params string[] parts) => System.IO.Path.Combine(new[] { Path }.Concat(parts).ToArray());
    public void Dispose() { if (Directory.Exists(Path)) Directory.Delete(Path, true); }
}

public class StreakTimeTests
{
    [Theory]
    [InlineData("2:08.000", 128.0)]
    [InlineData("56.5", 56.5)]
    [InlineData("0:56", 56.0)]
    [InlineData("1:02:03.000", 3723.0)]
    [InlineData(" 0:07.500 ", 7.5)]
    public void Parses_times(string text, double seconds) =>
        Assert.Equal(TimeSpan.FromSeconds(seconds).Ticks, StreakTime.Parse(text));

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("abc")]
    [InlineData("1:-2")]
    public void Anything_else_is_not_a_time(string text) => Assert.Null(StreakTime.Parse(text));

    [Fact]
    public void Formats_times_and_clocks()
    {
        Assert.Equal("2:08.000", StreakTime.Format(StreakTime.Parse("2:08").Value));
        Assert.Equal("0:07.500", StreakTime.Format(StreakTime.Parse("7.5").Value));
        Assert.Equal("7.500", StreakTime.Short(StreakTime.Parse("7.5").Value));
        Assert.Equal("2:08.000", StreakTime.Short(StreakTime.Parse("2:08").Value));
        Assert.Equal("27:14", StreakTime.Clock(TimeSpan.FromSeconds(27 * 60 + 14)));
        Assert.Equal("1:02:05", StreakTime.Clock(TimeSpan.FromSeconds(3725)));
        Assert.Equal(55_080_000, StreakTime.Seconds(5.508));
    }
}

public class StreakListTests
{
    const string Category = @"Id: arb
Title: All Red Berries
Defaults: {Target: 3, TimeLimit: 24x goal}
Sheet: arb, asides
Routes:
- Choice: Golden Ridge
  Options:
    Old Trail and Cliff Face: [Old Trail, Cliff Face]
    Return to map: [Old Trail (to RTM)]
  Default: Old Trail and Cliff Face
Segments:
- Name: Start to Heart
  Chapter: 1A
  Start: Start
  Timer: current room
- Name: Chasm-2
  Chapter: 1A
  Start: Chasm
  Played: no
- Name: Old Trail
  Chapter: 4A
  Start: Old Trail
  StartRoom: 'b-08'
  Timer: next room
  Rooms: 8
  Quicksave: 4a-old-trail
- Name: Cliff Face
  Chapter: 4A
  Start: Cliff Face
- Name: Old Trail (to RTM)
  Chapter: 4A
  Start: Old Trail
- Name: 7a Start
  Chapter: 7A
  StartRoom: 'a-00'
  Offset: 5.508 s
  Limit: 6 min
  Rooms: end point
  Timer: current room
";

    static StreakList Make(string plan = "", string name = "arb", PracticeMethod method = PracticeMethod.Streaks) =>
        StreakLists.Resolve(StreakCategory.Parse(Category), StreakPlan.Parse("Category: arb\n" + plan), name, method);

    static string[] Played(StreakList list) => list.Segments.Select(c => c.Name).ToArray();

    [Fact]
    public void Values_say_their_units()
    {
        Assert.Equal(24, StreakValues.Times("24x goal"));
        Assert.Equal(24, StreakValues.Times("24x"));
        Assert.Equal(24, StreakValues.Times("24"));
        Assert.Equal(0, StreakValues.Times("none"));
        Assert.Null(StreakValues.Times("lots"));
        Assert.Equal("24x goal", StreakValues.TimesText(24));
        Assert.Equal("none", StreakValues.TimesText(0));
        Assert.Equal(6, StreakValues.Minutes("6 min"));
        Assert.Null(StreakValues.Minutes("6.5 min"));
        Assert.Equal(1.581, StreakValues.Seconds("1.581 s"));
        Assert.Equal(0, StreakValues.Rooms("end point"));
        Assert.Equal(8, StreakValues.Rooms("8"));
        Assert.Null(StreakValues.Rooms("100"));                            // SpeedrunTool's most is 99
        Assert.Equal("end point", StreakValues.RoomsText(0));
        Assert.Equal((true, false), (StreakValues.YesNo("yes").Value, StreakValues.YesNo("Off").Value));
    }

    [Fact]
    public void A_plan_without_choices_plays_the_category_as_shipped()
    {
        var list = Make();
        Assert.Equal(new[] { "Start to Heart", "Old Trail", "Cliff Face", "7a Start" }, Played(list));
        Assert.Equal(6, list.All.Count);
        Assert.Equal((3, 24.0, "All Red Berries"), (list.Target, list.LimitTimes, list.DisplayName));
        Assert.Equal(new[] { "arb", "asides" }, list.SheetNames);
        var seven = list.Find("7a Start");
        Assert.Equal((5.508, 6), (seven.Offset, seven.Limit.Value));
        Assert.Equal(new RoomTimer(SegmentTimer.CurrentRoom, 0), seven.RoomTimer);
        Assert.Equal(("4a-old-trail", "b-08"), (list.Find("Old Trail").ShippedQuicksave, list.Find("Old Trail").StartRoom));
        Assert.Empty(list.Problems);
    }

    [Fact]
    public void A_plans_choices_change_settings_routes_and_single_segments()
    {
        var list = Make(@"Methods:
  Streaks: { Goal: Pink, Target: 5, TimeLimit: 30x goal, Shuffle: off, ClockStarts: right away }
Routes:
  Golden Ridge: Return to map
Segments:
  Chasm-2: { Played: yes }
  Cliff Face: { Played: yes }
  Start to Heart: { Goal: '0:56.000' }
", "second");
        Assert.Equal(new[] { "Start to Heart", "Chasm-2", "Cliff Face", "Old Trail (to RTM)", "7a Start" }, Played(list));
        Assert.Equal((5, 30.0, "Pink", false, true), (list.Target, list.LimitTimes, list.DefaultRank, list.Shuffle, list.ClockRightAway));
        Assert.Equal("0:56.000", list.Find("Start to Heart").Goal);
        Assert.Equal("All Red Berries (second)", list.DisplayName);   // another plan of the category
    }

    [Fact]
    public void The_players_own_setup_replaces_the_shipped_one()
    {
        var list = Make("Segments:\n  Old Trail: { Timer: current room, Rooms: '7', StartRoom: b-07, Quicksave: streaks/arb/Old Trail }\n");
        var mine = list.Find("Old Trail");
        Assert.Equal((new RoomTimer(SegmentTimer.CurrentRoom, 7), "b-07", "streaks/arb/Old Trail", ""), (mine.RoomTimer, mine.StartRoom, mine.Quicksave, mine.ShippedQuicksave));
        var roomOnly = Make("Segments:\n  Old Trail: { StartRoom: b-07 }\n").Find("Old Trail");
        Assert.Equal(("", 8), (roomOnly.ShippedQuicksave, roomOnly.Rooms.Value));   // the shipped quicksave starts elsewhere
        var quicksaveOnly = Make("Segments:\n  Old Trail: { Quicksave: mine }\n").Find("Old Trail");
        Assert.Equal(("mine", ""), (quicksaveOnly.StartQuicksave, quicksaveOnly.StartRoom));   // any room
    }

    [Fact]
    public void What_a_plan_says_that_isnt_understood_is_listed_and_left_out()
    {
        var list = Make(@"Taget: 5
Goal: Pink
Methods:
  Streaks: { TimeLimit: lots }
  rank pass: { Target: 2, Goal: Pnk }
  Drills: { Target: 1 }
Routes:
  Golden Ridge: Nowhere
  Summit: Somewhere
Segments:
  Shrine: { Played: yes }
  Chasm-2: { Played: maybe, Goal: '1:00' , Colour: red }
  Old Trail: { Timer: this room, Rooms: many }
");
        Assert.Equal(new[] { "Taget", "Goal", "rank pass: Target", "Methods: Drills", "Chasm-2: Colour", "Streaks: TimeLimit 'lots'", "rank pass: Goal 'Pnk'", "Chasm-2: Played 'maybe'", "Old Trail: Timer 'this room'", "Old Trail: Rooms 'many'", "Golden Ridge: 'Nowhere'", "Routes: Summit", "Segments: Shrine" }, list.Problems);
        Assert.Equal(new[] { "Start to Heart", "Old Trail", "Cliff Face", "7a Start" }, Played(list));   // the defaults instead
        Assert.Equal(24, list.LimitTimes);
        Assert.Equal(Make("").Find("Old Trail").RoomTimer, list.Find("Old Trail").RoomTimer);
    }

    [Fact]
    public void A_plan_written_by_the_game_reads_back_with_what_was_typed_in_it()
    {
        var plan = StreakPlan.Parse("Category: arb\n# a comment\nSegments:\n  Start to Heart: { Goal: '0:56.000' }\n");
        plan.Method(PracticeMethod.Streaks).Target = 4;
        plan.Method(PracticeMethod.Streaks).TimeLimit = StreakValues.TimesText(27);
        plan.Method(PracticeMethod.RankPass);                               // nothing set: left out
        plan.Routes["Golden Ridge"] = "Return to map";
        plan.Segment("Old Trail").Rooms = StreakValues.RoomsText(0);
        plan.Segment("Cliff Face");                                        // nothing set: left out
        string text = plan.Write();
        Assert.StartsWith(StreakPlan.Header, text);
        var back = StreakPlan.Parse(text);
        Assert.Equal(("arb", 4, "27x goal", "Return to map"), (back.Category, back.Methods["Streaks"].Target.Value, back.Methods["Streaks"].TimeLimit, back.Routes["Golden Ridge"]));
        Assert.Equal(("0:56.000", "end point"), (back.Segments["Start to Heart"].Goal, back.Segments["Old Trail"].Rooms));
        Assert.False(back.Segments.ContainsKey("Cliff Face"));
        Assert.Single(back.Methods);
        Assert.Empty(back.Problems);
        Assert.DoesNotContain("Shuffle", text);                              // only what was chosen
    }

    [Fact]
    public void The_export_lists_every_segment_with_its_chapter_and_whether_its_played()
    {
        var lines = StreakLog.Export(Make()).TrimEnd().Split('\n');
        Assert.Equal("segment,chapter,played,sheet,category,setup,timer,rooms,start_room,quicksave", lines[0]);
        Assert.Equal("Chasm-2,1A,no,\"arb, asides\",arb,shipped,,,,", lines[2]);
        Assert.Equal("Old Trail,4A,yes,\"arb, asides\",arb,shipped,next room,8,b-08,4a-old-trail", lines[3]);
        Assert.Equal(7, lines.Length);
        var own = StreakLog.Export(Make("Segments:\n  Old Trail: { Timer: next room, Rooms: '9', StartRoom: b-08, Quicksave: streaks/arb/Old Trail }\n")).Split('\n');
        Assert.Equal("Old Trail,4A,yes,\"arb, asides\",arb,own,next room,9,b-08,streaks/arb/Old Trail", own[3]);
        var timerOnly = StreakLog.Export(Make("Segments:\n  Old Trail: { Timer: current room }\n")).Split('\n');
        Assert.Equal("Old Trail,4A,yes,\"arb, asides\",arb,own,current room,8,b-08,4a-old-trail", timerOnly[3]);   // still the shipped start
    }

    [Fact]
    public void Time_limits_are_the_goal_times_the_list_s_limit_rounded_down_to_minutes()
    {
        var mess = new StreakSegment { Goal = "2:08.000" };
        Assert.Equal(51, mess.LimitMinutes(24));                            // 128 × 24 / 60 = 51.2
        Assert.Equal(3, new StreakSegment { Goal = "0:07.500" }.LimitMinutes(24)); // exactly 3, no float error
        Assert.Equal(64, mess.LimitMinutes(30));
        Assert.Null(mess.LimitMinutes(0));                                  // no limit
        Assert.Equal(6, new StreakSegment { Goal = "2:08.000", Limit = 6 }.LimitMinutes(24));   // its own
        Assert.Null(new StreakSegment().LimitMinutes(24));               // no goal
    }

    [Fact]
    public void A_shuffle_puts_every_segment_in_the_order_played_or_not()
    {
        var list = Make();
        var round = StreakRound.New(list, true, T0, new Random(3));
        Assert.Equal(6, round.Order.Count);
        Assert.Equal(Played(list).OrderBy(n => n), round.Ordered(list).Select(c => c.Name).OrderBy(n => n));
    }

    static StreakCategory Shipped(string name)
    {
        using var s = typeof(StreakListTests).Assembly.GetManifestResourceStream("StreakCategories." + name);
        Assert.NotNull(s);
        return StreakCategory.Parse(new StreamReader(s).ReadToEnd());
    }

    [Fact]
    public void The_shipped_categories_are_sound()
    {
        var quicksaves = typeof(StreakListTests).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("StreakQuicksaves."))
            .Select(n => Path.GetFileNameWithoutExtension(n["StreakQuicksaves.".Length..])).ToList();
        foreach (string name in new[] { "arb.yaml", "any%.yaml" })
        {
            var category = Shipped(name);
            Assert.Empty(category.Problems(quicksaves));
            var list = StreakLists.Resolve(category, new StreakPlan { Category = category.Id }, category.Id);
            Assert.Empty(list.Problems);
            // nothing is set up in game: every segment has to ship with its start and its room timer
            Assert.Empty(list.All.Where(c => c.RoomTimer == null || c.StartRoom == "" || c.ShippedQuicksave == "").Select(c => c.Name));
        }
        Assert.All(new[] { "arb.yaml", "any%.yaml" }.SelectMany(f => Shipped(f).Segments), s => Assert.Matches("^(Prologue|[1-9]A|[1-8][BC])$", s.Chapter));
        Assert.Equal((38, 34), (StreakLists.Resolve(Shipped("arb.yaml"), new StreakPlan(), "arb").Segments.Count,
            StreakLists.Resolve(Shipped("any%.yaml"), new StreakPlan(), "any%").Segments.Count));
    }

    [Fact]
    public void The_check_finds_what_would_go_wrong()
    {
        var bad = StreakCategory.Parse(Category.Replace("Rooms: 8", "Rooms: eight").Replace("[Old Trail (to RTM)]", "[Old Trial (to RTM)]")
            + "- Name: Cliff Face\n  Chapter: 4A\n");
        var problems = bad.Problems(new List<string>());
        Assert.Contains("arb: Cliff Face twice", problems);
        Assert.Contains("arb: Old Trail: Rooms 'eight'", problems);
        Assert.Contains("arb: Golden Ridge: Return to map: no segment 'Old Trial (to RTM)'", problems);
        Assert.Contains("arb: Old Trail: no shipped quicksave '4a-old-trail'", problems);
        Assert.Contains("arb: Cliff Face: no Start or StartRoom", problems);
    }

    [Fact]
    public void A_route_choice_without_a_sound_default_plays_its_first_option()
    {
        foreach (string replacement in new[] { "", "  Default: Nowhere" })
        {
            var category = StreakCategory.Parse(Category.Replace("  Default: Old Trail and Cliff Face", replacement));
            var list = StreakLists.Resolve(category, new StreakPlan { Category = "arb" }, "arb");
            Assert.Equal("Old Trail and Cliff Face", list.Routes[0].Picked);
            Assert.Contains("Old Trail", Played(list));
            Assert.Equal(replacement.Length > 0, category.Problems(new List<string> { "4a-old-trail" }).Any(p => p.Contains("Default")));
        }
    }

    [Fact]
    public void A_route_choices_default_is_played_wherever_it_is_in_the_file()
    {
        var category = StreakCategory.Parse(Category.Replace("  Default: Old Trail and Cliff Face", "  Default: Return to map"));
        Assert.Equal("Return to map", StreakLists.Resolve(category, new StreakPlan { Category = "arb" }, "arb").Routes[0].Picked);
    }

    [Fact]
    public void A_misspelled_rank_is_listed()
    {
        Assert.Equal(new[] { "Streaks: Goal 'Pnk'", "Old Trail: Goal 'Prple 2'" },
            Make("Methods:\n  Streaks: { Goal: Pnk }\nSegments:\n  Old Trail: { Goal: Prple 2 }\n").Problems);
        Assert.Empty(Make("Methods:\n  Streaks: { Goal: purple 1 }\nSegments:\n  Old Trail: { Goal: WR }\n").Problems);
        Assert.Empty(Make("Methods:\n  Streaks: { Goal: Custom }\n").Problems);
    }

    [Fact]
    public void A_rank_pass_shares_segments_and_setups_and_has_its_own_rule()
    {
        const string plan = @"Methods:
  Streaks: { Goal: Indigo 3, Target: 5, Shuffle: off }
  Rank pass: { Goal: Pink }
Routes:
  Golden Ridge: Return to map
Segments:
  Chasm-2: { Played: yes, StartRoom: '9' }
";
        StreakList streaks = Make(plan), pass = Make(plan, method: PracticeMethod.RankPass);
        Assert.Equal(Played(streaks), Played(pass));
        Assert.Equal("9", pass.Find("Chasm-2").StartRoom);
        Assert.Equal((5, "Indigo 3", false), (streaks.Target, streaks.DefaultRank, streaks.Shuffle));
        Assert.Equal((1, "Pink", false, true), (pass.Target, pass.DefaultRank, pass.Shuffle, pass.ClockRightAway));   // in the file's order unless told
        Assert.Null(pass.Find("7a Start").LimitMinutes(pass.LimitTimes));   // not even the segment's own 6 min
        Assert.Equal(6, streaks.Find("7a Start").LimitMinutes(streaks.LimitTimes));
        Assert.NotEqual(streaks.RoundKey, pass.RoundKey);
    }

    [Fact]
    public void Picks_the_category_no_longer_has_are_dropped_and_setups_kept()
    {
        var plan = StreakPlan.Parse("Category: arb\nRoutes: { Golden Ridge: Old name, Summit: Gone }\nSegments:\n  Gone: { StartRoom: a-00 }\n");
        plan.DropStaleRoutes(StreakCategory.Parse(Category));
        Assert.Empty(plan.Routes);
        Assert.True(plan.Segments.ContainsKey("Gone"));
        plan.Routes["Golden Ridge"] = "Return to map";
        plan.DropStaleRoutes(StreakCategory.Parse(Category));
        Assert.Single(plan.Routes);
    }

    [Fact]
    public void A_field_written_without_a_value_is_empty() =>
        Assert.Equal("", StreakCategory.Parse(Category.Replace("Start: Chasm", "Start: Chasm\n  StartRoom:")).Segments.First(s => s.Name == "Chasm-2").StartRoom);
}

public class StreakSessionTests
{
    [Fact]
    public void A_clock_change_isnt_time_played()
    {
        var before = new DateTimeOffset(2027, 3, 14, 1, 50, 0, TimeSpan.FromHours(-8));
        var s = new StreakSession { RunningSince = before.UtcDateTime };
        Assert.Equal(20, s.Played(before.AddMinutes(20).UtcDateTime).TotalMinutes);
        Assert.Equal(20, s.Played(before.AddMinutes(20).LocalDateTime).TotalMinutes);   // local times, as the game passes them
    }

    [Theory]
    [InlineData(PracticeMethod.Streaks, 2, 5)]
    [InlineData(PracticeMethod.RankPass, 1, 2)]
    public void Tries_count_the_runs_up_to_the_pass(PracticeMethod method, int target, int toPass)
    {
        var s = new StreakSession { Method = method, Target = target, GoalTicks = Ticks("60"), Started = T0 };
        s.Run(false, 0, T0);
        Assert.Equal(1, s.Finish(T0).Tries);              // not passed: all of them
        s.Run(true, Ticks("59"), T0);
        if (method == PracticeMethod.Streaks) { s.Run(true, Ticks("61"), T0); s.Run(true, Ticks("59"), T0); s.Run(true, Ticks("59"), T0); }
        Assert.True(s.Reached);
        s.Run(false, 0, T0);
        s.Run(true, Ticks("58"), T0);
        Assert.Equal(toPass, s.Finish(T0).Tries);         // later runs don't add to them
        s.Undo();
        s.Undo();
        Assert.Equal(toPass, s.Finish(T0).Tries);
        s.Undo();                                         // the pass itself
        Assert.Equal(toPass - 1, s.Finish(T0).Tries);
    }

    [Fact]
    public void A_rank_pass_ends_with_the_first_run_at_the_goal_and_keeps_the_best_one()
    {
        var list = new StreakList { Name = "arb", Method = PracticeMethod.RankPass, Target = 1, LimitTimes = 0, ClockRightAway = true };
        list.Segments.Add(new StreakSegment { Name = "a", Goal = "1:00.000", Offset = 2 });
        var s = StreakSession.Start(list, list.Segments[0], "r", T0);
        s.Begin(T0);
        Assert.False(s.Run(true, Ticks("60"), T0.AddMinutes(1)));                // 62 s with the offset
        Assert.False(s.Run(false, 0, T0.AddMinutes(2)));                       // reset
        Assert.False(s.Run(true, Ticks("59"), T0.AddMinutes(3)));
        Assert.Equal((3, Ticks("61"), false), (s.Runs, s.BestRun.Value, s.Reached));
        var failed = s.Finish(T0.AddMinutes(3));
        Assert.Equal((PracticeMethod.RankPass, "fail", Ticks("61")), (failed.Method, failed.Result, failed.BestRun.Value));
        Assert.True(s.Run(true, Ticks("57.5"), T0.AddMinutes(4)));
        Assert.True(s.Reached);
        Assert.Equal(("pass", 4.0), (s.Finish(T0.AddMinutes(9)).Result, s.Finish(T0.AddMinutes(9)).Minutes));   // to the pass, not the end
        s.Undo();
        Assert.Equal((Ticks("61"), false), (s.BestRun.Value, s.Reached));
    }

    static readonly long Goal = StreakTime.Parse("2:08.000").Value;

    static StreakSession Huge(double multiplier = 0.4, int target = 3, double offset = 0)
    {
        var list = new StreakList { Name = "arb", LimitTimes = multiplier * 60, Target = target };
        list.Segments.Add(new StreakSegment { Name = "huge mess", Goal = "2:08.000", Offset = offset });
        return StreakSession.Start(list, list.Segments[0], "2027-01-04 17:00", T0);
    }

    [Fact]
    public void A_completed_run_at_or_under_goal_counts_and_anything_else_resets()
    {
        var s = Huge();
        Assert.True(s.Run(true, Goal, T0.AddMinutes(1)));        // exactly the goal counts
        Assert.True(s.Run(true, Goal - 1, T0.AddMinutes(2)));
        Assert.Equal(2, s.Streak);
        Assert.False(s.Run(true, Goal + StreakTime.FrameTicks, T0.AddMinutes(3)));   // one frame over
        Assert.Equal(0, s.Streak);
        Assert.True(s.Run(true, Goal - 5, T0.AddMinutes(4)));
        Assert.False(s.Run(false, 0, T0.AddMinutes(5)));          // not finished
        Assert.Equal((0, 2), (s.Streak, s.Best));
    }

    [Fact]
    public void The_offset_is_added_to_the_room_time()
    {
        var s = Huge(offset: 5.508);
        Assert.False(s.Run(true, Goal - StreakTime.Seconds(5), T0));   // 5 s under, but 5.508 s are added
        Assert.True(s.Run(true, Goal - StreakTime.Seconds(6), T0));
    }

    [Fact]
    public void The_clock_starts_at_the_first_successful_run()
    {
        var s = Huge();
        s.Run(false, 0, T0.AddMinutes(10));                       // warm-up: no clock yet
        s.Run(true, Goal + 1, T0.AddMinutes(12));
        Assert.Null(s.ClockAt);
        Assert.Equal(TimeSpan.FromMinutes(51), s.Left(T0.AddMinutes(30)));
        s.Run(true, Goal, T0.AddMinutes(15));
        Assert.Equal(TimeSpan.FromMinutes(5).Ticks, s.ClockAt);   // of time played
        Assert.Equal(TimeSpan.FromMinutes(41), s.Left(T0.AddMinutes(25)));
    }

    [Fact]
    public void Reaching_the_target_in_time_is_a_pass()
    {
        var s = Huge();
        for (int i = 1; i <= 3; i++) s.Run(true, Goal, T0.AddMinutes(10 * i));
        Assert.True(s.Reached);
        var r = s.Finish(T0.AddMinutes(40));
        Assert.True(r.Passed);
        Assert.Equal(("pass", ""), (r.Result, r.Reasons));
        Assert.Equal(20, r.Minutes);                               // from the first successful run to the third
        Assert.Equal((3, 3, 51), (r.Best, r.Target, r.LimitMinutes.Value));
    }

    [Fact]
    public void Over_the_limit_the_session_stays_open_but_fails()
    {
        var s = Huge(multiplier: 0.1);                             // 12 minutes
        s.Run(true, Goal, T0);
        Assert.False(s.OverTime(T0.AddMinutes(12)));
        Assert.True(s.OverTime(T0.AddMinutes(13)));
        Assert.True(s.Left(T0.AddMinutes(13)) < TimeSpan.Zero);
        s.Run(true, Goal, T0.AddMinutes(14));
        s.Run(true, Goal, T0.AddMinutes(15));                      // the target, but late
        var r = s.Finish(T0.AddMinutes(16));
        Assert.True(r.ReachedTarget);
        Assert.Equal(("fail", "over time limit"), (r.Result, r.Reasons));
    }

    [Fact]
    public void Ending_below_the_target_fails_and_can_have_both_reasons()
    {
        var s = Huge(multiplier: 0.1);
        s.Run(true, Goal, T0);
        Assert.Equal("streak below target", s.Finish(T0.AddMinutes(5)).Reasons);
        Assert.Equal("over time limit; streak below target", s.Finish(T0.AddMinutes(20)).Reasons);
        Assert.Equal("streak below target", Huge().Finish(T0).Reasons);   // never started the clock
    }

    [Fact]
    public void No_limit_never_goes_over_time()
    {
        var s = Huge(multiplier: 0);
        s.Run(true, Goal, T0);
        Assert.Null(s.Left(T0.AddHours(5)));
        Assert.False(s.OverTime(T0.AddHours(5)));
    }

    [Fact]
    public void The_hotkeys_count_and_undo()
    {
        var s = Huge();
        s.Add(T0);
        s.Add(T0.AddMinutes(1));
        s.Reset(T0.AddMinutes(2));
        Assert.Equal((0, 2), (s.Streak, s.Best));
        Assert.True(s.Undo());
        Assert.Equal(2, s.Streak);
        Assert.True(s.Undo());
        Assert.True(s.Undo());
        Assert.Equal((0, 0), (s.Streak, s.Best));
        Assert.Null(s.ClockAt);                                    // undone back to before the first success
        Assert.False(s.Undo());
    }

    [Fact]
    public void The_clock_can_start_right_away()
    {
        var s = Huge();
        s.ClockRightAway = true;
        s.Begin(T0);                                               // the savestate
        s.Begin(T0.AddMinutes(1));                                 // another one changes nothing
        s.Run(false, 0, T0.AddMinutes(5));
        Assert.Equal(TimeSpan.FromMinutes(46), s.Left(T0.AddMinutes(5)));
        s.Add(T0.AddMinutes(6));
        Assert.Equal(TimeSpan.FromMinutes(6), s.Elapsed(T0.AddMinutes(6)));
    }

    [Fact]
    public void A_pause_stops_the_clock_and_keeps_the_streak()
    {
        var s = Huge();
        s.Begin(T0);
        s.Add(T0.AddMinutes(10));
        s.Pause(PauseReason.Player, T0.AddMinutes(15));
        Assert.False(s.Counting);
        Assert.Equal(TimeSpan.FromMinutes(5), s.Elapsed(T0.AddHours(9)));
        s.Continue(T0.AddHours(10));
        Assert.Equal((1, 1), (s.Streak, s.Best));
        s.Add(T0.AddHours(10).AddMinutes(1));
        s.Add(T0.AddHours(10).AddMinutes(2));
        var r = s.Finish(T0.AddHours(10).AddMinutes(4));
        Assert.True(r.Passed);
        Assert.Equal((7.0, 17.0), (r.Minutes, r.Played.Value));                // waiting after the pass isn't played
        s.Reset(T0.AddHours(10).AddMinutes(6));
        Assert.Equal(21, s.Finish(T0.AddHours(10).AddMinutes(30)).Played);      // a run after it is
    }

    [Fact]
    public void Leaving_resets_the_streak_and_keeps_the_best_and_the_time()
    {
        var s = Huge();
        s.Add(T0);
        s.Add(T0.AddMinutes(1));
        s.Pause(PauseReason.Player, T0.AddMinutes(2));
        s.Pause(PauseReason.Left, T0.AddMinutes(30));              // left while paused
        s.Continue(T0.AddDays(1));
        Assert.Equal((0, 2), (s.Streak, s.Best));
        Assert.Equal(TimeSpan.FromMinutes(3), s.Elapsed(T0.AddDays(1).AddMinutes(1)));
        Assert.False(s.Undo());
    }

    [Fact]
    public void What_is_wrong_pauses_it_until_put_right()
    {
        var s = Huge();
        s.Add(T0);
        Assert.False(s.Check(PauseReason.None, T0));
        Assert.True(s.Check(PauseReason.RoomTimer, T0.AddMinutes(1)));
        Assert.False(s.Check(PauseReason.RoomTimer, T0.AddMinutes(2)));
        Assert.True(s.Check(PauseReason.Room, T0.AddMinutes(3)));  // another reason
        Assert.True(s.Check(PauseReason.None, T0.AddMinutes(4)));
        Assert.True(s.Counting);
        Assert.Equal((1, TimeSpan.FromMinutes(2)), (s.Streak, s.Elapsed(T0.AddMinutes(5))));

        s.Pause(PauseReason.Player, T0.AddMinutes(5));
        Assert.False(s.Check(PauseReason.None, T0.AddMinutes(6)));   // the player's own pause waits for Continue
        Assert.False(s.Check(PauseReason.RoomTimer, T0.AddMinutes(6)));
        Assert.Equal(PauseReason.Player, s.Paused);
    }

    [Fact]
    public void No_time_is_played_before_the_savestate()
    {
        var s = Huge();
        Assert.Equal(TimeSpan.Zero, s.Played(T0.AddMinutes(5)));
        s.Pause(PauseReason.RoomTimer, T0.AddMinutes(6));
        s.Begin(T0.AddMinutes(6));                                 // begun while paused
        Assert.Equal(TimeSpan.Zero, s.Played(T0.AddMinutes(7)));
        s.Continue(T0.AddMinutes(8));
        Assert.Equal(TimeSpan.FromMinutes(1), s.Played(T0.AddMinutes(9)));
    }

    [Fact]
    public void A_new_room_timer_starts_the_streak_over_and_keeps_the_best()
    {
        var s = Huge();
        s.Begin(T0);
        s.Run(true, 0, T0.AddMinutes(1));
        s.Run(true, 0, T0.AddMinutes(2));
        s.ChangeTimer(new(SegmentTimer.CurrentRoom, 9));
        Assert.Equal((0, 2, new RoomTimer(SegmentTimer.CurrentRoom, 9)), (s.Streak, s.Best, s.Timer));
        Assert.Equal(TimeSpan.FromMinutes(3), s.Played(T0.AddMinutes(3)));
    }

    [Fact]
    public void Only_runs_are_progress()
    {
        var s = Huge();
        s.Begin(T0);
        Assert.False(s.HasProgress);
        s.Run(false, 0, T0);
        Assert.True(s.HasProgress);
        for (int i = 0; i < 3; i++) s.Add(T0);
        Assert.False(s.HasProgress);                               // passed: nothing to lose
    }

    [Fact]
    public void A_segment_without_a_goal_cant_be_started()
    {
        var list = new StreakList { Segments = { new StreakSegment { Name = "x" } } };
        Assert.Throws<ArgumentException>(() => StreakSession.Start(list, list.Segments[0], "", T0));
    }
}

public class StandingTests
{
    static StreakSession Session(PracticeMethod method, int target = 1, double limit = 0)
    {
        var list = new StreakList { Name = "arb", Method = method, Target = target, LimitTimes = limit };
        return StreakSession.Start(list, new StreakSegment { Name = "a", Goal = "1:00.000" }, "r", T0);
    }

    [Fact]
    public void A_rank_pass_stays_at_the_tries_it_took_when_played_on()
    {
        var s = Session(PracticeMethod.RankPass);
        s.Run(true, Ticks("1:02"), T0);
        var standing = Standing.Of(s, T0);
        Assert.Equal((Outcome.Playing, 1, Ticks("1:02")), (standing.Outcome, standing.Tries, standing.BestRun));
        s.Run(true, Ticks("0:59"), T0);
        s.Run(false, 0, T0);
        s.Run(true, Ticks("0:58"), T0);
        standing = Standing.Of(s, T0);
        Assert.Equal((Outcome.Passed, 2, Ticks("0:58")), (standing.Outcome, standing.Tries, standing.BestRun));
        Assert.Equal(standing.Tries, Standing.Of(s.Finish(T0)).Tries);     // as its result says
    }

    [Fact]
    public void A_streak_goes_from_playing_to_passed_with_the_clock_stopped()
    {
        var s = Session(PracticeMethod.Streaks, target: 2, limit: 5);
        s.Add(T0);
        var standing = Standing.Of(s, T0.AddMinutes(1));
        Assert.Equal((Outcome.Playing, 1, 2, TimeSpan.FromMinutes(4)), (standing.Outcome, standing.Streak, standing.Target, standing.Left));
        s.Add(T0.AddMinutes(2));
        s.Pause(PauseReason.RoomTimer, T0.AddMinutes(9));
        standing = Standing.Of(s, T0.AddMinutes(9));
        Assert.Equal((Outcome.Passed, PauseReason.RoomTimer, TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(3)),
            (standing.Outcome, standing.Paused, standing.Took, standing.Left));
    }

    [Fact]
    public void Out_of_time_is_over_time_with_the_target_reached_or_not()
    {
        var s = Session(PracticeMethod.Streaks, target: 2, limit: 5);
        s.Add(T0);
        Assert.Equal(Outcome.OverTime, Standing.Of(s, T0.AddMinutes(6)).Outcome);
        s.Add(T0.AddMinutes(6));
        var standing = Standing.Of(s, T0.AddMinutes(6));
        Assert.Equal((Outcome.OverTime, TimeSpan.FromMinutes(-1)), (standing.Outcome, standing.Left));
        Assert.Equal(Outcome.OverTime, Standing.Of(s.Finish(T0.AddMinutes(6))).Outcome);
    }

    [Fact]
    public void A_pass_at_an_easier_goal_than_now_is_told_apart()
    {
        var pass = new SessionResult { Goal = "1:00.000", Target = 3, Best = 3, ReachedTarget = true };
        Assert.Equal(Outcome.Passed, Standing.Of(pass).Outcome);
        Assert.Equal(Outcome.Passed, Standing.Of(pass, Ticks("1:00")).Outcome);
        Assert.Equal(Outcome.PassedEasier, Standing.Of(pass, Ticks("0:59")).Outcome);
        Assert.Equal(Outcome.NotPassed, Standing.Of(new SessionResult { Goal = "1:00.000", Target = 3, Best = 2 }, Ticks("1:00")).Outcome);
    }
}

public class StreakRoundTests
{
    static StreakList Named(string name) => new() { Name = name };

    static StreakList List(params string[] names) =>
        new() { Name = "arb", Segments = names.Select(n => new StreakSegment { Name = n, Goal = "1:00" }).ToList() };

    [Fact]
    public void A_new_round_follows_the_file_or_a_shuffle()
    {
        var list = List("a", "b", "c", "d", "e");
        Assert.Equal(new[] { "a", "b", "c", "d", "e" }, StreakRound.New(list, false, T0).Order);
        var shuffled = StreakRound.New(list, true, T0, new Random(1));
        Assert.Equal(list.Segments.Select(c => c.Name).OrderBy(n => n), shuffled.Order.OrderBy(n => n));
        Assert.NotEqual(new[] { "a", "b", "c", "d", "e" }, shuffled.Order);
    }

    [Fact]
    public void The_order_survives_edits_to_the_list()
    {
        var round = StreakRound.New(List("a", "b", "c"), false, T0);
        round.Order = new() { "c", "a", "b" };
        var edited = List("a", "c", "new");                        // b removed, new added
        Assert.Equal(new[] { "c", "a", "new" }, round.Ordered(edited).Select(c => c.Name));
    }

    [Fact]
    public void The_latest_session_of_a_segment_is_its_result()
    {
        var round = StreakRound.New(List("a"), false, T0);
        round.Sessions.Add(new SessionResult { Segment = "a", Best = 1 });
        round.Sessions.Add(new SessionResult { Segment = "a", Best = 3, ReachedTarget = true });
        Assert.Equal(3, round.Latest("a").Best);
        Assert.Null(round.Latest("b"));
    }

    [Fact]
    public void State_survives_a_restart()
    {
        using var dir = new TempDir();
        string path = dir.File("state.yaml");
        var list = List("a", "b");
        var state = new StreakSessionState();
        var round = state.StartRound(list, true, T0);
        state.Session = StreakSession.Start(list, list.Segments[1], round.Id, T0);
        state.Session.Add(T0.AddMinutes(1));
        state.Save(path, T0.AddMinutes(5));

        var back = StreakSessionState.Load(path);
        Assert.Same(back.Rounds["arb"], back.RoundOf(Named("arb")));
        Assert.Equal(round.Order, back.Rounds["arb"].Order);
        // paused since the last save, as if left: the streak starts over, the best and the time stay
        Assert.Equal(("b", 0, 1, PauseReason.Left), (back.Session.Segment, back.Session.Streak, back.Session.Best, back.Session.Paused));
        Assert.Equal(TimeSpan.FromMinutes(4), back.Session.Elapsed(T0.AddDays(3)));
        Assert.Equal(StreakTime.Parse("1:00"), back.Session.GoalTicks);
    }

    [Fact]
    public void Progress_counts_the_latest_result_of_each_segment()
    {
        var list = List("a", "b", "c");
        var state = new StreakSessionState();
        Assert.Null(state.RoundOf(Named("arb")));
        var first = state.StartRound(list, false, T0);
        Assert.Same(first, state.RoundOf(Named("arb")));
        first.Sessions.Add(new SessionResult { Segment = "a", ReachedTarget = true });
        first.Sessions.Add(new SessionResult { Segment = "b" });
        Assert.Equal((3, 2, 1), first.Progress(list));
        first.Sessions.Add(new SessionResult { Segment = "c", ReachedTarget = true, OverTime = true });
        Assert.Equal((3, 3, 1), first.Progress(list));             // over time isn't a pass

        var second = state.StartRound(list, true, T0.AddDays(2));  // starting over
        Assert.Same(second, state.RoundOf(Named("arb")));
        Assert.Null(state.RoundOf(new StreakList { Name = "arb", Method = PracticeMethod.RankPass }));   // its progress is its own
    }

    [Fact]
    public void Next_is_the_next_segment_not_passed_going_round()
    {
        var list = List("a", "b", "c", "d");
        list.Segments[3].Goal = "";                             // can't be played
        var round = StreakRound.New(list, false, T0);
        round.Sessions.Add(new SessionResult { Segment = "b", ReachedTarget = true });
        Assert.Equal("c", round.Next(list, "a").Name);
        Assert.Equal("a", round.Next(list, "c").Name);
        round.Sessions.Add(new SessionResult { Segment = "a", ReachedTarget = true });
        Assert.Null(round.Next(list, "c"));                        // only c itself is left
    }

    [Theory]
    [InlineData("0:55.000", true)]
    [InlineData("0:52.900", true)]                                 // exactly
    [InlineData("0:52.000", false)]
    public void A_rank_pass_is_passed_when_its_best_run_meets_the_goal_now(string goal, bool passed)
    {
        SessionResult Try(string best, bool reached) => new()
        { Segment = "a", Method = PracticeMethod.RankPass, Goal = "0:53.400 (Pink)", Target = 1, BestRun = StreakTime.Parse(best), ReachedTarget = reached };
        var list = List("a", "b");
        list.Method = PracticeMethod.RankPass;
        var a = list.Segments[0];
        a.Goal = goal;
        var round = StreakRound.New(list, false, T0);
        round.Sessions.AddRange(new[] { Try("0:54.000", false), Try("0:52.900", true), Try("0:56.000", false), Try(null, false) });
        Assert.Equal(passed, round.Passed(a));
        Assert.Equal(StreakTime.Parse("0:52.900"), round.ResultOf(a).BestRun);   // slower tries since don't count against it
        Assert.Equal((2, 1, passed ? 1 : 0), round.Progress(list));
        Assert.Equal(passed ? null : "a", round.Next(list, "b")?.Name);
        Assert.Contains($"a\t{goal}\t{(passed ? "pass" : "fail")}\t0:52.900", StreakLog.CopyRows(list, round));
        Assert.Null(round.ResultOf(list.Segments[1]));
    }

    [Fact]
    public void A_streak_stays_passed_at_the_same_goal_or_an_easier_one()
    {
        var a = new StreakSegment { Name = "a", Goal = "0:53.400" };
        var round = new StreakRound { Sessions = { new SessionResult { Segment = "a", Goal = "0:53.400 (Pink)", ReachedTarget = true, BestRun = StreakTime.Parse("0:50") } } };
        Assert.True(round.Passed(a));
        a.Goal = "0:55";
        Assert.True(round.Passed(a));
        a.Goal = "0:52";                                           // one fast run isn't a streak
        Assert.False(round.Passed(a));
        a.Goal = "";
        Assert.True(round.Passed(a));
        round.Sessions.Add(new SessionResult { Segment = "a", Goal = "0:53.400", Best = 1 });
        a.Goal = "0:53.400";
        Assert.False(round.Passed(a));                             // the latest session counts
    }

    [Fact]
    public void A_pass_logged_without_a_best_run_goes_by_its_goal()
    {
        var round = new StreakRound { Sessions = { new SessionResult { Segment = "a", Method = PracticeMethod.RankPass, Goal = "0:53.400", ReachedTarget = true } } };
        Assert.True(round.Passed(new StreakSegment { Name = "a", Goal = "0:53.400" }));
        Assert.False(round.Passed(new StreakSegment { Name = "a", Goal = "0:53" }));
    }

    [Fact]
    public void Shuffle_rearranges_the_order_and_turning_it_off_restores_the_files()
    {
        var list = List("a", "b", "c", "d", "e");
        var round = StreakRound.New(list, false, T0);
        round.Arrange(list, true, new Random(1));
        Assert.True(round.Shuffled);
        Assert.NotEqual(list.Segments.Select(c => c.Name), round.Order);
        round.Arrange(list, false);
        Assert.Equal(list.Segments.Select(c => c.Name), round.Order);
    }

    [Fact]
    public void A_session_without_a_run_leaves_no_result()
    {
        using var dir = new TempDir();
        string log = dir.File("arb.csv");
        var list = List("a");
        var state = new StreakSessionState { Session = StreakSession.Start(list, list.Segments[0], "r", T0) };
        state.Session.Begin(T0);
        Assert.Null(state.EndSession(log, T0.AddHours(1)));
        Assert.Null(state.Session);
        Assert.False(File.Exists(log));
    }

    [Fact]
    public void The_time_left_counts_every_segment_not_passed_and_the_running_session_left()
    {
        var list = List("a", "b", "c", "d");   // 1:00 goals × 0.4 = 24 min limits
        list.Segments[3].Goal = "";
        var round = StreakRound.New(list, false, T0);
        round.Sessions.Add(new SessionResult { Segment = "a", ReachedTarget = true });
        round.Sessions.Add(new SessionResult { Segment = "b", ReachedTarget = true, OverTime = true });   // failed: retried in full
        Assert.Equal((TimeSpan.FromMinutes(48), 3, 1), round.Remaining(list, null, T0));

        var running = StreakSession.Start(list, list.Segments[2], round.Id, T0);
        running.Add(T0);
        Assert.Equal((TimeSpan.FromMinutes(24 + 14), 3, 1), round.Remaining(list, running, T0.AddMinutes(10)));
        running.Add(T0.AddMinutes(11));
        running.Add(T0.AddMinutes(12));   // passed, not ended yet
        Assert.Equal((TimeSpan.FromMinutes(24), 2, 1), round.Remaining(list, running, T0.AddMinutes(20)));
        var elsewhere = StreakSession.Start(list, list.Segments[2], "another round", T0);
        Assert.Equal((TimeSpan.FromMinutes(48), 3, 1), round.Remaining(list, elsewhere, T0));
    }

    [Fact]
    public void A_pass_is_in_its_round_at_once_and_kept_up_to_date_until_the_session_ends()
    {
        using var dir = new TempDir();
        string log = dir.File("logs", "arb.csv");
        var list = List("a", "b");
        var state = new StreakSessionState();
        var round = state.StartRound(list, false, T0);
        var logged = () => StreakLog.Sessions(log).Select(e => e.Result).ToList();
        var s = state.Session = StreakSession.Start(list, list.Segments[0], round.Id, T0);
        s.Add(T0);
        s.Add(T0.AddMinutes(1));
        Assert.Null(state.Record(log, T0.AddMinutes(1)));
        Assert.False(File.Exists(log));
        s.Add(T0.AddMinutes(2));                         // the pass is written at once
        Assert.True(state.Record(log, T0.AddMinutes(2)).Passed);
        s.Add(T0.AddMinutes(3));                         // counting goes on; the time stays
        state.Record(log, T0.AddMinutes(3));
        var row = Assert.Single(logged());
        Assert.Equal((round.Id, 4, 2.0, true), (row.Round, row.Best, row.Minutes, row.Passed));
        s.Undo();
        s.Undo();                                        // back below the target: out again
        state.Record(log, T0.AddMinutes(4));
        Assert.Empty(logged());
        s.Add(T0.AddMinutes(5));
        state.Record(log, T0.AddMinutes(5));
        var ended = state.EndSession(log, T0.AddMinutes(6));
        Assert.Null(state.Session);
        Assert.Equal((true, 5.0, 3), (ended.Passed, ended.Minutes, Assert.Single(logged()).Best));

        state.Session = StreakSession.Start(list, list.Segments[1], round.Id, T0);
        state.Session.Add(T0);
        Assert.Null(state.Record(log, T0));              // a session that didn't pass is written when it ends
        Assert.False(state.EndSession(log, T0.AddMinutes(1)).Passed);
        Assert.Equal(new[] { "a", "b" }, logged().Select(r => r.Segment));
    }

    [Fact]
    public void A_missing_or_broken_state_file_starts_fresh()
    {
        using var dir = new TempDir();
        Assert.Empty(StreakSessionState.Load(dir.File("no-such-state.yaml")).Rounds);
        File.WriteAllText(dir.File("broken.yaml"), "Rounds: [ broken\n");
        Assert.Empty(StreakSessionState.Load(dir.File("broken.yaml"), out string broken).Rounds);
        Assert.NotNull(broken);
        Assert.Equal("Rounds: [ broken\n", File.ReadAllText(dir.File("broken.yaml.bad")));   // kept before the next save replaces it
    }

    [Fact]
    public void Empty_entries_in_a_hand_edited_state_file_are_dropped()
    {
        using var dir = new TempDir();
        File.WriteAllText(dir.File("state.yaml"), "Rounds:\n  arb:\n    Sessions:\n    - \n  any%:\nSession:\n  Streak: 2\n");
        var state = StreakSessionState.Load(dir.File("state.yaml"));
        Assert.Equal(new[] { "arb" }, state.Rounds.Keys);
        Assert.Empty(state.Rounds["arb"].Order);
        Assert.Empty(state.Rounds["arb"].Sessions);
        Assert.Null(state.Session);   // no list or segment
    }

    [Fact]
    public void A_session_saved_when_segments_were_called_checkpoints_goes_on()
    {
        using var dir = new TempDir();
        string path = Path.Combine(dir.Path, "state.yaml");
        File.WriteAllText(path, "Session:\n  List: arb\n  Checkpoint: Huge Mess\n  Best: 2\n");
        var state = StreakSessionState.Load(path);
        Assert.Equal(("Huge Mess", 2), (state.Session.Segment, state.Session.Best));
        state.Save(path, T0);
        Assert.DoesNotContain("Checkpoint", File.ReadAllText(path));
        Assert.Equal("Huge Mess", StreakSessionState.Load(path).Session.Segment);
    }
}

public class StreakLogTests
{
    [Fact]
    public void Logs_one_row_per_session_and_builds_the_history_and_copy_rows()
    {
        using var dir = new TempDir();
        string log = dir.File("logs", "arb.csv");
        var pass = new SessionResult { Round = "2027-01-04 17:00", Segment = "huge mess", Goal = "2:08.000", LimitMinutes = 51, Target = 3, Best = 3, ReachedTarget = true, Minutes = 27.25, Started = T0, Ended = T0.AddMinutes(30) };
        var fail = new SessionResult { Round = "2027-01-04 17:00", Segment = "suite, the \"big\" one", Goal = "0:50.500", LimitMinutes = 20, Target = 3, Best = 2, OverTime = true, Minutes = 21, Started = T0, Ended = T0.AddMinutes(25) };
        StreakLog.Append(log, pass);
        StreakLog.Append(log, fail);
        var rows = StreakLog.Read(log);
        Assert.Equal(2, rows.Count);
        Assert.Equal(("pass", "", "27.25"), (rows[0]["result"], rows[0]["reasons"], rows[0]["time (min)"]));
        Assert.Equal(("suite, the \"big\" one", "fail", "over time limit; streak below target"), (rows[1]["segment"], rows[1]["result"], rows[1]["reasons"]));

        string html = StreakLog.Html("arb", log);
        Assert.Contains("2027-01-04 17:00 to 2027-01-04 18:30", html);
        Assert.Contains("2 segments, 1 passed", html);
        Assert.Contains("&quot;big&quot;", html);

        var list = new StreakList { Name = "arb", LimitTimes = 24, Segments = { new StreakSegment { Name = "huge mess", Goal = "2:08.000" }, new StreakSegment { Name = "0m", Goal = "0:57.000" } } };
        var round = new StreakRound { Order = { "0m", "huge mess" }, Sessions = { pass } };
        var copied = StreakLog.CopyRows(list, round).Split('\n');
        Assert.Equal("segment\tgoal\tlimit (min)\tresult\tbest streak\ttime (min)\treasons", copied[0]);
        Assert.Equal("0m\t0:57.000\t22\t\t\t\t", copied[1]);
        Assert.Equal("huge mess\t2:08.000\t51\tpass\t3/3\t27.3\t", copied[2]);
    }

    [Fact]
    public void A_rounds_results_are_its_rows_only()
    {
        using var dir = new TempDir();
        string log = dir.File("logs", "arb.csv");
        SessionResult R(string round, string segment) => new() { Round = round, Segment = segment, Goal = "1:00.000", Target = 3, Best = 1, Started = T0, Ended = T0 };
        StreakLog.Append(log, R("2027-01-04 17:00", "a"));
        StreakLog.Append(log, R("2027-01-05 09:00", "named 2027-01-04 17:00"));   // its line has the other round's id
        StreakLog.Append(log, R("2027-01-04 17:00", "b"));
        Assert.Equal(new[] { "a", "b" }, StreakLog.RoundSessions(log, "2027-01-04 17:00").Select(r => r.Segment));
        Assert.Empty(StreakLog.RoundSessions(dir.File("logs", "missing.csv"), "2027-01-04 17:00"));
    }

    [Fact]
    public void An_older_log_gets_the_newer_columns_with_its_next_result()
    {
        using var dir = new TempDir();
        string log = dir.File("arb.csv");
        File.WriteAllText(log, "round,segment,result,time (min)\n2027-01-04 17:00,a,pass,12.5\n");
        Assert.Null(StreakLog.Sessions(log)[0].Result.Played);
        StreakLog.Append(log, new SessionResult { Round = "2027-01-04 17:00", Segment = "b", Minutes = 3, Played = 8.25, Tries = 7, Started = T0, Ended = T0 });
        Assert.Equal(new[] { "round,segment,result,time (min),played (min),method,best run,tries", "2027-01-04 17:00,a,pass,12.5", "2027-01-04 17:00,b,fail,3.00,8.25,streaks,,7" }, File.ReadAllLines(log));
        Assert.Equal(new double?[] { null, 8.25 }, StreakLog.Sessions(log).Select(e => e.Result.Played));
        Assert.Equal(new int?[] { null, 7 }, StreakLog.Sessions(log).Select(e => e.Result.Tries));
        Assert.All(StreakLog.Sessions(log), e => Assert.Equal(PracticeMethod.Streaks, e.Result.Method));
    }

    [Fact]
    public void An_older_logs_checkpoints_are_segments()
    {
        using var dir = new TempDir();
        string log = Path.Combine(dir.Path, "arb.csv");
        File.WriteAllText(log, "round,checkpoint,result\n2027-01-04 17:00,a,pass\n");
        Assert.Equal("a", Assert.Single(StreakLog.Sessions(log)).Result.Segment);
        StreakLog.Append(log, new SessionResult { Round = "2027-01-04 17:00", Segment = "b", Started = T0, Ended = T0 });
        Assert.StartsWith("round,segment,result,", File.ReadAllLines(log)[0]);
        Assert.Equal(new[] { "a", "b" }, StreakLog.Sessions(log).Select(e => e.Result.Segment));
    }

    [Fact]
    public void A_rank_pass_and_streaks_share_a_log_and_keep_their_results_apart()
    {
        using var dir = new TempDir();
        string log = dir.File("arb.csv");
        SessionResult R(PracticeMethod method, long? best) => new() { Round = "2027-01-04 17:00", Method = method, Segment = "a", Goal = "1:00.000", Target = 1, BestRun = best, Tries = 4, Started = T0, Ended = T0 };
        StreakLog.Append(log, R(PracticeMethod.Streaks, null));
        StreakLog.Append(log, R(PracticeMethod.RankPass, StreakTime.Parse("1:01.234")));
        var pass = Assert.Single(StreakLog.RoundSessions(log, "2027-01-04 17:00", PracticeMethod.RankPass));
        Assert.Equal(StreakTime.Parse("1:01.234"), pass.BestRun);
        Assert.Null(Assert.Single(StreakLog.RoundSessions(log, "2027-01-04 17:00")).BestRun);
        string html = StreakLog.Html("arb", log);
        Assert.Contains("<h1>arb History</h1>", html);   // for both methods
        Assert.Contains("<td>1:01.234</td><td>4</td>", html);
        string Table(string method) => html.Split("<h2>").Single(t => t.StartsWith(method + ", 2027-01-04 17:00"));
        foreach (string column in new[] { "Limit", "Best", "Reason" })
        {
            Assert.Contains($"<th>{column}</th>", Table("Streaks"));
            Assert.DoesNotContain($"<th>{column}</th>", Table("Rank pass"));
        }
        foreach (string method in new[] { "Streaks", "Rank pass" })
            Assert.Equal(Table(method).Split("<th>").Length, Table(method).Split("<td").Length);
        var list = new StreakList { Name = "arb", Method = PracticeMethod.RankPass, Segments = { new StreakSegment { Name = "a", Goal = "1:00.000" } } };
        Assert.Equal("a\t1:00.000\tfail\t1:01.234\t0.0\t4", StreakLog.CopyRows(list, new StreakRound { Order = { "a" }, Sessions = { pass } }).Split('\n')[1]);
    }

    [Fact]
    public void Results_read_back_from_the_log_and_one_line_can_be_replaced_or_removed()
    {
        using var dir = new TempDir();
        string log = dir.File("arb.csv");
        File.WriteAllText(log, "round,segment,result,reasons,best streak,target,time (min),extra\r\n"
            + "2027-01-04 17:00,a,pass,,3,3,12.5,kept\r\n\r\n"
            + "2027-01-04 17:00,b,fail,,1,3,,\r\n"
            + "2027-01-04 17:00,c,fail,over time limit,3,3,30.0,mine\r\n");
        var entries = StreakLog.Sessions(log);
        Assert.Equal(new[] { (true, false, false), (false, false, false), (false, true, true) },
            entries.Select(e => (e.Result.Passed, e.Result.ReachedTarget, e.Result.OverTime)).Select(r => (r.Passed, r.ReachedTarget && !r.Passed, r.OverTime)));
        Assert.Equal((3, 12.5), (entries[0].Result.Best, entries[0].Result.Minutes));

        Assert.Null(StreakLog.Put(log, entries[1].Line, null));          // removed; the other lines stay as written
        Assert.Equal(new[] { "round,segment,result,reasons,best streak,target,time (min),extra", entries[0].Line, entries[2].Line },
            File.ReadAllLines(log));
        var again = entries[2].Result;
        again.Best = 5;
        string line = StreakLog.Put(log, entries[2].Line, again);       // replaced in place
        Assert.Equal(5, StreakLog.Sessions(log)[1].Result.Best);
        Assert.Equal(line, StreakLog.Sessions(log)[1].Line);
        Assert.Contains(",mine,", line);                                  // the player's own column
        Assert.Null(StreakLog.Put(log, "not, a line in the file", null)); // nothing to remove
        Assert.Equal(2, StreakLog.Sessions(log).Count);
    }

    [Fact]
    public void An_atomic_write_replaces_the_file_and_leaves_no_temporary_file()
    {
        using var dir = new TempDir();
        string path = dir.File("sub", "arb.yaml");
        AtomicFile.Write(path, "old");
        AtomicFile.Write(path, "new");
        Assert.Equal("new", File.ReadAllText(path));
        Assert.Equal(new[] { path }, Directory.GetFiles(dir.File("sub")));
    }

    [Fact]
    public void No_log_yet_is_an_empty_history() => Assert.Contains("No sessions yet", StreakLog.Html("arb", Path.Combine(Path.GetTempPath(), "none.csv")));

    [Fact]
    public void A_hand_edited_log_with_missing_columns_or_broken_quotes_still_reads()
    {
        using var dir = new TempDir();
        string log = dir.File("arb.csv");
        File.WriteAllText(log, "round,segment,result\n2027-01-04 17:00,huge mess,pass\n2027-01-04 17:00,\"broken,fail\n");
        var rows = StreakLog.Read(log);
        Assert.Equal(("huge mess", "pass", ""), (rows[0]["segment"], rows[0]["result"], rows[0]["goal"]));
        Assert.Contains("huge mess", StreakLog.Html("arb", log));
    }

    [Fact]
    public void A_log_whose_header_was_deleted_reads_its_first_row_and_gets_the_header_back()
    {
        using var dir = new TempDir();
        string log = dir.File("arb.csv");
        var first = new SessionResult { Round = "2027-01-04 17:00", Segment = "huge mess", Target = 3, Best = 3, ReachedTarget = true, Started = T0, Ended = T0 };
        StreakLog.Append(log, first);
        File.WriteAllLines(log, File.ReadAllLines(log).Skip(1));   // the header removed by hand
        Assert.Equal("huge mess", Assert.Single(StreakLog.Sessions(log)).Result.Segment);
        StreakLog.Append(log, new SessionResult { Round = first.Round, Segment = "suite", Target = 3, Started = T0, Ended = T0 });
        Assert.StartsWith("round,segment,", File.ReadAllLines(log)[0]);
        Assert.Equal(new[] { "huge mess", "suite" }, StreakLog.Sessions(log).Select(e => e.Result.Segment));
    }
}

public class RankSheetTests
{
    // A standards tab's CSV: a checkpoint table, a blank row, then chapter totals.
    const string Csv = "Chapter,Checkpoint,Hidden,WR,Diamond,Gold,Pink,Purple 1,Unranked\n"
        + "1a 🍓,Start to RTM,0:00.000,37.944,,38.4,38.8,39.5,*\n"
        + ",Crossing to Heart,0:00.000,20.893,,21.1,21.5,21.75,*\n"
        + "2a 🍓,Wake Up,0:00.000,30,,31,32,33,*\n"
        + "5a 🍓,Wake Up,0:00.000,40,,41,42,43,*\n"
        + "7a 🍓,500m,0:00.000,1:00,,1:01,1:02.5,,*\n"
        + ",,,,,,,,\n"
        + "Chapter,,Hidden,WR,Diamond,Gold,Pink,Purple 1,Unranked\n"
        + "1a 🍓,,0:00.000,2:31.385,,2:35,2:38,2:42,*\n";

    static long T(double seconds) => TimeSpan.FromSeconds(seconds).Ticks;

    [Fact]
    public void A_download_is_a_table_only_with_rank_columns()
    {
        Assert.True(Standards.IsTable(Csv));
        Assert.False(Standards.IsTable(""));
        Assert.False(Standards.IsTable("<!DOCTYPE html><html><body>Sign in</body></html>"));
        Assert.False(Standards.IsTable("Chapter,Checkpoint,Hidden,Unranked\n"));
    }

    [Fact]
    public void Reads_the_tab_with_a_row_per_chapter_and_the_one_without_chapters()
    {
        const string perChapter = "Chapter,Hidden,WR,Gold,Pink,Unranked,,\n1c,0:00.000,17.0,23.5,25.5,,,1c\n2c,0:00.000,19.0,22.25,22.5,,,2c\n,,,,,,,\n";
        const string noChapter = "Checkpoint,Hidden,WR,Gold,Pink,Unranked,,\nStart,0:00.000,22.0,22.8,23,,,Start\nSingular,0:00.000,1:06.0,1:07,1:09,,,Singular\n";
        Assert.True(Standards.IsTable(perChapter));
        Assert.True(Standards.IsTable(noChapter));

        var sheet = RankSheet.Parse(perChapter).Add(noChapter);
        Assert.Equal(StreakTime.Parse("22.5"), sheet.Time("2C", "anything", "Pink"));   // the chapter's row ranks any checkpoint in it
        Assert.Equal(StreakTime.Parse("1:09"), sheet.Time("9A", "Singular", "Pink"));
        Assert.Null(sheet.Time("9A", "Power Source", "Pink"));
        Assert.Null(sheet.Time("3C", "Start", "Pink"));
    }

    [Theory]
    [InlineData(1, "bsides, arb, asides", "", "2")]
    [InlineData(2, "bsides, arb, asides", "", "2, 4")]
    [InlineData(3, "bsides, arb", "asides", "2, 4")]
    public async Task A_tab_that_fails_is_tried_twice_more(int failures, string saved, string failed, string waits)
    {
        var done = new List<string>();
        var waited = new List<double>();
        string first = Standards.ExportUrl(Standards.Tabs["asides"]);
        var left = await Standards.Download(new[] { "asides", "bsides", "arb" },
            url => url == first && failures-- > 0 ? throw new TaskCanceledException("too slow") : Task.FromResult(Csv),
            (tab, _) => done.Add(tab), t => { waited.Add(t.TotalSeconds); return Task.CompletedTask; });
        Assert.Equal(saved, string.Join(", ", done));
        Assert.Equal(failed, string.Join(", ", left.Keys));
        Assert.All(left.Values, why => Assert.Equal("too slow", why));
        Assert.Equal(waits, string.Join(", ", waited));
    }

    [Fact]
    public async Task A_page_that_isnt_a_table_isnt_saved()
    {
        var left = await Standards.Download(new[] { "asides" }, _ => Task.FromResult("<html>Sign in</html>"), (_, _) => throw new InvalidOperationException("saved"), _ => Task.CompletedTask);
        Assert.Equal(new[] { "asides" }, left.Keys);
    }

    [Fact]
    public void The_starter_lists_tabs_are_known() =>
        Assert.All(new[] { "arb", "asides", "bsides" }, tab => Assert.True(Standards.Tabs.ContainsKey(tab)));

    [Fact]
    public void Reads_the_rank_columns_and_checkpoint_rows()
    {
        var sheet = RankSheet.Parse(Csv);
        Assert.Equal(new[] { "WR", "Diamond", "Gold", "Pink", "Purple 1" }, sheet.Ranks);
        Assert.Equal(T(38.8), sheet.Time("1A", "Start to RTM", "Pink"));
        Assert.Equal(T(21.5), sheet.Time("1A", "crossing  to heart", "pink"));   // the chapter cell carries down; names loosely matched
        Assert.Equal(T(62.5), sheet.Time("7A", "500m", "Pink"));
        Assert.Null(sheet.Time("1A", "Start to RTM", "Diamond"));                 // empty cell
        Assert.Null(sheet.Time("7A", "500m", "Purple 1"));
        Assert.Null(sheet.Time("1A", "Start to RTM", "Teal"));                    // not a rank
        Assert.Null(sheet.Time("1A", "", "Pink"));                                // the chapter totals aren't rows
    }

    [Fact]
    public void A_malformed_line_doesnt_lose_the_rows_before_it() =>   // an open quote swallows the rest
        Assert.Equal(T(38.8), RankSheet.Parse(Csv.Replace(",Crossing to Heart,", ",\"Crossing to Heart,")).Time("1A", "Start to RTM", "Pink"));

    [Fact]
    public void Matches_by_chapter_and_name()
    {
        var sheet = RankSheet.Parse(Csv);
        Assert.Equal(T(32), sheet.Time("2A", "Wake Up", "Pink"));
        Assert.Equal(T(42), sheet.Time("5A", "Wake Up", "Pink"));
        Assert.Null(sheet.Time("3A", "Wake Up", "Pink"));
        Assert.Null(sheet.Time("2A", "Start to RTM", "Pink"));       // another chapter's row
        Assert.Equal("Purple 1", sheet.Rank("purple 1"));
        Assert.Null(sheet.Rank("Purple"));
    }

    [Fact]
    public void A_time_reaches_the_best_rank_its_at_least_as_fast_as()
    {
        var list = new StreakList { Method = PracticeMethod.RankPass, DefaultRank = "Pink", Segments = { new StreakSegment { Name = "Start to RTM", Chapter = "1A" } } };
        StreakLists.ApplyRanks(list, RankSheet.Parse(Csv));
        var segment = list.Segments[0];
        Assert.Equal(new[] { "Gold", "Gold", "Pink", "Pink", "Purple 1", null }, new[] { 30, 38.4, 38.401, 38.8, 39.5, 39.6 }.Select(s => segment.RankOf(T(s))));
        StreakLists.ApplyRanks(list, null);
        Assert.Null(segment.RankOf(T(30)));                                            // no sheet
    }

    [Fact]
    public void Reads_several_files_into_one_sheet_first_row_winning()
    {
        var sheet = RankSheet.Parse(Csv).Add("Chapter,Checkpoint,Hidden,WR,Gold,Pink,Unranked\n"
            + "1a IL,Start to RTM,0:00.000,1,2,3,*\n"
            + "6b,Falling,0:00.000,50,51,52,*\n");
        Assert.Equal(T(38.8), sheet.Time("1A", "Start to RTM", "Pink"));
        Assert.Equal(T(52), sheet.Time("6B", "Falling", "Pink"));
        Assert.Equal(5, sheet.Ranks.Count);                                       // no rank twice
    }

    [Theory]
    [InlineData("1a 🍓", "1A")]
    [InlineData("1a CP", "1A")]
    [InlineData("7b", "7B")]
    [InlineData("Prologue", "Prologue")]
    public void Normalises_chapter_cells(string cell, string chapter) => Assert.Equal(chapter, RankSheet.ChapterOf(cell));

    const string Segments = @"Id: arb
Title: All Red Berries
Segments:
- Name: Start to RTM
  Chapter: 1A
  Start: Start
- Name: crossing
  Chapter: 1A
  Start: Crossing
  SheetRow: Crossing to Heart
- Name: 500m
  Chapter: 7A
  Start: 500 M
- Name: 500m gold
  Chapter: 7A
  Start: 500 M
  SheetRow: 500m
- Name: not on the sheet
  Chapter: 3A
  Start: Start
- Name: empty, not on the sheet
  Chapter: 3A
  Start: Start
";
    const string Goals = @"Segments:
  Start to RTM: { Goal: '40.000' }
  500m: { Goal: Purple 1 }
  500m gold: { Goal: Gold }
  not on the sheet: { Goal: '1:00.000' }
";

    static StreakList Planned(string plan) => StreakLists.Resolve(StreakCategory.Parse(Segments), StreakPlan.Parse("Category: arb\n" + plan), "arb");

    [Fact]
    public void The_default_rank_only_fills_empty_goals()
    {
        var list = Planned("Methods:\n  Streaks: { Goal: Pink }\n" + Goals);
        Assert.Equal("Pink", list.DefaultRank);
        StreakLists.ApplyRanks(list, RankSheet.Parse(Csv));
        Assert.Equal(T(40), list.Find("Start to RTM").GoalTicks);              // its own time wins
        Assert.Equal(T(21.5), list.Find("crossing").GoalTicks);                // empty: Pink, through SheetRow
        Assert.Null(list.Find("500m").GoalTicks);                              // its own Purple 1 wins, and 500m has none
        Assert.Equal(T(61), list.Find("500m gold").GoalTicks);                 // its own Gold wins
        Assert.Equal(T(60), list.Find("not on the sheet").GoalTicks);
        Assert.Null(list.Find("empty, not on the sheet").GoalTicks);
        Assert.Equal("0:21.500 (Pink)", list.Find("crossing").GoalText);
        Assert.Equal(("Pink", "Gold"), (list.Find("crossing").RankName, list.Find("500m gold").RankName));
        Assert.Null(list.Find("Start to RTM").RankName);                       // a typed time has no rank (drawn white)
        Assert.Equal("40.000", list.Find("Start to RTM").GoalText);
    }

    [Fact]
    public void Without_a_default_rank_only_the_segments_own_goals_count()
    {
        foreach (string off in new[] { "", "Methods:\n  Streaks: { Goal: Custom }\n" })
        {
            var list = Planned(off + Goals);
            StreakLists.ApplyRanks(list, RankSheet.Parse(Csv));
            Assert.Equal(T(40), list.Find("Start to RTM").GoalTicks);
            Assert.Null(list.Find("crossing").GoalTicks);
            Assert.Equal(T(61), list.Find("500m gold").GoalTicks);
        }
        var pink = Planned("Methods:\n  Streaks: { Goal: Pink }\n" + Goals);
        StreakLists.ApplyRanks(pink, null);                                    // no sheet file: only times count
        Assert.Equal(T(40), pink.Find("Start to RTM").GoalTicks);
        Assert.Null(pink.Find("crossing").GoalTicks);
        Assert.Null(pink.Find("500m gold").GoalTicks);
    }

    [Fact]
    public void In_a_rank_pass_the_rank_comes_before_a_typed_goal()
    {
        var pass = StreakLists.Resolve(StreakCategory.Parse(Segments), StreakPlan.Parse("Category: arb\nMethods:\n  Rank pass: { Goal: Pink }\n" + Goals), "arb", PracticeMethod.RankPass);
        StreakLists.ApplyRanks(pass, RankSheet.Parse(Csv));
        var typed = pass.Find("Start to RTM");
        Assert.Equal("Pink", typed.RankName);
        Assert.NotEqual(T(40), typed.GoalTicks);
        Assert.Equal(T(60), pass.Find("not on the sheet").GoalTicks);          // the sheet has no time for it
    }
}

public class TimerLoanTests
{
    static readonly RoomTimer Theirs = new(null, 1), Segments = new(SegmentTimer.NextRoom, 6);

    [Fact]
    public void The_players_setting_comes_back()
    {
        var loan = TimerLoan.Take(null, Theirs, Segments);
        Assert.Equal(Segments, loan.Set);
        Assert.Equal(Theirs, loan.Return(Segments));
    }

    [Fact]
    public void What_the_player_changed_meanwhile_stays()
    {
        var loan = TimerLoan.Take(null, Theirs, Segments);
        Assert.Equal(new RoomTimer(SegmentTimer.CurrentRoom, 1), loan.Return(new(SegmentTimer.CurrentRoom, 6)));
        Assert.Equal(new RoomTimer(null, 2), loan.Return(new(SegmentTimer.NextRoom, 2)));
    }

    [Fact]
    public void Borrowing_again_remembers_the_first_setting_or_the_players_newer_one()
    {
        var loan = TimerLoan.Take(null, Theirs, Segments);
        var next = TimerLoan.Take(loan, Segments, new(SegmentTimer.CurrentRoom, 2));     // the next segment
        Assert.Equal(Theirs, next.Original);
        var after = TimerLoan.Take(loan, new(SegmentTimer.NextRoom, 3), Segments);       // rooms changed, then Continue
        Assert.Equal(new RoomTimer(null, 3), after.Original);
    }

    [Fact]
    public void An_end_point_segment_leaves_the_room_count_alone()
    {
        var loan = TimerLoan.Take(null, new(null, 4), new(SegmentTimer.CurrentRoom, 0));
        Assert.Equal(new RoomTimer(SegmentTimer.CurrentRoom, 4), loan.Set);
    }
}
