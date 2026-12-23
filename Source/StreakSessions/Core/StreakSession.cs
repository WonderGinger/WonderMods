using System;
using System.Collections.Generic;
using System.Linq;
using YamlDotNet.Serialization;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// How a session ended, for the log and the list's progress.
public class SessionResult
{
    /// The round's id (its start).
    public string Round { get; set; } = "";
    public PracticeMethod Method { get; set; }
    public string Checkpoint { get; set; } = "";
    public string Goal { get; set; } = "";
    public int? LimitMinutes { get; set; }
    public int Target { get; set; }
    /// The fastest finished run, as the goal counts it; null without one.
    public long? BestRun { get; set; }
    public int Best { get; set; }
    public bool ReachedTarget { get; set; }
    public bool OverTime { get; set; }
    /// Minutes on the clock: to the pass, or to the end.
    public double Minutes { get; set; }
    /// Minutes played in all, pauses left out; null in logs from before it was written.
    public double? Played { get; set; }
    public DateTime Started { get; set; }
    public DateTime Ended { get; set; }

    public const string OverTimeLimit = "over time limit", BelowTarget = "streak below target";

    [YamlIgnore] public bool Passed => ReachedTarget && !OverTime;
    [YamlIgnore] public string Result => Passed ? "pass" : "fail";

    /// The goal it was played at; null if it can't be read.
    long? GoalTicks => StreakTime.Parse((Goal ?? "").Split(" (")[0]);

    /// Whether it passes at this goal, which may have changed since: a rank pass with a run that's
    /// fast enough, a streak that was passed at the same goal or a harder one.
    public bool Meets(long? goal)
    {
        if (goal is not long now) return Passed;
        if (Method == PracticeMethod.RankPass && BestRun is long run) return run <= now;
        return Passed && (GoalTicks is not long then || then <= now);
    }
    [YamlIgnore] public string Reasons => string.Join("; ", new[] { OverTime ? OverTimeLimit : null, ReachedTarget ? null : BelowTarget }.Where(r => r != null));
}

/// Why a session is paused. After Player and Left it waits for Continue; the others end by
/// themselves once what's wrong is put right.
public enum PauseReason { None, Player, Left, RoomTimer, EndPoint, Room }

/// One segment played until the target streak is reached or the session is ended. Going over
/// the time limit marks it failed but doesn't end it. Times are measured in time played, which
/// stands still while it's paused.
public class StreakSession
{
    public string List { get; set; } = "";
    public PracticeMethod Method { get; set; }
    public string Round { get; set; } = "";
    public string Checkpoint { get; set; } = "";
    public string Goal { get; set; } = "";
    public long GoalTicks { get; set; }
    public long OffsetTicks { get; set; }
    public int Target { get; set; } = 3;
    public int? LimitMinutes { get; set; }
    /// The segment's chapter, the room its runs start in ("" for any) and the room timer it
    /// needs (null until it's set up).
    public string Chapter { get; set; } = "";
    public string Room { get; set; } = "";
    public RoomTimer Timer { get; set; }
    /// The limit counts from the beginning, not from the first good run.
    public bool ClockRightAway { get; set; }
    public DateTime Started { get; set; }
    public PauseReason Paused { get; set; }

    /// Time played up to RunningSince, which is null while it isn't running.
    public long PlayedTicks { get; set; }
    public DateTime? RunningSince { get; set; }
    public bool Begun { get; set; }
    /// Time played when the clock started, and when the target was reached.
    public long? ClockAt { get; set; }
    public long? ReachedAt { get; set; }

    public int Streak { get; set; }
    public int Best { get; set; }
    /// Runs, counted or not.
    public int Runs { get; set; }
    /// The fastest finished run, with the offset.
    public long? BestRun { get; set; }
    /// Its row in the log, once written (StreakSessionState.Record).
    public string Logged { get; set; }

    [YamlIgnore] public bool Recorded => Logged != null;
    [YamlIgnore] public bool Reached => ReachedAt != null;
    [YamlIgnore] public bool Counting => Paused == PauseReason.None;
    /// Paused until Continue.
    [YamlIgnore] public bool Parked => Paused is PauseReason.Player or PauseReason.Left;
    [YamlIgnore] public bool HasProgress => !Reached && (Runs > 0 || Best > 0);
    [YamlIgnore] public bool IsRankPass => Method == PracticeMethod.RankPass;

    readonly Stack<(int Streak, int Best, long? BestRun, long? Clock, long? Reached)> undo = new();

