using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Celeste.Mod.WonderMods.Streaks;
using Celeste.Mod.WonderMods.StreakSessions;
using Xunit;
using static Celeste.Mod.WonderMods.StreakSessions.StreakText;
using static Fixture;

/// The texts as the game shows them, from Dialog/English.txt.
static class English
{
    static string Folder([CallerFilePath] string here = "") => Path.GetDirectoryName(here);

    static readonly Dictionary<string, string> lines = Regex.Matches(File.ReadAllText(Path.Combine(Folder(), "..", "Dialog", "English.txt")), @"^(WM_\w+)=[ \t]*(.*?)\r?$", RegexOptions.Multiline)
        .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);

    [ModuleInitializer]
    internal static void Use() => StreakText.Line = (key, _) => lines[key];
}

/// A game to run sessions in: set what happens, then Frame.
sealed class FakeGame : ISessionGame
{
    public DateTime Now { get; set; } = T0;
    public object Level { get; set; }
    public bool OnMap { get; set; } = true;
    public bool SavestateBusy { get; set; }
    public bool TimerAvailable { get; set; } = true;
    public RoomTimer Timer { get; set; } = new(SegmentTimer.CurrentRoom, 1);   // the player's own
    public bool HasEndPoint { get; set; }
    public bool CanGo = true;
    public string WentTo;
    readonly List<string> said = new();

    /// The popups since the last look.
    public string[] Said() { var all = said.ToArray(); said.Clear(); return all; }

    public bool GoTo(StreakSegment segment)
    {
        if (!CanGo) return false;
        WentTo = segment.Name;
        (Level, OnMap) = (new object(), false);
        return true;
    }

    public void SetTimer(RoomTimer timer) => Timer = timer.Rooms > 0 ? timer : timer with { Rooms = Timer.Rooms };
    public void ClearEndPoints() => HasEndPoint = false;
    public void Say(Func<string> message) => said.Add(message());
    public void Warn(string message) { }
}

public sealed class SessionRunnerTests : IDisposable
{
    static readonly RoomTimer Players = new(SegmentTimer.CurrentRoom, 1), Needed = new(SegmentTimer.NextRoom, 6);

    readonly TempDir dir = new();
    readonly FakeGame game = new();
    readonly StreakPlan plan = new();
    readonly StreakList streaks = NewList(PracticeMethod.Streaks), rankPass = NewList(PracticeMethod.RankPass);
    bool finished;
    long roomTime;
    RunReader runs;
    SessionRunner runner;

    public SessionRunnerTests() => runner = Open();
    public void Dispose() => dir.Dispose();

    static StreakList NewList(PracticeMethod method) => new()
    {
        Name = "arb", Method = method, Target = method == PracticeMethod.Streaks ? 2 : 1, LimitTimes = method == PracticeMethod.Streaks ? 10 : 0,
        Shuffle = false, ClockRightAway = method == PracticeMethod.RankPass,
        Segments =
        {
            new StreakSegment { Name = "Huge Mess", Chapter = "3A", StartRoom = "s2", Goal = "1:00.000", Timer = "next room", Rooms = 6,
                Ranks = { ("Pink", StreakTime.Parse("1:00").Value), ("Red 3", StreakTime.Parse("1:10").Value) } },
            new StreakSegment { Name = "Rescue", Chapter = "5A", Goal = "2:00.000", Timer = "next room", Rooms = 0 },
        },
    };

    /// The mod starting, in the same folder: also what a restart of the game does.
    SessionRunner Open()
    {
        runs = new RunReader(() => finished, () => roomTime, () => false, () => game.Timer.Rooms);
        var opened = new SessionRunner(game, runs, dir.Path, (name, method) => name != "arb" ? null : method == PracticeMethod.Streaks ? streaks : rankPass, Edit);
        opened.Load();
        opened.Leave();
        return opened;
    }

