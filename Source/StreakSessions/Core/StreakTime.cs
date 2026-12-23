using System;
using System.Globalization;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// Times as lists write them ("2:08.000", "56.5") and as the room timer counts them (ticks).
public static class StreakTime
{
    /// One frame (17 ms) in ticks.
    public const long FrameTicks = 170_000;

    /// "2:08.000", "56.5", "0:56", "1:02:03.000" → ticks; null if it isn't a time.
    public static long? Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var parts = text.Trim().Split(':');
        if (parts.Length > 3) return null;
        decimal seconds = 0;
        for (int i = 0; i < parts.Length - 1; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out int whole)) return null;
            seconds = seconds * 60 + whole;
        }
        if (!decimal.TryParse(parts[^1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal last)) return null;
        return (long)Math.Round((seconds * 60 + last) * TimeSpan.TicksPerSecond);
    }

    /// Ticks → "2:08.000" ("1:02:03.000" past an hour).
    public static string Format(long ticks)
    {
        var t = TimeSpan.FromTicks(Math.Abs(ticks));
        string s = t.ToString(t.TotalHours >= 1 ? @"h\:mm\:ss\.fff" : @"m\:ss\.fff", CultureInfo.InvariantCulture);
        return ticks < 0 ? "-" + s : s;
    }

    /// As Format, without the minutes when there are none: "26.000".
    public static string Short(long ticks) => ticks is >= 0 and < TimeSpan.TicksPerMinute
        ? TimeSpan.FromTicks(ticks).ToString(@"s\.fff", CultureInfo.InvariantCulture) : Format(ticks);

    /// A duration → "27:14" ("1:02:05" past an hour).
    public static string Clock(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{(int)t.TotalMinutes}:{t.Seconds:00}";

    /// Seconds (an offset like 5.508) → ticks.
    public static long Seconds(double seconds) => (long)Math.Round((decimal)seconds * TimeSpan.TicksPerSecond);

    /// The timestamp used in logs and as a round's id.
    public static string Stamp(DateTime t) => t.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
}