    public static StreakSession Start(StreakList list, StreakCheckpoint cp, string round, DateTime now, bool clockRightAway = false) => new()
    {
        List = list.Name, Method = list.Method, Round = round, Checkpoint = cp.Name, Goal = cp.GoalText,
        GoalTicks = cp.GoalTicks ?? throw new ArgumentException($"{cp.Name} has no goal"),
        OffsetTicks = StreakTime.Seconds(cp.Offset), Target = Math.Max(1, list.Target),
        LimitMinutes = cp.LimitMinutes(list.LimitTimes), Started = now,
        ClockRightAway = clockRightAway, Chapter = cp.Chapter, Room = cp.StartRoom, Timer = cp.RoomTimer,
    };

    // ---- time -------------------------------------------------------------------------

    /// The first savestate: from here on, time is played.
    public void Begin(DateTime now)
    {
        if (Begun) return;
        Begun = true;
        if (ClockRightAway) ClockAt = PlayedTicks;
        if (Paused == PauseReason.None) RunningSince = now;
    }

    // in UTC, so a clock change isn't time played
    long PlayedAt(DateTime now) => PlayedTicks + (RunningSince is DateTime since ? Math.Max(0, (now.ToUniversalTime() - since.ToUniversalTime()).Ticks) : 0);

    public TimeSpan Played(DateTime now) => TimeSpan.FromTicks(PlayedAt(now));

    /// Pauses, or changes the reason. What the player paused, or left, stays that way.
    public void Pause(PauseReason reason, DateTime now)
    {
        if (reason == PauseReason.None) return;
        if (Parked && reason != PauseReason.Left) return;
        Paused = reason;
        PlayedTicks = PlayedAt(now);
        RunningSince = null;
        if (reason != PauseReason.Left) return;
        Streak = 0;
        undo.Clear();
    }

    public void Continue(DateTime now)
    {
        Paused = PauseReason.None;
        if (Begun) RunningSince ??= now;
    }

    /// Pauses for a reason found while playing, or ends such a pause when there's none any
    /// more. Returns whether it changed.
    public bool Check(PauseReason problem, DateTime now)
    {
        if (Parked || problem == Paused) return false;
        if (problem == PauseReason.None) Continue(now);
        else Pause(problem, now);
        return true;
    }

    /// Runs timed another way don't belong to the same streak.
    public void ChangeTimer(RoomTimer timer)
    {
        Timer = timer;
        Streak = 0;
        undo.Clear();
    }

    /// On the clock: from its start to the target (or now).
    public TimeSpan Elapsed(DateTime now) => ClockAt is long c ? TimeSpan.FromTicks((ReachedAt ?? PlayedAt(now)) - c) : TimeSpan.Zero;

    public bool OverTime(DateTime now) => Left(now) < TimeSpan.Zero;

    /// Time left on the limit (negative once over); null without a limit.
    public TimeSpan? Left(DateTime now) => LimitMinutes is int m ? TimeSpan.FromMinutes(m) - Elapsed(now) : null;

    // ---- runs -------------------------------------------------------------------------

    /// A run ended: it counts if completed at or under the goal (after the offset), else the
    /// streak resets. Returns whether it counted.
    public bool Run(bool completed, long roomTicks, DateTime now)
    {
        long time = roomTicks + OffsetTicks;
        bool counts = completed && time <= GoalTicks;
        if (counts) Add(now); else Reset(now);
        if (completed) BestRun = Math.Min(BestRun ?? time, time);
        return counts;
    }

    public void Add(DateTime now)
    {
        Remember(now);
        Streak++;
        ClockAt ??= PlayedAt(now);
        Best = Math.Max(Best, Streak);
        if (Streak >= Target) ReachedAt ??= PlayedAt(now);
    }

    public void Reset(DateTime now)
    {
        Remember(now);
        Streak = 0;
    }

    public bool Undo()
    {
        if (undo.Count == 0) return false;
        Runs--;
        (Streak, Best, BestRun, ClockAt, ReachedAt) = undo.Pop();
        return true;
    }

    void Remember(DateTime now)
    {
        Begin(now);
        Runs++;
        undo.Push((Streak, Best, BestRun, ClockAt, ReachedAt));
    }

    public SessionResult Finish(DateTime now) => new()
    {
        Round = Round, Method = Method, Checkpoint = Checkpoint, BestRun = BestRun, Goal = Goal, LimitMinutes = LimitMinutes, Target = Target,
        Best = Best, ReachedTarget = Reached, OverTime = OverTime(now), Minutes = Math.Round(Elapsed(now).TotalMinutes, 2),
        Played = Math.Round(Played(now).TotalMinutes, 2), Started = Started, Ended = now,
    };
}