    // changes the segments the way reading the plan again does
    StreakList Edit(StreakList list, Action<StreakPlan> edit)
    {
        edit(plan);
        foreach (var (name, mine) in plan.Segments)
            (list.Find(name).Timer, list.Find(name).Rooms) = (mine.Timer, StreakValues.Rooms(mine.Rooms));
        return list;
    }

    void Frame(double minutes = 0)
    {
        game.Now = game.Now.AddMinutes(minutes);
        runner.Update();
    }

    /// Starts a segment and makes the savestate its runs start from.
    void Begin(StreakList list, int segment = 0)
    {
        Assert.True(runner.Start(list, list.Segments[segment]));
        Frame();
        Savestate(list.Segments[segment].Chapter, segment == 0 ? "s2" : "a-00");
        game.Said();
    }

    void Savestate(string chapter = "3A", string room = "s2")
    {
        runner.OnSavestate(chapter, room);
        (finished, roomTime) = (false, 0);
        runs.Start();
        Frame();
    }

    void Run(string time) => runner.OnRun(time == null ? new Run(false, 0) : new Run(true, StreakTime.Parse(time).Value));

    void ToMap()
    {
        (game.Level, game.OnMap) = (null, true);
        Frame();
    }

    PauseReason Paused => runner.Session.Paused;
    List<SessionResult> Logged => StreakLog.Sessions(runner.LogPath("arb")).Select(e => e.Result).ToList();

    [Fact]
    public void It_is_between_runs_from_a_finish_until_the_next_load()
    {
        Begin(streaks);
        Assert.False(runner.BetweenRuns);
        Run(null);
        Assert.False(runner.BetweenRuns);
        Run("1:01");
        Assert.True(runner.BetweenRuns);
        Savestate();
        Assert.False(runner.BetweenRuns);
        Run("0:59");
        runner.OnRestart();
        Assert.False(runner.BetweenRuns);
        Run("1:01");
        runner.Start(streaks, streaks.Segments[1]);
        Assert.False(runner.BetweenRuns);
    }

    [Fact]
    public void A_streak_is_played_and_passed_and_ends_with_the_next_savestate()
    {
        Begin(streaks);
        Run("0:59");
        Run("1:01");
        Assert.Equal(new[] { T("SAY_SLOW", "1:01.000", "1.000") }, game.Said());
        Run("0:58");
        Frame(2);
        Run("0:57");
        Assert.Equal(new[] { T("SAY_PASSED", "Huge Mess", "2:00") }, game.Said());
        Assert.Equal((true, 2, 4), (Logged.Single().Passed, Logged[0].Best, Logged[0].Tries));   // written at once
        Assert.Equal("Rescue", runner.Next.Name);

        runner.OnSavestateCleared();
        Assert.Null(runner.Session);
        Assert.Equal(new[] { T("SAY_ENDED", "Huge Mess", T("RESULT_PASSED", "2:00")) }, game.Said());
        Assert.Single(Logged);
        Assert.Equal(Players, game.Timer);
    }

    [Fact]
    public void A_rank_pass_says_the_rank_and_how_far_off_a_run_was()
    {
        Begin(rankPass);
        Run("1:08.400");
        Run("1:12");
        Assert.Equal(new[] { T("SAY_SLOW", "1:08.400", "8.400"), T("SAY_SLOW", "1:12.000", "12.000") }, game.Said());
        Run("0:59");
        Assert.Equal(new[] { T("SAY_PASSED", "Huge Mess", T("TRIES", 3)) }, game.Said());
    }

    [Fact]
    public void Undoing_a_pass_takes_its_result_back_out()
    {
        Begin(streaks);
        Run("0:59");
        Run("0:58");
        Assert.Single(Logged);
        game.Said();
        runner.Undo();
        Assert.Empty(Logged);
        Assert.Equal(new[] { T("SAY_UNDO", 1, 2, 1) }, game.Said());
    }

