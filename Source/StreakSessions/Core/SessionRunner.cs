using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Celeste.Mod.WonderMods.Streaks;
using static Celeste.Mod.WonderMods.StreakSessions.StreakText;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// Runs the session: told what happens in the game, it starts, pauses and ends the session, lends
/// it the room timer, and keeps each list's progress (state.yaml) and the logs.
public class SessionRunner
{
    readonly ISessionGame game;
    readonly RunReader runs;
    readonly string folder;
    readonly Func<string, PracticeMethod, StreakList> find;
    readonly Func<StreakList, Action<StreakPlan>, StreakList> edit;
    StreakSessionState state = new();

    /// `find`: a plan's list for a method, or null. `edit`: changes a list's plan and returns its
    /// new list, or null if it couldn't be written.
    public SessionRunner(ISessionGame game, RunReader runs, string folder,
        Func<string, PracticeMethod, StreakList> find, Func<StreakList, Action<StreakPlan>, StreakList> edit)
    {
        this.game = game;
        this.runs = runs;
        this.folder = folder;
        this.find = find;
        this.edit = edit;
    }

    string StatePath => Path.Combine(folder, "state.yaml");
    public string LogPath(string plan) => Path.Combine(folder, "logs", plan + ".csv");

    public StreakSession Session => state.Session;
    /// The session's list; null without one, or if its plan is gone.
    public StreakList List => state.Session is { } s ? find(s.List, s.Method) : null;
    /// The session's segment in its list, or null if it was renamed or removed.
    public StreakSegment Segment => List?.Find(state.Session.Segment);
    /// A run of the session finished, and the next one hasn't been loaded.
    public bool BetweenRuns { get; private set; }

    /// Reads what was saved. Once the lists are read, Leave: the session was left when the game
    /// closed, and after a crash the player's timer isn't back yet.
    public void Load()
    {
        state = StreakSessionState.Load(StatePath, out string broken);
        if (broken != null) game.Say("SAY_BAD_STATE");
    }

    void Save() => game.TryFile(StatePath, () => state.Save(StatePath, game.Now));

    // ---- progress and results -------------------------------------------------------

    /// The list was started, now or before.
    public bool HasProgress(StreakList list) => state.RoundOf(list) != null;

    /// The list's progress, begun if there's none yet, in the order Shuffle asks for.
    public StreakRound Round(StreakList list)
    {
        if (list == null) return null;
        if (state.RoundOf(list) is not { } round)
        {
            round = StartRound(list);
            if (list.Error == null) Save();
            else state.Rounds.Remove(list.RoundKey);   // can't be read now: nothing to keep
        }
        else if (round.Shuffled != list.Shuffle)
        {
            if (round.Shuffled == null) round.Shuffled = list.Shuffle;
            else if (list.Error == null) round.Arrange(list, list.Shuffle);
            Save();
        }
        return round;
    }

    /// Clears the list's progress, ending its session. The log keeps everything.
    public void StartOver(StreakList list)
    {
        if (List?.RoundKey == list.RoundKey && !End()) return;
        StartRound(list);
        Save();
    }

    /// A round's id is its start to the minute, so one started in the same minute as an earlier
    /// round of the list moves to the next free minute.
    StreakRound StartRound(StreakList list)
    {
        var round = state.StartRound(list, list.Shuffle, game.Now);
        var used = new HashSet<string>();
        game.TryFile(LogPath(list.Name), () => used = StreakLog.Sessions(LogPath(list.Name)).Select(e => e.Result.Round).ToHashSet());
        while (used.Contains(round.Id)) round.Started = round.Started.AddMinutes(1);
        return round;
    }

    /// A list's results come from the log, so editing the log (by hand or in History) is
    /// all it takes to change them.
    public void ReadResults(StreakList list)
    {
        if (list == null || state.RoundOf(list) is not { } round) return;
        game.TryFile(LogPath(list.Name), () => round.Sessions = StreakLog.RoundSessions(LogPath(list.Name), round.Id, list.Method));
    }

    /// The results since the list was started, with their log lines, in the order they were written.
    public List<(string Line, SessionResult Result)> History(StreakList list)
    {
        var history = new List<(string, SessionResult)>();
        string id = Round(list).Id;
        game.TryFile(LogPath(list.Name), () => history = StreakLog.Sessions(LogPath(list.Name)).Where(e => e.Result.Round == id && e.Result.Method == list.Method).ToList());
        return history;
    }

    /// The session's own result, which only the session changes.
    public bool IsRunning(string line) => line != null && line == state.Session?.Logged;

    public void DeleteResult(StreakList list, string line)
    {
        if (IsRunning(line)) return;
        string path = LogPath(list.Name);
        bool there = false;
        if (game.TryFile(path, () =>
        {
            there = StreakLog.Sessions(path).Any(e => e.Line == line);
            if (there) StreakLog.Put(path, line, null);
        })) game.Say(there ? "SAY_DELETED" : "SAY_ALREADY_DELETED");
        ReadResults(list);
    }

