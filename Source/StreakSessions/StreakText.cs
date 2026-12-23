using System;
using System.Globalization;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// The streak sessions' text: the WM_STREAK_ lines of Dialog/English.txt.
public static class StreakText
{
    public const string Prefix = "WM_STREAK_";

    /// The line for a key, with {0}, {1}... filled in. (Dialog.Clean would strip those.)
    public static string T(string key, params object[] values)
    {
        if (values.Length == 0) return Dialog.Clean(Prefix + key);
        string text = Dialog.Get(Prefix + key);
        try { return string.Format(CultureInfo.InvariantCulture, text, values); }
        catch (FormatException) { return text; }   // a typo in the dialog file
    }

    /// How a rank pass is going: "5 tries, best 1:08.400".
    public static string Tries(StreakSession s)
    {
        string tries = s.Runs == 1 ? T("ONE_TRY") : T("TRIES", s.Runs);
        return s.BestRun is long best ? T("TRIES_BEST", tries, StreakTime.Short(best)) : tries;
    }

    public static string MethodKey(PracticeMethod method) => method == PracticeMethod.RankPass ? "METHOD_RANK_PASS" : "METHOD_STREAKS";
    public static string MethodName(PracticeMethod method) => T(MethodKey(method));

    /// Shows a line as a popup.
    public static void Say(string key, params object[] values) => Streaks.StreakMessages.Say(() => T(key, values));
}
