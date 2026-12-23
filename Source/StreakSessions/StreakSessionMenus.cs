using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Celeste.Mod.SpeedrunTool.SaveLoad;
using Microsoft.Xna.Framework;
using Monocle;
using static Celeste.Mod.WonderMods.StreakSessions.StreakText;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// The Practice menu, opened from Mod Options → Wonder Mods, the pause menu or its hotkey:
/// - the menu: the methods with their progress, and Settings;
/// - a method's list: every segment with its result (choosing one starts it), History and Start Over;
/// - the session, shown first while there is one.
/// The text is in Dialog/English.txt (StreakText).
public static class StreakSessionMenus
{
    /// Where the screens were opened: what Back goes to, and the level if closing them goes on
    /// playing (not over Mod Options, whose own menu is under them).
    record Place(Scene Scene, Action Back, Level Level);

    // ---- Mod Options → Wonder Mods ------------------------------------------------------

    public static void AddOptions(TextMenu options)
    {
        var settings = WonderModsModule.Settings;
        options.Add(Button("OPEN", () => OpenFromOptions(options)));
        options.Add(new TextMenu.OnOff(T("FREE_COUNTER"), settings.StreakCounter).Change(on => settings.StreakCounter = on));
    }

    /// Opens the screens over Mod Options the way Everest opens its key config: the options
    /// stop taking input (and are hidden) until they're closed.
    static void OpenFromOptions(TextMenu options)
    {
        var scene = Engine.Scene;
        options.Focused = options.Visible = false;
        // at the end of the frame, so the press that closed the screens doesn't close the options too
        Open(new Place(scene, () => scene.OnEndOfFrame += () => options.Focused = options.Visible = true, null));
        scene.OnEndOfFrame += () => scene.Entities.UpdateLists();
    }

    // ---- the pause menu ---------------------------------------------------------------

    /// The pause menu's labels below its gap (Restart Chapter, Return to Map).
    static readonly string[] Exits = { "menu_pause_restartarea", "menu_pause_return" };

    /// Adds Practice at the end of the pause menu's top section, above the gap, once it has been
    /// opened. Like the game's Options button, it swaps the pause menu for its own and
    /// reopens it on Back.
    public static void AddPauseButton(Level level, TextMenu menu, bool minimal)
    {
        if (!StreakSessionsManager.Active && !StreakSessionsManager.Used) return;
        var button = new TextMenu.Button(Dialog.Clean(DialogIds.PracticeId));
        button.Pressed(() =>
        {
            int returnIndex = menu.IndexOf(button);
            menu.RemoveSelf();
            level.PauseMainMenuOpen = false;
            Open(new Place(level, () => level.Pause(returnIndex, minimal, false), level));
        });
        var bottom = Exits.Select(k => Dialog.Clean(k)).ToHashSet();
        int at = menu.Items.FindIndex(i => i is TextMenu.Button b && bottom.Contains(b.Label));
        if (at < 0) { menu.Add(button); return; }
        while (at > 0 && !menu.Items[at - 1].Hoverable) at--;   // the gap's spacer
        menu.Insert(at, button);
    }

    /// Pauses the game with the Practice menu instead of the pause menu; Back goes on playing.
    public static void OpenFromGame(Level level)
    {
        if (!level.CanPause || StateManager.Instance.State != State.None) return;
        level.wasPaused = true;   // ends the pause effects once unpaused
        level.StartPauseEffects();
        level.Paused = true;
        Open(new Place(level, level.Unpause, level));
    }

    static void Open(Place place)
    {
        StreakSessionsManager.Reload();
        if (StreakSessionsManager.Active) OpenSession(place);
        else OpenPractice(place);
    }

    // ---- building blocks --------------------------------------------------------------

    /// A menu of its own, going back on Back, Esc or Pause.
    static TextMenu Page(string title, Action back)
    {
        var menu = new TextMenu { InnerContent = TextMenu.InnerContentMode.TwoColumn };
        menu.OnESC = menu.OnCancel = menu.OnPause = () =>
        {
            Audio.Play(SFX.ui_main_button_back);
            menu.RemoveSelf();
            back();
        };
        menu.Add(new TextMenu.Header(title));
        return menu;
    }

