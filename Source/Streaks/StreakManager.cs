using Celeste.Mod.WonderMods.Integration;
using Celeste.Mod.WonderMods.StreakSessions;
using Monocle;

namespace Celeste.Mod.WonderMods.Streaks;

/// Sends runs, and Undo, to the streak session, else to the free streak counter. A session
/// counts a run when it finishes, the free counter when the savestate is loaded.
public static class StreakManager
{
    public static readonly RunReader Runs = new(() => RoomTimerIntegration.RoomTimerIsCompleted(), () => RoomTimerIntegration.GetRoomTime(),
        () => Engine.Scene is Level { Completed: true } or Level { TimerStopped: true });

    static SessionRunner Runner => StreakSessionsManager.Runner;
    static bool InSession => Runner.Session is { Parked: false };
    static bool CounterOn => WonderModsModule.Settings.StreakCounter;

    /// Every frame.
    public static void Update()
    {
        Runner.Update();
        if (Engine.Scene is Level) Ended(Runs.Update());
    }

    /// A load cuts the run short.
    public static void Interrupt() => Ended(Runs.Interrupt());

    static void Ended(Run? run)
    {
        if (run is not Run r || !InSession) return;
        Runs.Cancel();   // counted here, not by the free counter
        Runner.OnRun(r);
    }

    /// The free counter counts the run the load ended, unless the room timer is off: SpeedrunTool
    /// goes on timing without showing it.
    public static void OnLoaded(Level level)
    {
        if (CounterOn && StreakSessionsManager.Game.TimerOn() && !InSession && Runs.Ended is Run r)
        {
            if (r.Completed) StreakCounter.Add();
            else StreakCounter.ResetCount();
        }
        OnSaved(level);
    }

    public static void OnSaved(Level level)
    {
        Runner.OnSavestate(SegmentStart.ChapterOf(level.Session.Area), level.Session.Level);
        Runs.Start();
    }

    /// A new or cleared savestate starts the free counter over.
    public static void OnCleared()
    {
        Runs.Cancel();
        StreakCounter.Reset();
        Runner.OnSavestateCleared();
    }

    public static void OnLevelExit(LevelExit.Mode mode)
    {
        if (Runner.Session == null) return;
        switch (mode)
        {
            case LevelExit.Mode.Restart or LevelExit.Mode.GoldenBerryRestart:
                Interrupt();
                Runner.OnRestart();
                break;
            // a savestate can still be loaded from the end screen; the map is what leaves it
            case LevelExit.Mode.Completed or LevelExit.Mode.CompletedInterlude:
                break;
            default:
                Runner.Leave();
                break;
        }
    }

    public static void Undo()
    {
        if (InSession) Runner.Undo();
        else if (CounterOn) StreakCounter.UndoCount();
    }
}