    // ---- starting and ending --------------------------------------------------------

    /// Goes to the segment and starts a session there, ending another one first. Returns whether
    /// the game is on its way.
    public bool Start(StreakList list, StreakSegment segment)
    {
        if (segment.GoalTicks == null) { game.Say("SAY_NO_GOAL", segment.Name); return false; }
        if (!End()) return false;
        state.Session = StreakSession.Start(list, segment, Round(list).Id, game.Now);
        return Go(segment);
    }

    /// The segment to play after the session's: the next one that isn't passed; null without one.
    public StreakSegment Next => List is { Error: null } list ? Round(list).Next(list, state.Session.Segment) : null;

    /// Goes on to the next segment, ending the session.
    public bool StartNext()
    {
        if (state.Session == null) return false;
        if (Next is { } next) return Start(List, next);
        game.Say("SAY_NO_NEXT");
        return false;
    }

    /// Goes to the session's segment with its room timer set.
    bool Go(StreakSegment segment)
    {
        savestate = null;   // the one there is belongs to another start
        BetweenRuns = false;
        runs.Cancel();
        BorrowTimer();
        going = (true, game.Level);
        bool onItsWay = game.GoTo(segment);
        if (!onItsWay) { going = default; Leave(); }
        Save();
        return onItsWay;
    }

    /// Ends the session, if any, and writes its result to the log (where one that reached its
    /// target already is). If the log can't be written it stays, so no result is lost; returns
    /// false then.
    public bool End()
    {
        if (state.Session is not { } s) return true;
        SessionResult result = null;
        var list = List;
        if (!game.TryFile(LogPath(s.List), () => result = state.EndSession(LogPath(s.List), game.Now), "SAY_LOG_ERROR")) return false;
        runs.Cancel();
        ReadResults(list);
        ReturnTimer();
        Save();
        if (result != null) game.Say(() => EndedText(s.Segment, Standing.Of(result)));
        return true;
    }

    // ---- pausing --------------------------------------------------------------------

    public void Pause()
    {
        if (state.Session is not { Paused: not PauseReason.Left } s) return;
        s.Pause(PauseReason.Player, game.Now);
        runs.Cancel();
        ReturnTimer();
        Save();
    }

    /// Goes on with a paused session, setting its room timer again. Returns whether the game is
    /// on its way to the segment: after it was left, or its savestate is somewhere else.
    public bool Continue()
    {
        if (state.Session is not { } s) return false;
        bool elsewhere = s.Paused is PauseReason.Left or PauseReason.Room || game.Level == null;
        if (elsewhere && Segment == null) { game.Say("SAY_NO_START", s.Segment); return false; }
        s.Continue(game.Now);
        if (elsewhere) return Go(Segment);
        runs.Cancel();
        BorrowTimer();
        Save();
        return false;
    }

    /// The level or the game was left: the session waits for Continue, its streak lost. One that
    /// reached its target ends.
    public void Leave()
    {
        runs.Cancel();
        if (state.Session is { Reached: true } && End()) return;   // End returns the timer and saves
        if (state.Session is { } s) s.Pause(PauseReason.Left, game.Now);
        else if (state.TimerLoan == null) return;
        ReturnTimer();
        Save();
    }

    // ---- the room timer -------------------------------------------------------------

    /// Sets the room timer the session needs.
    void BorrowTimer()
    {
        if (!game.TimerAvailable || state.Session.Timer is not { } needed) return;
        state.TimerLoan = TimerLoan.Take(state.TimerLoan, game.Timer, needed);
        game.SetTimer(state.TimerLoan.Set);
        if (needed.Rooms > 0) game.ClearEndPoints();
    }

    void ReturnTimer()
    {
        if (state.TimerLoan is not { } loan) return;
        game.SetTimer(loan.Return(game.Timer));
        state.TimerLoan = null;
    }

    /// What Change Setup saves: the room timer as it's set now. Null when it's off, the segment's
    /// already, or the player's own because the session is paused.
    public RoomTimer NewTimer => state.Session is { Parked: false, Reached: false } s && Segment != null
        && game.TimerOn() && game.TimerToSave() is var timer && timer != s.Timer ? timer : null;