    /// Shows a menu with an item selected (default: the first that can be), as if moved to.
    static void Show(Scene scene, TextMenu menu, int selection = -1)
    {
        menu.Selection = selection >= 0 ? selection : menu.Items.FindIndex(i => i.Hoverable);
        menu.Current?.OnEnter?.Invoke();
        scene.Add(menu);
    }

    static TextMenu.Button Button(string key, Action pressed) => (TextMenu.Button)new TextMenu.Button(T(key)).Pressed(pressed);

    static void Info(TextMenu menu, string key, params (string, Color)[] value) => menu.Add(new RowButton(T(key), value) { Selectable = false });

    /// Asks before doing something, under the same name as what asked.
    static void Confirm(Scene scene, string key, string detail, Action onYes, Action onNo)
    {
        var menu = Page(T("CONFIRM", T(key)), onNo);
        menu.Add(new MenuLine(detail));
        menu.Add(Button(key, () => { menu.RemoveSelf(); onYes(); }));
        menu.Add(Button("CANCEL", () => { menu.RemoveSelf(); onNo(); }));
        Show(scene, menu, menu.Items.Count - 1);
    }

    static MenuLine NoLists() => new(T("NO_LISTS", StreakSessionsManager.PlansFolder));

    // ---- colours and cells ------------------------------------------------------------

    static readonly Color Passed = Calc.HexToColor("7be37b"), Failed = Calc.HexToColor("ff7070"), Paused = Calc.HexToColor("ffc04d");

    static readonly string[] RankOptions = new[] { StreakList.CustomGoal }.Concat(RankSheet.Tiers.Select(t => t.Rank)).ToArray();

    static int RankIndex(StreakList list) =>
        Math.Max(0, Array.FindIndex(RankOptions, r => r.Equals(list.DefaultRank, StringComparison.OrdinalIgnoreCase)));

    /// The sheet's tier colours, lightened where needed to read as text on the dark menu (the
    /// sheet uses them as cell backgrounds).
    static readonly Dictionary<string, Color> TierColors = RankSheet.Tiers.ToDictionary(t => t.Rank, t => Readable(Calc.HexToColor(t.Color)), StringComparer.OrdinalIgnoreCase);

    static Color Readable(Color color)
    {
        static float Luminance(Color c) => (0.2126f * c.R + 0.7152f * c.G + 0.0722f * c.B) / 255f;
        var c = color;
        for (float t = 0.1f; Luminance(c) < 0.45f && t <= 1f; t += 0.1f) c = Color.Lerp(color, Color.White, t);
        return c;
    }

    static Color RankColor(string rank) => rank != null && TierColors.TryGetValue(rank, out var c) ? c : Color.White;

    /// "passed in 27:14" in green, or "failed, best 2/3" / "failed, over time" in red; for a
    /// rank pass "not passed, best 1:08.400".
    static (string, Color) ResultText(SessionResult s) => s.Passed
        ? (T("RESULT_PASSED", StreakTime.Clock(TimeSpan.FromMinutes(s.Minutes))), Passed)
        : s.Method == PracticeMethod.RankPass
        ? (s.BestRun is long run ? T("RESULT_NOT_PASSED_BEST", StreakTime.Short(run)) : T("RESULT_NOT_PASSED"), Failed)
        : (s.OverTime ? T("RESULT_OVER") : T("RESULT_FAILED", s.Best, s.Target), Failed);

    /// The session's segment shows how it's going, until its result is written.
    static (string Text, Color Color) Result(StreakList list, StreakRound round, StreakCheckpoint cp)
    {
        if (StreakSessionsManager.Session is { Recorded: false } s && s.Method == list.Method && s.Round == round.Id && s.Checkpoint == cp.Name)
        {
            string standing = s.IsRankPass ? Tries(s) : $"{s.Streak}/{s.Target}";
            return s.Counting ? (T("RESULT_PLAYING", standing), Color.White) : (T("RESULT_PAUSED", standing), Paused);
        }
        if (round.Standing(cp) is not SessionResult r) return ("", Color.White);
        bool passed = round.Passed(cp);
        if (r.Method == PracticeMethod.RankPass)
            return r.BestRun is long run ? (passed ? T("RESULT_PASSED_RUN", StreakTime.Short(run)) : StreakTime.Short(run), RankColor(cp.RankOf(run))) : ResultText(r);
        return r.Passed && !passed ? (T("RESULT_NOT_PASSED"), Failed) : ResultText(r);   // passed at an easier goal
    }

