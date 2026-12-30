using Celeste.Mod.WonderMods.Integration;
using Celeste.Mod.WonderMods.StreakSessions;
using Monocle;

namespace Celeste.Mod.WonderMods.Streaks;

/// Sends runs, and Undo, to the streak session, else to the free streak counter.
public static class StreakManager
{
    public static readonly RunReader Runs = new(() => RoomTimerIntegration.RoomTimerIsCompleted(), () => RoomTimerIntegration.GetRoomTime(),
        () => Engine.Scene is Level { Completed: true } or Level { TimerStopped: true }, () => StreakSessionsManager.Game.TimerToSave().Rooms);

    static SessionRunner Runner => StreakSessionsManager.Runner;
    static bool InSession => Runner.Session is { Parked: false };
    static bool CounterOn => WonderModsModule.Settings.StreakCounter;

    /// Every frame.
    public static void Update()
    {
        Runner.Update();
        if (Engine.Scene is not Level) return;
        if (!Runs.Reopen()) Ended(Runs.Update());
        else if (InSession) Runner.OnReopened();
        else StreakCounter.UndoCount();
    }

    /// A load cuts the run short.
    public static void Interrupt() => Ended(Runs.Interrupt());

    static void Ended(Run? run)
    {
        if (run is not Run r) return;
        if (InSession) Runner.OnRun(r);
        else if (!CounterOn || !StreakSessionsManager.Game.TimerOn()) Runs.Cancel();   // SpeedrunTool times while its timer is off too
        else if (r.Completed) StreakCounter.Add();
        else StreakCounter.ResetCount();
    }

    /// A savestate was made or loaded.
    public static void OnSavestate(Level level)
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
        if (Runs.Ended != null) Runs.Cancel();
        if (InSession) Runner.Undo();
        else if (CounterOn) StreakCounter.UndoCount();
    }
}