    /// Saves the room timer as the segment's, in the plan. The streak starts over; the best and
    /// the time stay.
    public bool ChangeSetup()
    {
        if (NewTimer is not { } timer) return false;
        var s = state.Session;
        var list = List;
        var fresh = edit(list, plan =>
        {
            var mine = plan.Segment(s.Segment);
            mine.Timer = StreakSegment.TimerText(timer.Mode.Value);
            mine.Rooms = StreakValues.RoomsText(timer.Rooms);
        });
        if (fresh == null) return false;
        if (fresh.Find(s.Segment)?.RoomTimer != timer) { game.Say("SAY_SETUP_NOT_SAVED", list.Name); return false; }
        s.ChangeTimer(timer);
        if (state.TimerLoan != null) state.TimerLoan.Set = game.Timer;
        runs.Cancel();
        Save();
        game.Say("SAY_SETUP_SAVED");
        return true;
    }

    // ---- while playing --------------------------------------------------------------

    /// Where the current savestate is; null without one, or before the session's first.
    (string Chapter, string Room)? savestate;
    /// On the way to a segment, from this level (null: from outside one).
    (bool On, object From) going;
    bool restarting;
    bool wasOnMap = true;

    /// Every frame: pauses the session when something doesn't suit it, and resumes it.
    public void Update()
    {
        bool toMap = game.OnMap && !wasOnMap;
        wasOnMap = game.OnMap;
        if (state.Session is not { } s) return;
        if (toMap) { Leave(); return; }   // however the level was left
        if (restarting && state.TimerLoan is { } loan) game.SetTimer(loan.Set);
        restarting = false;
        if (game.Level is not { } level || game.SavestateBusy) return;
        if (going.On && level != going.From)
        {
            going = default;   // SpeedrunTool puts the old end points back in the same chapter
            if (s.Timer is { Rooms: > 0 }) game.ClearEndPoints();
        }
        var needed = s.Timer;
        if (needed is { Rooms: > 0 } && s.Counting && runs.Started) needed = needed with { Rooms = game.Timer.Rooms };
        Check(needed == null ? PauseReason.None : game.TimerProblem(needed));
    }

    void Check(PauseReason timer)
    {
        var s = state.Session;
        bool elsewhere = savestate is { } at && !(IsChapter(s.Chapter, at.Chapter) && (s.Room.Length == 0 || s.Room == at.Room));
        if (!s.Check(timer != PauseReason.None ? timer : elsewhere ? PauseReason.Room : PauseReason.None, game.Now)) return;
        runs.Cancel();
        Save();
    }

    static bool IsChapter(string wanted, string chapter) => wanted.Length == 0 || wanted.Trim().Equals(chapter, StringComparison.OrdinalIgnoreCase);

    /// A savestate was made or loaded in this chapter ("1A") and room: a run starts from it.
    public void OnSavestate(string chapter, string room)
    {
        savestate = (chapter, room);
        BetweenRuns = false;
        if (state.Session is not { } s) return;
        Check(s.Paused is PauseReason.RoomTimer or PauseReason.EndPoint ? s.Paused : PauseReason.None);
        if (!s.Counting) return;
        if (state.TimerLoan is { } loan) game.SetTimer(loan.Set);
        s.Begin(game.Now);
    }

    /// The savestate was cleared, which a new one also does first. A session that reached its
    /// target goes on until then, or until it's ended or left.
    public void OnSavestateCleared()
    {
        savestate = null;
        if (state.Session?.Reached == true) End();
    }

    /// The chapter is restarting, for which SpeedrunTool turns the room timer off.
    public void OnRestart()
    {
        restarting = state.Session?.Counting == true;
        BetweenRuns = false;
    }

    /// A run ended.
    public void OnRun(Run run)
    {
        if (state.Session is not { Counting: true } s) return;
        BetweenRuns = run.Completed;
        bool counted = s.Run(run.Completed, run.Ticks, game.Now);
        long time = run.Ticks + s.OffsetTicks;
        AfterChange(run.Completed && !counted ? T("SAY_SLOW", StreakTime.Short(time), StreakTime.Short(time - s.GoalTicks)) : null);
    }

    /// The last run goes on after all.
    public void OnReopened()
    {
        BetweenRuns = false;
        if (TakeBack()) AfterChange(null);
    }

    /// Takes the last run back.
    public void Undo()
    {
        if (!TakeBack()) return;
        var s = state.Session;
        AfterChange(s.IsRankPass ? Tries(Standing.Of(s, game.Now)) : T("SAY_UNDO", s.Streak, s.Target, s.Best));
    }

    bool TakeBack() => state.Session is { Counting: true } s && s.Undo();

    void AfterChange(string message)
    {
        var s = state.Session;
        bool reachedNow = s.Reached && !s.Recorded;
        if (s.Reached || s.Recorded)
        {
            game.TryFile(LogPath(s.List), () => state.Record(LogPath(s.List), game.Now));
            ReadResults(List);
        }
        Save();
        if (reachedNow)
            message = Standing.Of(s, game.Now) is { Passed: true } standing ? T("SAY_PASSED", s.Segment, PassedIn(standing)) : T("SAY_OVER", s.Segment, s.Target);
        if (message != null) game.Say(() => message);
    }
}
