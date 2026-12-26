using System;
using System.Globalization;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// The streak sessions' text: the WM_STREAK_ lines of Dialog/English.txt.
public static class StreakText
{
    public const string Prefix = "WM_STREAK_";

    /// Reads a dialog line by its whole key: as written, or cleaned of the game's text commands.
    public static Func<string, bool, string> Line { get; set; } = (key, _) => key;

    /// The line for a key, with {0}, {1}... filled in. (Cleaning would strip those.)
    public static string T(string key, params object[] values)
    {
        if (values.Length == 0) return Line(Prefix + key, true);
        string text = Line(Prefix + key, false);
        try { return string.Format(CultureInfo.InvariantCulture, text, values); }
        catch (FormatException) { return text; }   // a typo in the dialog file
    }

    /// How a rank pass is going: "5 tries, best 1:08.400".
    public static string Tries(Standing s)
    {
        string tries = Tries(s.Tries ?? 0);
        return s.BestRun is long best ? T("TRIES_BEST", tries, StreakTime.Short(best)) : tries;
    }

    static string Tries(int runs) => runs == 1 ? T("ONE_TRY") : T("TRIES", runs);

    /// What a pass took: "12:50", or "5 tries" for a rank pass (the time if they weren't logged).
    public static string PassedIn(Standing s) => s is { IsRankPass: true, Tries: int tries } ? Tries(tries) : StreakTime.Clock(s.Took);

    /// How a session ended: "passed in 27:14", "failed, best 2/3", "failed, over time", or for a
    /// rank pass "not passed, best 1:08.400".
    public static string ResultText(Standing s) => s switch
    {
        { Passed: true } => T("RESULT_PASSED", PassedIn(s)),
        { IsRankPass: true, BestRun: long run } => T("RESULT_NOT_PASSED_BEST", StreakTime.Short(run)),
        { IsRankPass: true } or { Outcome: Outcome.PassedEasier } => T("RESULT_NOT_PASSED"),
        { Outcome: Outcome.OverTime } => T("RESULT_OVER"),
        _ => T("RESULT_FAILED", s.Best, s.Target),
    };

    /// The popup for a session that was ended.
    public static string EndedText(string segment, Standing s) => T("SAY_ENDED", segment, ResultText(s));

    /// Why a session is paused: "Paused: room timer changed".
    public static string PausedText(PauseReason why) => T(why switch
    {
        PauseReason.RoomTimer => "PAUSED_ROOM_TIMER",
        PauseReason.EndPoint => "PAUSED_END_POINT",
        PauseReason.Room => "PAUSED_ROOM",
        _ => "PAUSED",
    });

    public static string MethodKey(PracticeMethod method) => method == PracticeMethod.RankPass ? "METHOD_RANK_PASS" : "METHOD_STREAKS";
    public static string MethodName(PracticeMethod method) => T(MethodKey(method));

    /// "Next Room, 6 rooms".
    public static string TimerText(RoomTimer timer)
    {
        if (timer.Mode is not { } mode) return T("TIMER_OFF");
        string name = T(mode == SegmentTimer.NextRoom ? "TIMER_NEXT_ROOM" : "TIMER_CURRENT_ROOM");
        return timer.Rooms switch { 0 => T("TIMER_END_POINT", name), 1 => T("TIMER_ROOM", name), int n => T("TIMER_ROOMS", name, n) };
    }
}