    /// The rank of a rank pass's best run, for under its result.
    static string ResultRank(StreakRound round, StreakCheckpoint cp) =>
        round.Standing(cp) is { Method: PracticeMethod.RankPass, BestRun: long run } ? cp.RankOf(run) : null;

    /// In its rank's colour, or white for a typed time.
    static (string, Color) Goal(StreakCheckpoint cp) => cp.GoalTicks is long goal ? (StreakTime.Short(goal), RankColor(cp.RankName)) : (T("NO_GOAL"), Color.Gray);

    static (string, Color) Limit(StreakList list, StreakCheckpoint cp) =>
        cp.GoalTicks != null && cp.LimitMinutes(list.LimitTimes) is int m ? (T("MINUTES", m), Color.White) : ("", Color.White);

    /// "1:32.500 Indigo 3, 37 min" under a segment's name.
    static MenuLine GoalLine(StreakList list, StreakCheckpoint cp)
    {
        var pieces = new List<(string, Color)> { Goal(cp) };
        if (cp.RankName != null) pieces.Add((" " + cp.RankName, RankColor(cp.RankName)));
        if (Limit(list, cp) is { Item1.Length: > 0 } limit) pieces.Add((", " + limit.Item1, Color.White));
        return new MenuLine(pieces.ToArray());
    }

    static string TimeLeft(TimeSpan t) => t.TotalHours >= 1 ? T("HOURS", (int)Math.Ceiling(t.TotalHours)) : T("MINUTES", (int)Math.Ceiling(t.TotalMinutes));

    /// What's wrong with a plan, in red; nothing when it's fine.
    static void AddProblems(TextMenu menu, StreakList list)
    {
        if (list.Error != null) menu.Add(new MenuLine((T("BROKEN_LIST", list.Name, list.Error), Failed)));
        else if (list.Problems.Count > 0) menu.Add(new MenuLine((T("PLAN_PROBLEMS", list.Name, string.Join(", ", list.Problems)), Failed)));
    }

    // ---- the menu ---------------------------------------------------------------------

    /// The session if there is one, each method with its progress, and Settings.
    static void OpenPractice(Place place, string select = null)
    {
        var list = StreakSessionsManager.MenuList;
        var menu = Page(list?.DisplayName ?? Dialog.Clean(DialogIds.PracticeId), place.Back);
        int at = -1;
        void Row(string key, (string, Color) value, Action<Action> open, bool on = true)
        {
            var row = new RowButton(T(key), value) { Disabled = !on };
            row.Pressed(() => { menu.RemoveSelf(); open(() => OpenPractice(place, key)); });
            menu.Add(row);
            if (key == select) at = menu.Items.Count - 1;
        }

        if (list == null) menu.Add(NoLists());
        else AddProblems(menu, list);
        if (StreakSessionsManager.Session is { } s)
            Row("SESSION", (s.Paused == PauseReason.None ? s.Checkpoint : T("SESSION_PAUSED", s.Checkpoint), s.Paused == PauseReason.None ? Color.White : Paused), _ => OpenSession(place));
        if (list != null)
        {
            foreach (var method in new[] { PracticeMethod.RankPass, PracticeMethod.Streaks })
            {
                if (StreakSessionsManager.InMethod(method) is not { } shown) continue;
                var (count, _, passed) = shown.Error != null ? default : StreakSessionsManager.Round(shown).Progress(shown);
                Row(MethodKey(method), (shown.Error != null ? "" : T("PROGRESS", passed, count), count > 0 && passed == count ? Passed : Color.White), back =>
                {
                    StreakSessionsManager.Choose(shown.Name, method);
                    OpenList(place, back);
                }, shown.Error == null);
            }
        }
        menu.Add(new TextMenu.SubHeader("", false));
        Row("SETTINGS", ("", Color.White), back => OpenSettings(place.Scene, back));
        Show(place.Scene, menu, at);
    }

    // ---- a method's list ----------------------------------------------------------------

