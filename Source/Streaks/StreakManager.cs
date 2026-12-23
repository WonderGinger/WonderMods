using Celeste.Mod.WonderMods.Integration;
using Celeste.Mod.WonderMods.StreakSessions;
using Monocle;

namespace Celeste.Mod.WonderMods.Streaks;

/// Sends runs, and Undo, to the streak session, else to the free streak counter. A session
/// counts a run when it finishes, the free counter when the savestate is loaded.
public static class StreakManager
{
    static readonly RunReader runs = new(() => RoomTimerIntegration.RoomTimerIsCompleted(), () => RoomTimerIntegration.GetRoomTime(),
        () => Engine.Scene is Level { Completed: true } or Level { TimerStopped: true });
    static Run? ended;   // for the free counter

    static bool InSession => StreakSessionsManager.Session is { Parked: false };
    static bool CounterOn => WonderModsModule.Settings.StreakCounter;

    /// Every frame in a level.
    public static void Update() => Ended(runs.Update());

    /// A load or a chapter restart cuts the run short.
    public static void Interrupt() => Ended(runs.Interrupt());

    public static void CancelRun()
    {
        runs.Cancel();
        ended = null;
    }

    static void Ended(Run? run)
    {
        if (run is not Run r) return;
        if (InSession) StreakSessionsManager.OnRun(r);
        else ended = r;
    }

    /// The free counter counts the run the load ended, unless the room timer is off: SpeedrunTool
    /// goes on timing without showing it.
    public static void OnLoaded(Level level)
    {
        if (CounterOn && SessionTimer.On && !InSession && ended is Run r)
        {
            if (r.Completed) StreakCounter.Add();
            else StreakCounter.ResetCount();
        }
        StartRun(level);
    }

    public static void OnSaved(Level level) => StartRun(level);

    static void StartRun(Level level)
    {
        ended = null;
        StreakSessionsManager.OnSavestate(level);
        runs.Start();
    }

    /// A new or cleared savestate starts the free counter over.
    public static void OnCleared()
    {
        CancelRun();
        StreakCounter.Reset();
        StreakSessionsManager.OnSavestateCleared();
    }

    public static void Undo()
    {
        if (InSession) StreakSessionsManager.Undo();
        else if (CounterOn) StreakCounter.UndoCount();
    }
}
