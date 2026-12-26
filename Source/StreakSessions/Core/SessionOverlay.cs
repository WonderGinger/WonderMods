using System;
using System.Collections.Generic;
using System.Linq;
using static Celeste.Mod.WonderMods.StreakSessions.StreakText;

namespace Celeste.Mod.WonderMods.StreakSessions;

public enum Tone { Plain, Passed, Over, Paused }

/// Part of an overlay row: digits like the timer's, or words.
public readonly record struct OverlayPiece(string Text, bool IsDigits, Tone Tone);

/// What the overlay says about a session, in one or two rows.
public static class SessionOverlay
{
    /// `all`: also what's hidden during a run, a streak's goal and best or a rank pass's best run.
    public static List<List<OverlayPiece>> Rows(StreakSession s, DateTime now, bool all)
    {
        var standing = Standing.Of(s, now);
        var result = standing.Passed ? Tone.Passed : Tone.Plain;
        List<OverlayPiece> first = new(), second = new();
        var goal = new[] { Words(T("HUD_GOAL")), Digits(StreakTime.Short(s.GoalTicks)) };

        if (s.IsRankPass)
        {
            first.Add(Digits($"{standing.Tries}", result));
            first.Add(Words(T(standing.Tries == 1 ? "HUD_TRY" : "HUD_TRIES"), result));
            first.AddRange(goal);
            if (all && (s.ReachedBestRun ?? s.BestRun) is long run)
            {
                long gap = run - s.GoalTicks;
                second.Add(Words(T("HUD_BEST")));
                second.Add(Digits((gap < 0 ? "-" : "+") + StreakTime.Short(Math.Abs(gap)), gap > 0 ? Tone.Plain : Tone.Passed));
            }
        }
        else
        {
            if (standing.Passed) first.AddRange(new[] { Words(T("HUD_PASSED_IN"), result), Digits(StreakTime.Clock(standing.Took), result) });
            else if (standing.Outcome == Outcome.OverTime) first.Add(Digits("-" + StreakTime.Clock(standing.Left.Value.Duration()), Tone.Over));
            else if (standing.Left != null && s.ClockAt == null) first.Add(Words(T("MINUTES", s.LimitMinutes)));
            else if (standing.Left is TimeSpan left) first.AddRange(new[] { Digits(StreakTime.Clock(left)), Words(T("HUD_LEFT")) });

            second.Add(Words(T("HUD_STREAK"), result));
            second.Add(Digits(s.Reached ? $"{s.Target}/{s.Target}" : $"{s.Streak}", result));
            if (all && !s.Reached) second.AddRange(new[] { Words(T("HUD_BEST")), Digits($"{s.Best}/{s.Target}") });
            if (all) (first.Count > 0 ? first : second).AddRange(goal);
        }

        return new[] { first, second }.Where(row => row.Count > 0)
            .Select(row => s.Counting || s.Reached ? row : row.Select(p => p with { Tone = Tone.Paused }).ToList()).ToList();
    }

    static OverlayPiece Digits(string text, Tone tone = Tone.Plain) => new(text, true, tone);
    static OverlayPiece Words(string text, Tone tone = Tone.Plain) => new(text, false, tone);
}