    [Fact]
    public void The_room_timer_is_lent_while_it_runs()
    {
        game.HasEndPoint = true;
        Begin(streaks);
        Assert.Equal((Needed, false), (game.Timer, game.HasEndPoint));
        runner.Pause();
        Assert.Equal((Players, PauseReason.Player), (game.Timer, Paused));
        Frame();
        Assert.Equal(PauseReason.Player, Paused);          // waits for Continue
        Assert.False(runner.Continue());                   // on the spot
        Assert.Equal((Needed, PauseReason.None), (game.Timer, Paused));
        Assert.True(runner.End());
        Assert.Equal(Players, game.Timer);
    }

    [Fact]
    public void End_points_SpeedrunTool_puts_back_in_the_new_level_are_cleared_too()
    {
        game.Level = new object();
        runner.Start(streaks, streaks.Segments[0]);
        game.HasEndPoint = true;
        Frame();
        Assert.Equal((false, PauseReason.None), (game.HasEndPoint, Paused));
        game.HasEndPoint = true;                           // the player's, later
        Frame();
        Assert.Equal((true, PauseReason.RoomTimer), (game.HasEndPoint, Paused));
    }

    [Fact]
    public void An_end_point_made_while_paused_is_cleared_by_Continue()
    {
        Begin(streaks);
        runner.Pause();
        game.HasEndPoint = true;
        runner.Continue();
        Assert.Equal((false, PauseReason.None), (game.HasEndPoint, Paused));
    }

    [Fact]
    public void Changing_the_room_timer_pauses_it_until_its_changed_back()
    {
        Begin(streaks);
        Run("0:59");
        Frame(1);
        game.Timer = Needed with { Rooms = 5 };
        Frame();
        Assert.Equal(PauseReason.RoomTimer, Paused);
        Run("0:59");                                       // doesn't count
        Frame(10);
        game.Timer = Needed;
        Frame();
        Assert.Equal((PauseReason.None, 1, TimeSpan.FromMinutes(1)), (Paused, runner.Session.Streak, runner.Session.Elapsed(game.Now)));
        game.TimerAvailable = false;
        Frame();
        Assert.Equal(PauseReason.RoomTimer, Paused);
    }

    [Fact]
    public void The_room_count_can_change_during_a_run_and_comes_back_with_the_next_savestate()
    {
        Begin(streaks);
        roomTime = 1_000_000;
        game.Timer = Needed with { Rooms = 8 };
        Frame();
        Assert.Equal((PauseReason.None, 8), (Paused, game.Timer.Rooms));
        Run("0:59");
        runner.Undo();
        Frame();
        Assert.Equal(PauseReason.None, Paused);
        Savestate();
        Assert.Equal((PauseReason.None, Needed), (Paused, game.Timer));
        roomTime = 1_000_000;
        game.Timer = Needed with { Mode = SegmentTimer.CurrentRoom };
        Frame();
        Assert.Equal(PauseReason.RoomTimer, Paused);
    }

    [Fact]
    public void A_count_changed_before_the_run_stays_a_reason_to_pause()
    {
        Begin(streaks);
        game.Timer = Needed with { Rooms = 8 };
        Frame();
        roomTime = 1_000_000;
        Frame();
        Savestate();
        Assert.Equal((PauseReason.RoomTimer, 8), (Paused, game.Timer.Rooms));
    }

    [Fact]
    public void A_reopened_run_is_taken_back_with_its_pass()
    {
        Begin(streaks);
        Run("0:59");
        Run("0:40");
        Assert.True(runner.Session.Reached);
        game.Said();
        runner.OnReopened();
        Assert.Equal((false, 1, 1, false), (runner.Session.Reached, runner.Session.Streak, runner.Session.Runs, runner.BetweenRuns));
        Assert.Empty(Logged);
        Assert.Empty(game.Said());
        Run("1:05");
        Assert.Equal((0, 2), (runner.Session.Streak, runner.Session.Runs));
    }

    [Fact]
    public void Giving_the_timer_back_reopens_nothing()
    {
        Begin(streaks);
        roomTime = 1_000_000;
        runs.Update();
        finished = true;
        Assert.NotNull(runs.Update());
        runner.End();
        Assert.NotEqual(Needed.Rooms, game.Timer.Rooms);
        Assert.False(runs.Reopen());
    }

