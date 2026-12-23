using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Celeste.Mod.SpeedrunTool.SaveLoad;
using Celeste.Mod.WonderMods.Streaks;
using Monocle;
using static Celeste.Mod.WonderMods.StreakSessions.StreakText;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// The game side of sessions (streaks and rank passes): the files in Saves/WonderMods/streaks,
/// the session, each list's progress and the record. Free streaks (StreakCounter) are untouched without a session.
public static class StreakSessionsManager
{
    public static string Root => Path.Combine(Everest.PathSettings, "WonderMods", "streaks");
    /// The players' plans: one file each, named after the plan.
    public static string PlansFolder => Path.Combine(Root, "plans");
    /// What other tools read about each plan (the training dashboard).
    static string ExportPath(string plan) => Path.Combine(Root, "export", plan + ".csv");
    /// The standards sheet's tabs, as last downloaded (StandardsUpdater).
    public static string SheetsFolder => Path.Combine(Everest.PathSettings, "WonderMods", "standards");
    static string StatePath => Path.Combine(Root, "state.yaml");
    static string LogPath(string list) => Path.Combine(Root, "logs", list + ".csv");
    static string HistoryPath(string list) => Path.Combine(Root, list + ".html");

    /// Each plan, once per method.
    public static List<StreakList> Lists { get; private set; } = new();
    /// The plans' names.
    public static List<string> Plans => Lists.Select(l => l.Name).Distinct().ToList();
    static StreakSessionState state = new();
    static WonderModsModuleSettings Settings => WonderModsModule.Settings;   // not Celeste.Settings

    public static StreakSession Session => state.Session;
    public static bool Active => state.Session != null;

    public static void Load()
    {
        state = StreakSessionState.Load(StatePath, out string broken);
        if (broken != null) Say("SAY_BAD_STATE");
        Reload();
        // a session was left when the game closed; after a crash the player's timer isn't back yet
        Leave();
    }

    // ---- lists and rank sheets ------------------------------------------------------