    /// The goal, History and Start Over, then every segment as a table; choosing one starts it.
    /// Opens on `select` or the goal, else on the first segment not played yet.
    static void OpenList(Place place, Action back, string select = null, bool goal = false)
    {
        var list = StreakSessionsManager.MenuList;
        var menu = Page(list == null ? Dialog.Clean(DialogIds.PracticeId) : MethodName(list.Method), back);
        void Reopen() => OpenList(place, back);
        int at = -1;
        if (list == null) menu.Add(NoLists());
        else if (list.Error != null) AddProblems(menu, list);   // its plan broke since
        else
        {
            menu.Add(new MenuLine(list.DisplayName));
            AddProblems(menu, list);
            var round = StreakSessionsManager.Round(list);
            var (count, _, passed) = round.Progress(list);
            var (left, toPass, noLimit) = round.Remaining(list, StreakSessionsManager.SessionList == list ? StreakSessionsManager.Session : null, DateTime.Now);
            menu.Add(toPass == 0 && count > 0 ? new MenuLine((T("ALL_PASSED"), Passed))
                : new MenuLine(noLimit > 0 || left == TimeSpan.Zero ? T("PROGRESS", passed, count) : T("PROGRESS_LEFT", passed, count, TimeLeft(left))));

            var ranks = new ColoredSlider(T("GOAL"), i => i == 0 ? T("CUSTOM") : RankOptions[i], 0, RankOptions.Length - 1, RankIndex(list), i => RankColor(RankOptions[i]));
            menu.Add(ranks.Change(i =>
            {
                StreakSessionsManager.EditPlan(list, plan => plan.Method(list.Method).Goal = RankOptions[i]);
                menu.RemoveSelf();
                OpenList(place, back, goal: true);
            }));
            if (goal || select == null && list.Checkpoints.All(c => c.GoalTicks == null)) at = menu.Items.Count - 1;
            menu.Add(Button("HISTORY", () => { menu.RemoveSelf(); OpenHistory(place.Scene, Reopen); }));
            menu.Add(Button("START_OVER", () =>
            {
                menu.RemoveSelf();
                Confirm(place.Scene, "START_OVER", T("PROGRESS", passed, count), () => { StreakSessionsManager.StartOver(list); Reopen(); }, Reopen);
            }));
            menu.Add(new TextMenu.SubHeader("", false));

            // a rank pass has no time limits
            bool limits = list.Method == PracticeMethod.Streaks;
            string[] headings = { T("RESULT"), T("GOAL"), T("LIMIT") };
            var rows = new List<RowButton> { RowButton.Heading(T("SEGMENT"), limits ? headings : headings[..2]) };
            menu.Add(rows[0]);
            int first = menu.Items.Count, unplayed = -1;
            foreach (var cp in round.Ordered(list))
            {
                (string, Color)[] cells = { Result(list, round, cp), Goal(cp), Limit(list, cp) };
                var row = new RowButton(cp.Name, limits ? cells : cells[..2]);
                row.Pressed(() => Play(place, menu, list, cp, () => OpenList(place, back, cp.Name)));
                rows.Add(row);
                menu.Add(row);
                if (cp.Name == select) at = menu.Items.Count - 1;
                if (unplayed < 0 && round.Latest(cp.Name) == null) unplayed = menu.Items.Count - 1;
                string reached = ResultRank(round, cp);   // the ranks under the result and the goal
                RowSubtext.Add(menu, row, cp.Chapter, (0, reached ?? "", RankColor(reached)), (1, cp.RankName ?? "", RankColor(cp.RankName)));
            }
            if (at < 0) at = unplayed >= 0 ? unplayed : count > 0 ? first : -1;
            RowButton.Align(rows);
            menu.RecalculateSize();
            // downloaded ranks make a new list
            menu.OnUpdate = () =>
            {
                if (!menu.Focused || StreakSessionsManager.MenuList == list) return;
                menu.RemoveSelf();
                string row = (menu.Current as RowButton)?.Label;
                OpenList(place, back, row, goal: row == null);
            };
        }
        Show(place.Scene, menu, at);
    }

