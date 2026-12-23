using Celeste.Mod.SpeedrunTool;
using Celeste.Mod.SpeedrunTool.RoomTimer;
using static Celeste.Mod.WonderMods.StreakSessions.StreakText;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// SpeedrunTool's room timer: reading it, setting it, and whether it suits a session.
public static class SessionTimer
{
    static SpeedrunToolSettings Srt => SpeedrunToolSettings.Instance;

    /// SpeedrunTool is on.
    public static bool Available => Srt is { Enabled: true };

    /// The room timer is shown.
    public static bool On => Available && Mode != null;

    public static RoomTimer Current => new(Mode, Srt.NumberOfRooms);

    static SegmentTimer? Mode => Srt.RoomTimerType switch
    {
        RoomTimerType.NextRoom => SegmentTimer.NextRoom,
        RoomTimerType.CurrentRoom => SegmentTimer.CurrentRoom,
        _ => null,
    };

    /// Current as a segment would save it: up to the end point, if there is one.
    public static RoomTimer ToSave => EndPoint.IsExist ? Current with { Rooms = 0 } : Current;

    /// Sets the mode and the room count, as SpeedrunTool's own menu would.
    public static void Apply(RoomTimer timer)
    {
        if (Srt == null || timer == Current) return;
        if (timer.Rooms > 0) Srt.NumberOfRooms = timer.Rooms;
        RoomTimerManager.SwitchRoomTimer(timer.Mode switch   // saves the settings too
        {
            SegmentTimer.NextRoom => RoomTimerType.NextRoom,
            SegmentTimer.CurrentRoom => RoomTimerType.CurrentRoom,
            _ => RoomTimerType.Off,
        });
    }

    /// An end point overrides the room count.
    public static void ClearEndPoints() => EndPoint.ClearAll();

    /// What keeps a session that needs this timer from counting.
    public static PauseReason Problem(RoomTimer needed)
    {
        if (!Available || Mode != needed.Mode) return PauseReason.RoomTimer;
        if (needed.Rooms == 0) return EndPoint.IsExist ? PauseReason.None : PauseReason.EndPoint;
        return Srt.NumberOfRooms == needed.Rooms && !EndPoint.IsExist ? PauseReason.None : PauseReason.RoomTimer;
    }

    /// "Next Room, 6 rooms".
    public static string Describe(RoomTimer timer)
    {
        if (timer.Mode is not { } mode) return T("TIMER_OFF");
        string name = T(mode == SegmentTimer.NextRoom ? "TIMER_NEXT_ROOM" : "TIMER_CURRENT_ROOM");
        return timer.Rooms switch { 0 => T("TIMER_END_POINT", name), 1 => T("TIMER_ROOM", name), int n => T("TIMER_ROOMS", name, n) };
    }
}
