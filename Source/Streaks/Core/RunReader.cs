using System;
using Celeste.Mod.WonderMods.StreakSessions;

namespace Celeste.Mod.WonderMods.Streaks;

/// A run that ended: whether it reached the room timer's end, and its time.
public readonly record struct Run(bool Completed, long Ticks);

/// Reads runs from SpeedrunTool's room timer. A run starts at a savestate, made or loaded, and
/// ends at the timer's end, or unfinished when something cuts it short.
public class RunReader
{
    readonly Func<bool> completed;
    readonly Func<long> roomTime;
    readonly Func<bool> stopped;
    bool running;
    long last;

    /// The last run that ended, until the next one starts.
    public Run? Ended { get; private set; }

    /// `stopped`: the level keeps no more time, as at the end of a chapter.
    public RunReader(Func<bool> completed, Func<long> roomTime, Func<bool> stopped)
    {
        this.completed = completed;
        this.roomTime = roomTime;
        this.stopped = stopped;
    }

    /// A savestate was made or loaded: the timer is at zero.
    public void Start()
    {
        running = true;
        last = 0;
        Ended = null;
    }

    /// Every frame in a level: the run that finished on it, if one did.
    public Run? Update()
    {
        if (!running) return null;
        if (completed()) return Finish();
        long time = roomTime();
        if (time < last) running = false;   // the timer was reset by something else
        last = time;
        return null;
    }

    /// The run is cut short, by a load or a chapter restart: the unfinished run, or null if the
    /// timer hadn't started.
    public Run? Interrupt()
    {
        if (!running) return null;
        if (completed()) return Finish();   // on the very frame it finished
        running = false;
        if (roomTime() != 0) Ended = new Run(false, 0);
        return Ended;
    }

    /// Forgets the run: nothing counts until the next one starts.
    public void Cancel()
    {
        running = false;
        Ended = null;
    }

    // The finish has the time of the frame before it, and the timer counts one frame more;
    // further off, the frame before wasn't seen. A level that stopped has the final time.
    Run? Finish()
    {
        running = false;
        long time = roomTime();
        if (!stopped()) time = time - last <= StreakTime.FrameTicks ? last : time - StreakTime.FrameTicks;
        Ended = new Run(true, time);
        return Ended;
    }
}