    /// Starts a segment, asking first if that ends a session with a streak in progress; the
    /// session's own opens its page. The menu stays if it can't be started.
    static void Play(Place place, TextMenu menu, StreakList list, StreakCheckpoint cp, Action back)
    {
        var s = StreakSessionsManager.Session;
        if (s != null && s.List == list.Name && s.Method == list.Method && s.Checkpoint == cp.Name)
        {
            menu.RemoveSelf();
            OpenSession(place);
        }
        else if (s is { HasProgress: true, IsRankPass: false } && cp.GoalTicks != null)
        {
            menu.RemoveSelf();
            Confirm(place.Scene, "END_SESSION", T("END_DETAIL", s.Checkpoint, s.Best, s.Target), () => { if (!StreakSessionsManager.Start(list, cp)) back(); }, back);
        }
        else StreakSessionsManager.Start(list, cp);
    }

    // ---- the session ------------------------------------------------------------------

    static void OpenSession(Place place)
    {
        if (StreakSessionsManager.Session is not { } s) { OpenPractice(place); return; }
        var list = StreakSessionsManager.SessionList;
        var cp = StreakSessionsManager.Segment;
        var menu = Page(s.Checkpoint, place.Back);
        void Close(Action next) { menu.RemoveSelf(); next(); }
        void Reopen() => Close(() => OpenSession(place));
        // back to the game, or to this screen when that isn't possible from here
        void Resume() { if (place.Level != null) place.Level.Unpause(); else Reopen(); }

        if (cp != null) menu.Add(GoalLine(list, cp));
        AddStanding(menu, s);
        if ((s.Reached || s.IsRankPass) && StreakSessionsManager.Next is { } next)
        {
            var button = new RowButton(T("NEXT_SEGMENT"), (next.Name, Color.White));
            button.Pressed(() => { if (!StreakSessionsManager.StartNext()) Reopen(); });
            menu.Add(button);
        }
        if (s.Paused != PauseReason.None)
            menu.Add(Button("CONTINUE_SESSION", () =>
            {
                if (StreakSessionsManager.Continue()) return;
                if (StreakSessionsManager.Session?.Counting == true) Resume();
                else Reopen();
            }));
        else if (!s.Reached && !s.IsRankPass)   // a rank pass has no clock to stop
            menu.Add(Button("PAUSE_SESSION", () => { StreakSessionsManager.Pause(); Reopen(); }));
        menu.Add(Button("END_SESSION", () =>
        {
            if (!StreakSessionsManager.End()) { Reopen(); return; }
            StreakSessionsManager.Choose(s.List, s.Method);
            Close(() => OpenList(place, () => OpenPractice(place), s.Checkpoint));
        }));
        menu.Add(Button("PRACTICE_MENU", () => Close(() => OpenPractice(place))));
        if (cp != null)
        {
            menu.Add(new TextMenu.SubHeader("", false));
            Info(menu, "QUICKSAVE", cp.StartQuicksave.Length > 0 ? (cp.StartQuicksave, Color.White) : (T("NONE"), Color.Gray));
            if (s.Timer != null)
            {
                Info(menu, "ROOM_TIMER", (SessionTimer.Describe(s.Timer), Color.White));
                var timer = StreakSessionsManager.NewTimer;
                var button = new RowButton(T("CHANGE_SETUP"), (timer != null ? SessionTimer.Describe(timer) : "", Color.White)) { Disabled = timer == null };
                void Change() { if (StreakSessionsManager.ChangeSetup()) Resume(); else OpenSession(place); }
                button.Pressed(() => Close(() =>
                {
                    if (s.Streak == 0) Change();
                    else Confirm(place.Scene, "CHANGE_SETUP", T("STREAK", s.Streak, s.Target, s.Best), Change, () => OpenSession(place));
                }));
                menu.Add(button);
            }
        }
        Show(place.Scene, menu);
    }

    /// "1/3, best 2, 24:10 left" or "5 tries, best 1:08.400", or "passed in 12:50"; then why it's paused, if it is.
    static void AddStanding(TextMenu menu, StreakSession s)
    {
        var now = DateTime.Now;
        if (s.Reached && !s.OverTime(now)) menu.Add(new MenuLine((T("RESULT_PASSED", StreakTime.Clock(s.Elapsed(now))), Passed)));
        else
        {
            var pieces = new List<(string, Color)> { (s.IsRankPass ? Tries(s) : T("STREAK", s.Streak, s.Target, s.Best), Color.White) };
            if (s.Left(now) is TimeSpan left)
                pieces.Add(left < TimeSpan.Zero ? (", " + T("OVER_TIME"), Failed) : (", " + T("LEFT", StreakTime.Clock(left)), Color.White));
            menu.Add(new MenuLine(pieces.ToArray()));
        }
        if (s.Paused == PauseReason.None) return;
        menu.Add(new MenuLine((T(s.Paused switch
        {
            PauseReason.RoomTimer => "PAUSED_ROOM_TIMER",
            PauseReason.EndPoint => "PAUSED_END_POINT",
            PauseReason.Room => "PAUSED_ROOM",
            _ => "PAUSED",
        }), Paused)));
    }

