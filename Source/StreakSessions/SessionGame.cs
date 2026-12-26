using System;
using Celeste.Mod.SpeedrunTool;
using Celeste.Mod.SpeedrunTool.RoomTimer;
using Celeste.Mod.SpeedrunTool.SaveLoad;
using Celeste.Mod.WonderMods.Streaks;
using Monocle;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// The game and SpeedrunTool, for the session.
public class SessionGame : ISessionGame
{
    static SpeedrunToolSettings Srt => SpeedrunToolSettings.Instance;

    public DateTime Now => DateTime.Now;
    public object Level => Engine.Scene as Level;
    public bool OnMap => Engine.Scene is Overworld;
    public bool SavestateBusy => StateManager.Instance.State != State.None;

    public bool GoTo(StreakSegment segment) => SegmentStart.Go(segment);

    public bool TimerAvailable => Srt is { Enabled: true };

    public RoomTimer Timer => new(Srt.RoomTimerType switch
    {
        RoomTimerType.NextRoom => SegmentTimer.NextRoom,
        RoomTimerType.CurrentRoom => SegmentTimer.CurrentRoom,
        _ => null,
    }, Srt.NumberOfRooms);

    /// Sets the mode and the room count, as SpeedrunTool's own menu would.
    public void SetTimer(RoomTimer timer)
    {
        if (Srt == null || timer == Timer) return;
        if (timer.Rooms > 0) Srt.NumberOfRooms = timer.Rooms;
        RoomTimerManager.SwitchRoomTimer(timer.Mode switch   // saves the settings too
        {
            SegmentTimer.NextRoom => RoomTimerType.NextRoom,
            SegmentTimer.CurrentRoom => RoomTimerType.CurrentRoom,
            _ => RoomTimerType.Off,
        });
    }

    public bool HasEndPoint => EndPoint.IsExist;
    public void ClearEndPoints() => EndPoint.ClearAll();

    public void Say(Func<string> message) => StreakMessages.Say(message);
    public void Warn(string message) => Logger.Warn(nameof(WonderModsModule), message);
}