    [Fact]
    public void Nothing_is_checked_while_a_savestate_loads()
    {
        Begin(streaks);
        (game.HasEndPoint, game.SavestateBusy) = (true, true);
        Frame();
        Assert.Equal(PauseReason.None, Paused);
    }

    [Fact]
    public void A_segment_up_to_an_end_point_waits_for_one()
    {
        Begin(streaks, segment: 1);
        Assert.Equal(PauseReason.EndPoint, Paused);
        game.HasEndPoint = true;
        Frame();
        Assert.Equal(PauseReason.None, Paused);
    }

    [Theory]
    [InlineData("3A", "s3")]
    [InlineData("3B", "s2")]
    public void A_savestate_somewhere_else_pauses_it_until_one_in_the_right_room(string chapter, string room)
    {
        Begin(streaks);
        Run("0:59");
        Savestate(chapter, room);
        Assert.Equal((PauseReason.Room, 1), (Paused, runner.Session.Streak));
        Savestate();
        Assert.Equal((PauseReason.None, 1), (Paused, runner.Session.Streak));
        Savestate(chapter, room);
        game.WentTo = null;
        Assert.True(runner.Continue());                    // or back there with Continue
        Assert.Equal(("Huge Mess", PauseReason.None), (game.WentTo, Paused));
    }

    [Fact]
    public void A_segment_without_a_room_or_chapter_starts_anywhere()
    {
        streaks.Segments[0].StartRoom = streaks.Segments[0].Chapter = "";
        Begin(streaks);
        Savestate("SomeMap/1", "b-07");
        Assert.Equal(PauseReason.None, Paused);
    }

    [Fact]
    public void Leaving_the_level_loses_the_streak_and_waits_for_Continue()
    {
        Begin(streaks);
        Run("0:59");
        Frame(3);
        ToMap();
        Assert.Equal((PauseReason.Left, 0, 1, Players), (Paused, runner.Session.Streak, runner.Session.Best, game.Timer));
        Frame(60);
        Assert.True(runner.Continue());
        Assert.Equal((PauseReason.None, Needed), (Paused, game.Timer));
        Assert.Equal(TimeSpan.FromMinutes(3), runner.Session.Elapsed(game.Now));
        Assert.Empty(game.Said());
    }

    [Fact]
    public void Leaving_after_a_pass_ends_it()
    {
        Begin(rankPass);
        Run("0:59");
        ToMap();
        Assert.Null(runner.Session);
        Assert.Equal(Players, game.Timer);
        Assert.Single(Logged);
    }

    [Fact]
    public void A_restart_turns_the_room_timer_on_again()
    {
        Begin(streaks);
        runner.OnRestart();
        game.Timer = Needed with { Mode = null };          // SpeedrunTool's doing
        Frame();
        Assert.Equal((Needed, PauseReason.None), (game.Timer, Paused));
        game.Timer = Needed with { Mode = null };          // the player's
        Frame();
        Assert.Equal(PauseReason.RoomTimer, Paused);
        runner.OnRestart();                                // while paused it's left alone
        Frame();
        Assert.Null(game.Timer.Mode);
    }

    [Fact]
    public void A_run_cut_off_by_a_pause_never_counts()
    {
        Begin(streaks);
        roomTime = 1_000_000;
        Assert.Null(runs.Update());
        runner.Pause();
        finished = true;
        Assert.Null(runs.Update());
        Assert.Null(runs.Ended);
    }

    [Fact]
    public void Change_Setup_saves_the_timer_and_starts_the_streak_over()
    {
        Begin(streaks);
        Run("0:59");
        Assert.Null(runner.NewTimer);                      // still the segment's own
        game.Timer = Needed with { Rooms = 4 };
        Frame();
        Assert.Equal(Needed with { Rooms = 4 }, runner.NewTimer);
        Assert.True(runner.ChangeSetup());
        Frame();
        Assert.Equal(("next room", "4"), (plan.Segments["Huge Mess"].Timer, plan.Segments["Huge Mess"].Rooms));
        Assert.Equal((PauseReason.None, 0, 1), (Paused, runner.Session.Streak, runner.Session.Best));
        Assert.Equal(new[] { T("SAY_SETUP_SAVED") }, game.Said());
        runner.End();
        Assert.Equal(Players, game.Timer);
    }