    // ---- Settings ---------------------------------------------------------------------

    /// The category and its segments, each method's own settings, and the standards. All but
    /// the last are saved in the plan's file.
    static void OpenSettings(Scene scene, Action back, int selection = -1)
    {
        var menu = Page(T("SETTINGS"), back);
        if (StreakSessionsManager.MenuList is { } list)
        {
            var lists = StreakSessionsManager.Lists.Where(l => l.Method == list.Method).ToList();
            var chosen = new TextMenu.Slider(T("LIST"), i => lists[i].DisplayName, 0, lists.Count - 1, Math.Max(0, lists.IndexOf(list)));
            chosen.Change(i =>
            {
                StreakSessionsManager.Choose(lists[i].Name, list.Method);
                menu.RemoveSelf();
                OpenSettings(scene, back);
            });
            menu.Add(chosen);
            AddProblems(menu, list);
            if (list.Error == null)
            {
                menu.Add(Button("SEGMENTS", () =>
                {
                    int at = menu.Selection;
                    menu.RemoveSelf();
                    OpenSegments(scene, () => OpenSettings(scene, back, at));
                }));
                AddMethodSettings(menu, PracticeMethod.RankPass);
                AddMethodSettings(menu, PracticeMethod.Streaks);
            }
            menu.Add(new TextMenu.SubHeader("", false));
        }
        else menu.Add(NoLists());

        string folder = StreakSessionsManager.SheetsFolder;
        var status = new TextMenu.SubHeader(StandardsUpdater.Status(folder), false);
        menu.Add(Button("REFRESH_STANDARDS", () => StandardsUpdater.Refresh(folder)));
        menu.Add(status);
        menu.OnUpdate = () => status.Title = StandardsUpdater.Status(folder);
        menu.Add(Button("OPEN_FOLDER", StreakSessionsManager.OpenFolder));
        Show(scene, menu, selection);
    }

    static void AddMethodSettings(TextMenu menu, PracticeMethod method)
    {
        if (StreakSessionsManager.InMethod(method) is not { } list) return;
        // each change replaces the list
        void Edit(Action<MethodSettings> edit) => StreakSessionsManager.EditPlan(StreakSessionsManager.InMethod(method), plan => edit(plan.Method(method)));
        menu.Add(new TextMenu.SubHeader(MethodName(method), false));
        if (method == PracticeMethod.Streaks)
        {
            const int step = 3;
            menu.Add(new TextMenuExt.IntSlider(T("TARGET"), 1, 10, Math.Clamp(list.Target, 1, 10)).Change(i => Edit(p => p.Target = i)));
            menu.Add(new TextMenu.Slider(T("LIMIT"), i => i == 0 ? T("NONE") : T("LIMIT_TIMES_GOAL", i * step), 0, 40, Math.Clamp((int)Math.Round(list.LimitTimes / step), 0, 40))
                .Change(i => Edit(p => p.TimeLimit = StreakValues.TimesText(i * step))));
            menu.Add(new TextMenu.Slider(T("CLOCK"), i => T(i == 0 ? "CLOCK_FIRST_RUN" : "CLOCK_RIGHT_AWAY"), 0, 1, list.ClockRightAway ? 1 : 0)
                .Change(i => Edit(p => p.ClockStarts = i == 1 ? "right away" : "first good run")));
        }
        menu.Add(new TextMenu.OnOff(T("SHUFFLE"), list.Shuffle).Change(v => Edit(p => p.Shuffle = v ? "on" : "off")));
    }