    /// Reads every plan again, creating one for each category that has none, with goals from
    /// the rank sheets, and its results.
    public static void Reload()
    {
        StandardsUpdater.FetchMissing(SheetsFolder);
        var plans = new List<(string Name, string Path, StreakPlan Plan, string Error)>();
        TryFile(PlansFolder, () =>
        {
            Directory.CreateDirectory(PlansFolder);
            foreach (string path in Directory.GetFiles(PlansFolder, "*.yaml").OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                try { plans.Add((Path.GetFileNameWithoutExtension(path), path, StreakPlan.Load(path), null)); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or YamlDotNet.Core.YamlException)
                {
                    plans.Add((Path.GetFileNameWithoutExtension(path), path, null, e.Message.Split('\n')[0]));
                }
            }
            foreach (var category in Categories.Value.Where(c => plans.All(p => p.Plan?.Category != c.Id)))
            {
                var plan = new StreakPlan { Category = category.Id };
                string path = Path.Combine(PlansFolder, category.Id + ".yaml");
                if (File.Exists(path)) continue;   // a plan that can't be read keeps its name
                plan.Save(path);
                plans.Add((category.Id, path, plan, null));
            }
        });
        Lists = plans.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).SelectMany(p => Complete(p.Name, p.Path, p.Plan, p.Error)).ToList();
        foreach (var list in Lists) ReadResults(list);
    }

    static StreakCategory CategoryOf(StreakPlan plan) => Categories.Value.FirstOrDefault(c => c.Id == plan?.Category);

    /// A plan applied to its category for each method, with its rank goals looked up; written
    /// out for other tools.
    static List<StreakList> Complete(string name, string path, StreakPlan plan, string error)
    {
        var category = CategoryOf(plan);
        if (error == null && category == null) error = $"Category: '{plan?.Category}'";   // read before the dialog is loaded
        if (error != null) return StreakValues.Methods.Select(m => new StreakList { Name = name, Method = m, Path = path, Error = error }).ToList();
        var lists = StreakValues.Methods.Select(m => StreakLists.Resolve(category, plan, name, m)).ToList();
        foreach (var list in lists)
        {
            list.Path = path;
            StreakLists.ApplyRanks(list, Sheet(list));
        }
        TryFile(ExportPath(name), () => AtomicFile.Write(ExportPath(name), StreakLog.Export(lists[0])));   // the same for both
        return lists;
    }

    /// A list's results come from the log, so editing the log (by hand or in History) is
    /// all it takes to change them.
    static void ReadResults(StreakList list)
    {
        if (list == null || state.RoundOf(list) is not StreakRound round) return;
        TryFile(LogPath(list.Name), () => round.Sessions = StreakLog.RoundSessions(LogPath(list.Name), round.Id, list.Method));
    }

    static IEnumerable<string> SheetPaths(StreakList list) => list.SheetNames.Select(n => Path.Combine(SheetsFolder, n + ".csv"));

    static readonly Dictionary<string, (DateTime Written, RankSheet Sheet)> sheets = new();

    /// The list's rank sheet (its files that exist), or null when there are none. Parsed
    /// files are kept until they change.
    static RankSheet Sheet(StreakList list)
    {
        var paths = SheetPaths(list).Where(File.Exists).ToList();
        if (paths.Count == 0) return null;
        string key = string.Join("|", paths);
        var written = paths.Max(File.GetLastWriteTimeUtc);
        if (sheets.TryGetValue(key, out var cached) && cached.Written == written) return cached.Sheet;
        var sheet = new RankSheet();
        bool all = true;
        foreach (string path in paths) all &= TryFile(path, () => sheet.Add(File.ReadAllText(path)));
        if (all) sheets[key] = (written, sheet);
        return sheet;
    }

    /// Text files built into the mod whose names pass `wanted`, after their prefix: the
    /// categories ("StreakCategories.") and their quicksaves ("StreakQuicksaves.").
    static IEnumerable<string> Shipped(string prefix, Func<string, bool> wanted)
    {
        var asm = typeof(StreakSessionsManager).Assembly;
        foreach (var name in asm.GetManifestResourceNames().Where(n => n.StartsWith(prefix) && wanted(n.Substring(prefix.Length))))
        {
            using var reader = new StreamReader(asm.GetManifestResourceStream(name), System.Text.Encoding.UTF8);
            yield return reader.ReadToEnd();
        }
    }

    /// The categories shipped with the mod.
    static readonly Lazy<List<StreakCategory>> Categories = new(() => Shipped("StreakCategories.", _ => true).Select(StreakCategory.Parse).ToList());

    /// A quicksave shipped with the mod, by name; null if there's none.
    public static string ShippedQuicksave(string name) =>
        Shipped("StreakQuicksaves.", f => Path.GetFileNameWithoutExtension(f).Equals(name, StringComparison.OrdinalIgnoreCase)).FirstOrDefault();

    static StreakList Find(string plan, PracticeMethod method) => Lists.FirstOrDefault(l => l.Name == plan && l.Method == method);

    /// The session's list; null without one, or if its plan is gone.
    public static StreakList SessionList => state.Session is { } s ? Find(s.List, s.Method) : null;

    /// The list the menus show: the plan and method chosen last, else the first plan; null with
    /// no plans.
    public static StreakList MenuList => Find(Settings.StreakList, Settings.StreakMethod) ?? Lists.FirstOrDefault(l => l.Method == Settings.StreakMethod);

    /// Shows this plan and method in the menus from now on.
    public static void Choose(string plan, PracticeMethod method)
    {
        if (Settings.StreakList == plan && Settings.StreakMethod == method) return;
        (Settings.StreakList, Settings.StreakMethod) = (plan, method);
        WonderModsModule.Instance.SaveSettings();
    }

    /// The menus' plan in this method.
    public static StreakList InMethod(PracticeMethod method) => MenuList is { } list ? Find(list.Name, method) : null;

    /// Runs a file operation; a failure is said, not thrown. Returns whether it worked.
    static bool TryFile(string file, Action action, string message = "SAY_FILE_ERROR")
    {
        try { action(); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or YamlDotNet.Core.YamlException)
        {
            Logger.Warn(nameof(WonderModsModule), $"{file}: {e}");
            Say(message, Path.GetFileName(file));
            return false;
        }
    }

    /// Changes the list's plan, writes it, and reads its lists again; null if it couldn't be
    /// written.
    public static StreakList EditPlan(StreakList list, Action<StreakPlan> edit)
    {
        if (list is not { Error: null }) return null;
        StreakPlan plan = null;
        if (!TryFile(list.Path, () =>
        {
            plan = StreakPlan.Load(list.Path);
            edit(plan);
            if (CategoryOf(plan) is { } category) plan.DropStaleRoutes(category);
            plan.Save(list.Path);
        })) return null;
        var both = Complete(list.Name, list.Path, plan, null);
        Lists = Lists.SelectMany(l => l.Name != list.Name ? new[] { l } : both.Where(f => f.Method == l.Method)).ToList();
        var fresh = both.First(l => l.Method == list.Method);
        if (fresh.HasDefaultRank && Sheet(fresh) == null) Say("SAY_NO_STANDARDS", fresh.DisplayName);
        return fresh;
    }

    /// Picks a route option: its choice's segments follow it again, switched on or off.
    public static void PickRoute(StreakList list, RouteChoice choice, string option) => EditPlan(list, plan =>
    {
        plan.Routes[choice.Choice] = option;
        foreach (string segment in choice.Options.Keys.SelectMany(choice.Members))
            if (plan.Segments.TryGetValue(segment, out var mine)) mine.Played = null;
    });

    /// Switches one segment on or off.
    public static void SetPlayed(StreakList list, string segment, bool played) =>
        EditPlan(list, plan => plan.Segment(segment).Played = played ? "yes" : "no");

    // ---- progress -------------------------------------------------------------------

    /// Whether the Practice menu was used: a plan has progress.
    public static bool Used => Lists.Any(l => state.RoundOf(l) != null);

    /// The list's progress, begun if there's none yet, in the order Shuffle asks for.
    public static StreakRound Round(StreakList list)
    {
        if (list == null) return null;
        bool shuffle = list.Shuffle;
        if (state.RoundOf(list) is not StreakRound round)
        {
            round = StartRound(list);
            if (list.Error == null) Save();
            else state.Rounds.Remove(list.RoundKey);   // can't be read now: nothing to keep
        }
        else if (round.Shuffled != shuffle)
        {
            if (round.Shuffled == null) round.Shuffled = shuffle;
            else if (list.Error == null) round.Arrange(list, shuffle);
            Save();
        }
        return round;
    }

    /// Clears the list's progress, ending its session. The log keeps everything.
    public static void StartOver(StreakList list)
    {
        if (SessionList?.RoundKey == list.RoundKey && !End()) return;
        StartRound(list);
        Save();
    }

    /// A round's id is its start to the minute, so one started in the same minute as an earlier
    /// round of the list moves to the next free minute.
    static StreakRound StartRound(StreakList list)
    {
        var round = state.StartRound(list, list.Shuffle, DateTime.Now);
        var used = new HashSet<string>();
        TryFile(LogPath(list.Name), () => used = StreakLog.Sessions(LogPath(list.Name)).Select(e => e.Result.Round).ToHashSet());
        while (used.Contains(round.Id)) round.Started = round.Started.AddMinutes(1);
        return round;
    }

    // ---- the session ----------------------------------------------------------------

    /// The session's segment in its list, or null if it was renamed or removed.
    public static StreakCheckpoint Segment => SessionList?.Find(state.Session.Checkpoint);

    /// Goes to the segment and starts a session there, ending another one first. Returns whether
    /// the game is on its way.
    public static bool Start(StreakList list, StreakCheckpoint cp)
    {
        if (cp.GoalTicks == null) { Say("SAY_NO_GOAL", cp.Name); return false; }
        if (!End()) return false;
        var s = state.Session = StreakSession.Start(list, cp, Round(list).Id, DateTime.Now, list.ClockRightAway);
        return Go(s, cp);
    }

    /// The segment to play after the session's: the next one that isn't passed; null without one.
    public static StreakCheckpoint Next => SessionList is { Error: null } list ? Round(list).Next(list, state.Session.Checkpoint) : null;

    /// Goes on to the next segment, ending the session.
    public static bool StartNext()
    {
        if (!Active) return false;
        if (Next is { } next) return Start(SessionList, next);
        Say("SAY_NO_NEXT");
        return false;
    }

    /// Goes to the session's segment with its room timer set.
    static bool Go(StreakSession s, StreakCheckpoint cp)
    {
        savestate = null;   // the one there is belongs to another start
        StreakManager.CancelRun();
        BorrowTimer(s);
        leaving = Engine.Scene;
        bool going = SegmentStart.Go(cp);
        if (!going) { leaving = null; Leave(); }
        Save();
        return going;
    }

    /// Sets the room timer the session needs.
    static void BorrowTimer(StreakSession s)
    {
        if (!SessionTimer.Available || s.Timer is not { } needed) return;
        state.TimerLoan = TimerLoan.Take(state.TimerLoan, SessionTimer.Current, needed);
        SessionTimer.Apply(state.TimerLoan.Set);
        if (needed.Rooms > 0) SessionTimer.ClearEndPoints();
    }

    static void ReturnTimer()
    {
        if (state.TimerLoan is not { } loan) return;
        SessionTimer.Apply(loan.Return(SessionTimer.Current));
        state.TimerLoan = null;
    }

    public static void Pause()
    {
        if (state.Session is not { Paused: not PauseReason.Left } s) return;
        s.Pause(PauseReason.Player, DateTime.Now);
        StreakManager.CancelRun();
        ReturnTimer();
        Save();
    }

    /// Goes on with a paused session, setting its room timer again. Returns whether the game is
    /// on its way to the segment: after it was left, or its savestate is somewhere else.
    public static bool Continue()
    {
        var s = state.Session;
        if (s == null) return false;
        bool elsewhere = s.Paused is PauseReason.Left or PauseReason.Room || Engine.Scene is not Level;
        if (elsewhere && Segment == null) { Say("SAY_NO_START", s.Checkpoint); return false; }
        s.Continue(DateTime.Now);
        if (elsewhere) return Go(s, Segment);
        StreakManager.CancelRun();
        BorrowTimer(s);
        Save();
        return false;
    }

    /// The level or the game was left: the session waits for Continue, its streak lost. One that
    /// reached its target ends.
    static void Leave()
    {
        StreakManager.CancelRun();
        if (state.Session is { Reached: true } && End()) return;   // End returns the timer and saves
        if (state.Session is { } s) s.Pause(PauseReason.Left, DateTime.Now);
        else if (state.TimerLoan == null) return;
        ReturnTimer();
        Save();
    }

    /// Ends the session, if any, and writes its result to the log (where one that reached its
    /// target already is). If the log can't be written it stays, so no result is lost; returns
    /// false then.
    public static bool End()
    {
        var s = state.Session;
        if (s == null) return true;
        SessionResult result = null;
        var list = SessionList;
        if (!TryFile(LogPath(s.List), () => result = state.EndSession(LogPath(s.List), DateTime.Now), "SAY_LOG_ERROR")) return false;
        ReadResults(list);
        ReturnTimer();
        Save();
        if (result == null) return true;
        if (result.Passed && s.IsRankPass) Say("SAY_ENDED_PASSED_RUN", s.Checkpoint, StreakTime.Clock(TimeSpan.FromMinutes(result.Minutes)));
        else if (s.IsRankPass) Say(result.BestRun == null ? "SAY_ENDED_NO_RUN" : "SAY_ENDED_BEST_RUN", s.Checkpoint, StreakTime.Short(result.BestRun ?? 0));
        else if (result.Passed) Say("SAY_ENDED_PASSED", s.Checkpoint, StreakTime.Clock(TimeSpan.FromMinutes(result.Minutes)), result.Best);
        else if (result.OverTime) Say("SAY_ENDED_OVER", s.Checkpoint, result.Best);
        else Say("SAY_ENDED_FAILED", s.Checkpoint, result.Best, result.Target);
        return true;
    }

    /// A session that reached its target keeps counting, with its result shown, until it's
    /// ended: by End, a new or cleared savestate, leaving the level, or starting another one.
    static void EndIfReached() { if (state.Session?.Reached == true) End(); }

    // ---- changing a segment's setup ---------------------------------------------------

    /// Where the current savestate is; null without one, or before the session's first.
    static (AreaKey Area, string Room)? savestate;

    /// What Change Setup saves: the room timer as it's set now. Null when it's off, the segment's
    /// already, or the player's own because the session is paused.
    public static RoomTimer NewTimer => state.Session is { Parked: false, Reached: false } s && Segment != null
        && SessionTimer.On && SessionTimer.ToSave is var timer && timer != s.Timer ? timer : null;

    /// Saves the room timer as the segment's, in the plan. The streak starts over; the best and
    /// the time stay.
    public static bool ChangeSetup()
    {
        if (NewTimer is not { } timer) return false;
        var s = state.Session;
        var list = SessionList;
        var fresh = EditPlan(list, plan =>
        {
            var mine = plan.Segment(s.Checkpoint);
            mine.Timer = StreakCheckpoint.TimerText(timer.Mode.Value);
            mine.Rooms = StreakValues.RoomsText(timer.Rooms);
        });
        if (fresh == null) return false;
        if (fresh.Find(s.Checkpoint)?.RoomTimer != timer) { Say("SAY_SETUP_NOT_SAVED", list.Name); return false; }
        s.ChangeTimer(timer);
        if (state.TimerLoan != null) state.TimerLoan.Set = SessionTimer.Current;
        StreakManager.CancelRun();
        Save();
        Say("SAY_SETUP_SAVED");
        return true;
    }

    // ---- while playing ----------------------------------------------------------------

    static bool restarting;
    static Scene lastScene, leaving;

    /// Every frame: pauses the session when something doesn't suit it, and resumes it.
    public static void Update()
    {
        var scene = Engine.Scene;
        bool toMap = scene is Overworld && lastScene is not (null or Overworld);
        lastScene = scene;
        if (state.Session is not { } s) return;
        if (toMap) { Leave(); return; }   // however the level was left
        if (restarting && state.TimerLoan is { } loan) SessionTimer.Apply(loan.Set);
        restarting = false;
        // while a savestate loads, SpeedrunTool's end points may be missing
        if (scene is not Level || StateManager.Instance.State != State.None) return;
        if (leaving != null && scene != leaving)
        {
            leaving = null;   // SpeedrunTool puts the old end points back in the same chapter
            if (s.Timer is { Rooms: > 0 }) SessionTimer.ClearEndPoints();
        }
        Check(s, s.Timer == null ? PauseReason.None : SessionTimer.Problem(s.Timer));
    }

    static void Check(StreakSession s, PauseReason timer)
    {
        bool elsewhere = savestate is { } at && !(InChapter(s, at.Area) && (s.Room.Length == 0 || s.Room == at.Room));
        if (!s.Check(timer != PauseReason.None ? timer : elsewhere ? PauseReason.Room : PauseReason.None, DateTime.Now)) return;
        StreakManager.CancelRun();
        Save();
    }

    static bool InChapter(StreakSession s, AreaKey area) => SegmentStart.AreaOf(s?.Chapter) is not AreaKey chapter || chapter == area;

    /// A savestate was made or loaded: a run starts from it.
    public static void OnSavestate(Level level)
    {
        savestate = (level.Session.Area, level.Session.Level);
        if (state.Session is not { } s) return;
        Check(s, s.Paused is PauseReason.RoomTimer or PauseReason.EndPoint ? s.Paused : PauseReason.None);
        if (s.Counting) s.Begin(DateTime.Now);
    }

    /// The savestate was cleared, which a new one also does first.
    public static void OnSavestateCleared()
    {
        savestate = null;
        EndIfReached();
    }

    public static void OnLevelExit(LevelExit.Mode mode)
    {
        if (!Active) return;
        switch (mode)
        {
            case LevelExit.Mode.Restart or LevelExit.Mode.GoldenBerryRestart:
                StreakManager.Interrupt();
                restarting = state.Session.Counting;   // SpeedrunTool turns the room timer off
                break;
            // a savestate can still be loaded from the end screen; the map is what leaves it
            case LevelExit.Mode.Completed or LevelExit.Mode.CompletedInterlude:
                break;
            default:
                Leave();
                break;
        }
    }

    /// The game or the mod is closing.
    public static void OnClosing() => Leave();

    /// A run ended (from StreakManager).
    public static void OnRun(Run run)
    {
        if (state.Session is not { Counting: true } s) return;
        bool hadStreak = s.Streak > 0, counted = s.Run(run.Completed, run.Ticks, DateTime.Now);
        AfterChange(counted ? StreakLine(s)
            : run.Completed ? SlowLine(s, run.Ticks + s.OffsetTicks)
            : hadStreak ? T("SAY_RESET") : null);
    }

    /// Takes the last run back.
    public static void Undo()
    {
        if (state.Session is { Counting: true } s && s.Undo()) AfterChange(s.IsRankPass ? Tries(s) : T("SAY_UNDO", s.Streak, s.Target, s.Best));
    }

    /// "Too slow: 55.200"; a rank pass says the rank it reached and how far off it was.
    static string SlowLine(StreakSession s, long time)
    {
        if (!s.IsRankPass) return T("SAY_SLOW", StreakTime.Short(time));
        string gap = StreakTime.Short(time - s.GoalTicks);
        return Segment?.RankOf(time) is string rank ? T("SAY_RUN_RANK", StreakTime.Short(time), rank, gap) : T("SAY_RUN", StreakTime.Short(time), gap);
    }

    static string StreakLine(StreakSession s) => s.IsRankPass ? Tries(s) : T("SAY_STREAK", s.Streak, s.Target, s.Best);

    static void AfterChange(string message)
    {
        var s = state.Session;
        bool reachedNow = s.Reached && !s.Recorded;
        if (s.Reached || s.Recorded)
        {
            TryFile(LogPath(s.List), () => state.Record(LogPath(s.List), DateTime.Now));
            ReadResults(SessionList);
        }
        Save();
        if (reachedNow)
            message = s.OverTime(DateTime.Now) ? T("SAY_OVER", s.Checkpoint, s.Target) : T("SAY_PASSED", s.Checkpoint, StreakTime.Clock(s.Elapsed(DateTime.Now)));
        if (message != null) StreakMessages.Say(message);
    }

    static void Save() => TryFile(StatePath, () => state.Save(StatePath, DateTime.Now));

    // ---- results and files ----------------------------------------------------------

    public static void CopyResults(StreakList list)
    {
        TextInput.SetClipboardText(StreakLog.CopyRows(list, Round(list)));
        Say("SAY_COPIED");
    }

    public static void OpenFolder() => Open(Root);

    /// Writes the list's history page from its log and opens it.
    public static void OpenHistory(StreakList list)
    {
        if (TryFile(HistoryPath(list.Name), () => AtomicFile.Write(HistoryPath(list.Name), StreakLog.Html(list.DisplayName, LogPath(list.Name)))))
            Open(HistoryPath(list.Name));
    }

    /// The results since the list was started, with their log lines, in the order they were written.
    public static List<(string Line, SessionResult Result)> History(StreakList list)
    {
        var history = new List<(string, SessionResult)>();
        string id = Round(list).Id;
        TryFile(LogPath(list.Name), () => history = StreakLog.Sessions(LogPath(list.Name)).Where(e => e.Result.Round == id && e.Result.Method == list.Method).ToList());
        return history;
    }

    /// The session's own result, which only the session changes.
    public static bool IsRunning(string line) => line != null && line == state.Session?.Logged;

    public static void DeleteResult(StreakList list, string line)
    {
        if (IsRunning(line)) return;
        string path = LogPath(list.Name);
        bool there = false;
        if (TryFile(path, () =>
        {
            there = StreakLog.Sessions(path).Any(e => e.Line == line);
            if (there) StreakLog.Put(path, line, null);
        })) Say(there ? "SAY_DELETED" : "SAY_ALREADY_DELETED");
        ReadResults(list);
    }

    /// Opens a folder or file with the system's default program.
    static void Open(string path)
    {
        try
        {
            Directory.CreateDirectory(Root);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is InvalidOperationException)
        {
            Say("SAY_FILE_ERROR", path);
        }
    }
}
