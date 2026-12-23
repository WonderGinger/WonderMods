namespace Celeste.Mod.WonderMods.StreakSessions;

/// SpeedrunTool's room timer modes a segment can be timed with.
public enum SegmentTimer { NextRoom, CurrentRoom }

/// A room timer setting: its mode (null: off) and how many rooms it times (0: up to an end point).
public record RoomTimer
{
    public SegmentTimer? Mode { get; set; }
    public int Rooms { get; set; }

    public RoomTimer() { }
    public RoomTimer(SegmentTimer? mode, int rooms) { Mode = mode; Rooms = rooms; }
}

/// The player's room timer while a session uses its own. Mode and rooms are handled apart, so
/// what the player changes meanwhile stays changed.
public class TimerLoan
{
    public RoomTimer Original { get; set; } = new();
    public RoomTimer Set { get; set; } = new();

    /// Notes the player's setting (what was borrowed before, unless they changed it since) and
    /// returns the loan to apply.
    public static TimerLoan Take(TimerLoan open, RoomTimer current, RoomTimer wanted) => new()
    {
        Original = open == null ? current : open.Return(current),
        Set = new(wanted.Mode ?? current.Mode, wanted.Rooms > 0 ? wanted.Rooms : current.Rooms),
    };

    /// What to put back.
    public RoomTimer Return(RoomTimer current) => new(
        current.Mode == Set.Mode ? Original.Mode : current.Mode,
        current.Rooms == Set.Rooms ? Original.Rooms : current.Rooms);
}
