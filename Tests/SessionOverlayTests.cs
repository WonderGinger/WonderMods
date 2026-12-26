using System;
using System.Linq;
using Celeste.Mod.WonderMods.StreakSessions;
using Xunit;
using static Fixture;

public class SessionOverlayTests
{
    static StreakSession Session(PracticeMethod method, int? limit = null) => new()
    {
        Method = method, GoalTicks = Ticks("1:04"), Target = method == PracticeMethod.RankPass ? 1 : 3, LimitMinutes = limit,
    };

    // rows split by " | ", with a tone other than plain in front: "Passed:3/3"
    static string Rows(StreakSession s, double minutes = 0, bool all = false) => string.Join(" | ", SessionOverlay.Rows(s, T0.AddMinutes(minutes), all)
        .Select(row => string.Join(" ", row.Select(p => (p.Tone == Tone.Plain ? "" : p.Tone + ":") + p.Text))));

    static void Run(StreakSession s, string time, double minutes = 0) => s.Run(time != null, time == null ? 0 : Ticks(time), T0.AddMinutes(minutes));

    [Fact]
    public void A_streak_shows_its_limit_until_the_clock_runs_and_the_goal_and_best_between_runs()
    {
        var s = Session(PracticeMethod.Streaks, 25);
        Assert.Equal(StreakText.T("MINUTES", 25) + " | streak 0", Rows(s));
        Assert.Equal(StreakText.T("MINUTES", 25) + " goal 1:04.000 | streak 0 best 0/3", Rows(s, all: true));
        Run(s, "1:03", 1);
        Run(s, "1:03", 2);
        Run(s, null, 3);
        Run(s, "1:03", 4);
        Assert.Equal("21:00 left | streak 1", Rows(s, 5));
        Assert.Equal("21:00 left goal 1:04.000 | streak 1 best 2/3", Rows(s, 5, all: true));
        Assert.Equal("Over:-1:00 | streak 1", Rows(s, 27));
    }

    [Fact]
    public void A_passed_streak_stays_as_it_was_passed()
    {
        var s = Session(PracticeMethod.Streaks, 25);
        Run(s, "1:03", 1);
        Run(s, "1:03", 2);
        Run(s, "1:03", 3);
        const string passed = "Passed:passed in Passed:2:00 | Passed:streak Passed:3/3";
        Assert.Equal(passed, Rows(s, 9));
        Run(s, "1:03", 10);
        Run(s, null, 11);
        Assert.Equal(passed, Rows(s, 12));
        Assert.Equal("Passed:passed in Passed:2:00 goal 1:04.000 | Passed:streak Passed:3/3", Rows(s, 12, all: true));
    }

    [Fact]
    public void A_streak_reached_over_time_stays_over_time()
    {
        var s = Session(PracticeMethod.Streaks, 1);
        Run(s, "1:03", 0);
        Run(s, "1:03", 1);
        Run(s, "1:03", 3);
        Run(s, null, 4);
        Assert.Equal("Over:-2:00 | streak 3/3", Rows(s, 9));
    }

    [Fact]
    public void A_streak_without_a_limit_has_one_row()
    {
        var s = Session(PracticeMethod.Streaks);
        Assert.Equal("streak 0", Rows(s));
        Assert.Equal("streak 0 best 0/3 goal 1:04.000", Rows(s, all: true));
    }

    [Fact]
    public void A_rank_pass_shows_its_tries_and_goal_and_the_best_run_between_runs()
    {
        var s = Session(PracticeMethod.RankPass);
        Assert.Equal("0 tries goal 1:04.000", Rows(s, all: true));
        Run(s, "1:05.8");
        Assert.Equal("1 try goal 1:04.000", Rows(s));
        Assert.Equal("1 try goal 1:04.000 | best +1.800", Rows(s, all: true));
        Run(s, "1:03.65");
        const string passed = "Passed:2 Passed:tries goal 1:04.000 | best Passed:-0.350";
        Assert.Equal(passed, Rows(s, all: true));
        Run(s, "1:00");
        Assert.Equal(passed, Rows(s, all: true));   // it stays as it was passed
        Assert.True(s.Undo() && s.Undo());
        Assert.Equal("1 try goal 1:04.000 | best +1.800", Rows(s, all: true));
    }

    [Fact]
    public void Everything_is_amber_while_its_paused()
    {
        var s = Session(PracticeMethod.RankPass);
        s.Pause(PauseReason.RoomTimer, T0);
        Assert.Equal("Paused:0 Paused:tries Paused:goal Paused:1:04.000", Rows(s));
        s.Continue(T0);
        Run(s, "1:04");
        s.Pause(PauseReason.RoomTimer, T0);
        Assert.Equal("Passed:1 Passed:try goal 1:04.000 | best Passed:+0.000", Rows(s, all: true));   // but once it's passed, it's passed
    }

    [Fact]
    public void The_passed_time_is_right_to_the_second()
    {
        for (int seconds = 60; seconds < 24 * 60; seconds++)
        {
            var s = Session(PracticeMethod.Streaks, 25);
            Run(s, "1:03");
            Run(s, "1:03");
            Run(s, "1:03", seconds / 60.0);
            Assert.StartsWith($"Passed:passed in Passed:{seconds / 60}:{seconds % 60:00} ", Rows(s, 30));
        }
    }
}