    [Fact]
    public void A_paused_sessions_room_timer_isnt_offered_as_its_setup()
    {
        Begin(streaks);
        runner.Pause();
        Assert.Null(runner.NewTimer);
        Assert.False(runner.ChangeSetup());
    }

    [Fact]
    public void A_segment_that_cant_be_reached_waits_with_the_timer_given_back()
    {
        game.CanGo = false;
        Assert.False(runner.Start(streaks, streaks.Segments[0]));
        Assert.Equal((PauseReason.Left, Players), (Paused, game.Timer));
    }

    [Fact]
    public void Starting_another_segment_ends_the_first_and_one_without_a_goal_ends_nothing()
    {
        Begin(streaks);
        Run("0:59");
        streaks.Segments[1].Goal = "";
        Assert.False(runner.Start(streaks, streaks.Segments[1]));
        Assert.Equal(("Huge Mess", T("SAY_NO_GOAL", "Rescue")), (runner.Session.Segment, game.Said().Single()));
        Assert.False(runner.StartNext());                  // nor is there a next one
        Assert.Equal(T("SAY_NO_NEXT"), game.Said().Single());
        streaks.Segments[1].Goal = "2:00";
        Assert.True(runner.StartNext());
        Assert.Equal(("Rescue", T("SAY_ENDED", "Huge Mess", T("RESULT_FAILED", 1, 2))), (runner.Session.Segment, game.Said().Single()));
        Assert.Equal("Huge Mess", Logged.Single().Segment);
    }

    [Fact]
    public void A_log_that_cant_be_written_keeps_the_session()
    {
        Begin(streaks);
        Run("0:59");
        Directory.CreateDirectory(runner.LogPath("arb"));  // in the file's place
        Assert.False(runner.End());
        Assert.Equal("Huge Mess", runner.Session.Segment);
        Assert.Equal(T("SAY_LOG_ERROR", "arb.csv"), game.Said().Last());
        Directory.Delete(runner.LogPath("arb"));
        Assert.True(runner.End());
        Assert.Single(Logged);
    }

    [Fact]
    public void After_a_crash_the_timer_is_given_back_and_the_session_waits()
    {
        Begin(streaks);
        Run("0:59");
        (game.Level, game.OnMap) = (null, true);
        runner = Open();
        Assert.Equal((PauseReason.Left, 1, Players), (Paused, runner.Session.Best, game.Timer));
        Assert.True(runner.Continue());
    }

    [Fact]
    public void Starting_over_ends_the_session_and_keeps_the_log()
    {
        Begin(rankPass);
        Run("0:59");
        Assert.Single(runner.History(rankPass));
        Assert.True(runner.Round(rankPass).Passed(rankPass.Segments[0]));
        runner.StartOver(rankPass);
        Assert.Null(runner.Session);
        Assert.Empty(runner.History(rankPass));            // also when it's the same minute
        Assert.False(runner.Round(rankPass).Passed(rankPass.Segments[0]));
        Assert.Single(Logged);
    }

    [Fact]
    public void A_result_can_be_deleted_once_its_session_ended()
    {
        Begin(rankPass);
        Run("0:59");
        string line = runner.History(rankPass).Single().Line;
        runner.DeleteResult(rankPass, line);
        Assert.Single(Logged);
        runner.End();
        line = runner.History(rankPass).Single().Line;
        game.Said();
        runner.DeleteResult(rankPass, line);
        runner.DeleteResult(rankPass, line);
        Assert.Equal(new[] { T("SAY_DELETED"), T("SAY_ALREADY_DELETED") }, game.Said());
        Assert.Empty(Logged);
        Assert.Null(runner.Round(rankPass).Latest("Huge Mess"));
    }
}
