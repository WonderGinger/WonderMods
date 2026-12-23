using Celeste.Mod.WonderMods.Integration;
using Celeste.Mod.SpeedrunTool;
using Celeste.Mod.SpeedrunTool.RoomTimer;
using Monocle;

namespace Celeste.Mod.WonderMods.Streaks;

/// Counts the runs read from the room timer, when the savestate is loaded.
public static class StreakManager
{
    static readonly RunReader runs = new(() => RoomTimerIntegration.RoomTimerIsCompleted(), () => RoomTimerIntegration.GetRoomTime(),
        () => Engine.Scene is Level { Completed: true } or Level { TimerStopped: true });
    static Run? ended;

    static bool CounterOn => WonderModsModule.Settings.StreakCounter;
    static bool TimerOn => SpeedrunToolSettings.Instance is { Enabled: true, RoomTimerType: not RoomTimerType.Off };

    /// Every frame in a level.
    public static void Update() => Ended(runs.Update());

    /// A load or a chapter restart cuts the run short.
    public static void Interrupt() => Ended(runs.Interrupt());

    public static void CancelRun()
    {
        runs.Cancel();
        ended = null;
    }

    static void Ended(Run? run) => ended = run ?? ended;

    /// Counts the run the load ended, unless the room timer is off: SpeedrunTool goes on timing
    /// without showing it.
    public static void OnLoaded()
    {
        if (CounterOn && TimerOn && ended is Run r)
        {
            if (r.Completed) StreakCounter.Add();
            else StreakCounter.ResetCount();
        }
        StartRun();
    }

    public static void OnSaved() => StartRun();

    static void StartRun()
    {
        ended = null;
        runs.Start();
    }

    /// A new or cleared savestate starts the counter over.
    public static void OnCleared()
    {
        CancelRun();
        StreakCounter.Reset();
    }

    public static void Undo()
    {
        if (CounterOn) StreakCounter.UndoCount();
    }
}