    /// A slider per route choice, then an On/Off per segment under its chapter.
    static void OpenSegments(Scene scene, Action back, int selection = -1)
    {
        var list = StreakSessionsManager.MenuList;
        if (list is not { Error: null }) { back(); return; }
        var menu = Page(T("SEGMENTS"), back);
        void Reopen() { int at = menu.Selection; menu.RemoveSelf(); OpenSegments(scene, back, at); }
        menu.Add(new MenuLine(list.DisplayName));
        foreach (var (choice, picked) in list.Routes)
        {
            var options = choice.Options.Keys.ToList();
            if (options.Count == 0) continue;
            menu.Add(new TextMenu.Slider(choice.Choice, i => options[i], 0, options.Count - 1, Math.Max(0, options.IndexOf(picked)))
                .Change(i => { StreakSessionsManager.PickRoute(StreakSessionsManager.MenuList, choice, options[i]); Reopen(); }));
        }
        string chapter = null;
        foreach (var cp in list.All)
        {
            if (cp.Chapter != chapter) menu.Add(new TextMenu.SubHeader(chapter = cp.Chapter, false));
            string name = cp.Name;
            menu.Add(new TextMenu.OnOff(name, cp.Played).Change(on => StreakSessionsManager.SetPlayed(StreakSessionsManager.MenuList, name, on)));
        }
        Show(scene, menu, selection);
    }

    // ---- History ----------------------------------------------------------------------

    /// Open in Browser, then the results since the list was started, in the order they were
    /// written. Choosing a result shows it, with Delete.
    static void OpenHistory(Scene scene, Action back)
    {
        var list = StreakSessionsManager.MenuList;
        if (list == null) { back(); return; }
        var menu = Page(T("HISTORY"), back);
        void Go(Action<Action> next) { menu.RemoveSelf(); next(() => OpenHistory(scene, back)); }
        menu.Add(new MenuLine($"{list.DisplayName}, {MethodName(list.Method)}"));
        menu.Add(Button("OPEN_IN_BROWSER", () => StreakSessionsManager.OpenHistory(list)));
        menu.Add(Button("COPY_RESULTS", () => StreakSessionsManager.CopyResults(list)));
        var history = StreakSessionsManager.History(list);
        if (history.Count == 0) menu.Add(new MenuLine(T("NO_RESULTS")));
        else
        {
            menu.Add(new TextMenu.SubHeader("", false));
            var rows = new List<RowButton> { RowButton.Heading(T("SEGMENT"), T("RESULT"), T("PLAYED")) };
            foreach (var (line, result) in history)
            {
                var row = new RowButton(result.Checkpoint, ResultText(result), (Day(result.Ended), Color.White));
                row.Pressed(() => Go(b => OpenResult(scene, list, line, result, b)));
                rows.Add(row);
            }
            RowButton.Align(rows);
            foreach (var row in rows) menu.Add(row);
        }
        Show(scene, menu);
    }

    static string Day(DateTime t) => t.ToString("M/d HH:mm", CultureInfo.InvariantCulture);

    /// One result, with Delete (asked first). The session's own result is changed by the
    /// session only.
    static void OpenResult(Scene scene, StreakList list, string line, SessionResult result, Action back)
    {
        var menu = Page(result.Checkpoint, back);
        Info(menu, "RESULT", ResultText(result));
        if (result.Method == PracticeMethod.Streaks) Info(menu, "BEST", ($"{result.Best}/{result.Target}", Color.White));
        if (result.BestRun is long run) Info(menu, "BEST_RUN", (StreakTime.Short(run), Color.White));
        Info(menu, "GOAL", (result.Goal, Color.White));
        if (result.LimitMinutes is int limit) Info(menu, "LIMIT", (T("MINUTES", limit), Color.White));
        Info(menu, "PLAYED", (T("FROM_TO", Day(result.Started), Day(result.Ended)), Color.White));
        if (StreakSessionsManager.IsRunning(line)) menu.Add(new MenuLine(T("STILL_PLAYING")));
        else menu.Add(Button("DELETE", () =>
        {
            menu.RemoveSelf();
            Confirm(scene, "DELETE", $"{result.Checkpoint}, {ResultText(result).Item1}", () => { StreakSessionsManager.DeleteResult(list, line); back(); },
                () => OpenResult(scene, list, line, result, back));
        }));
        Show(scene, menu);
    }
}
