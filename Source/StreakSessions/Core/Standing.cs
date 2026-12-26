using System;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// PassedEasier: passed at an easier goal than the segment has now.
public enum Outcome { Playing, Passed, OverTime, NotPassed, PassedEasier }

/// How a session is going, or how it ended: what the overlay, the menus and the popups show.
public record Standing
{
    public Outcome Outcome { get; init; }
    public bool Passed => Outcome == Outcome.Passed;
    /// Why it isn't counting; None for a result.
    public PauseReason Paused { get; init; }
    public bool IsRankPass { get; init; }
    public int Streak { get; init; }
    public int Target { get; init; }
    public int Best { get; init; }
    /// Runs up to the pass, or all of them without one; null when they weren't logged.
    public int? Tries { get; init; }
    public long? BestRun { get; init; }
    /// Time on the clock, in whole seconds: to the pass, or up to now or the end.
    public TimeSpan Took { get; init; }
    /// Time left on the limit (negative once over); null without a limit, and for a result.
    public TimeSpan? Left { get; init; }

    public static Standing Of(StreakSession s, DateTime now)
    {
        var standing = Of(s.Finish(now));
        return standing with
        {
            Outcome = standing.Outcome == Outcome.NotPassed ? Outcome.Playing : standing.Outcome,
            Paused = s.Paused, Streak = s.Streak, Left = s.Left(now),
        };
    }

    /// A result as it counts at this goal; without one, as it was logged.
    public static Standing Of(SessionResult r, long? goal = null) => new()
    {
        Outcome = r.Meets(goal) ? Outcome.Passed : r.OverTime ? Outcome.OverTime : r.Passed ? Outcome.PassedEasier : Outcome.NotPassed,
        IsRankPass = r.Method == PracticeMethod.RankPass, Target = r.Target, Best = r.Best, Tries = r.Tries, BestRun = r.BestRun,
        Took = TimeSpan.FromSeconds(Math.Round(r.Minutes * 60)),   // the log rounds the minutes
    };
}
