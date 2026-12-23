using System;
using System.Collections.Generic;
using System.Linq;
using YamlDotNet.Serialization;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// One segment as played: the category's definition with the plan's choices.
public class StreakCheckpoint
{
    public string Name { get; set; } = "";
    /// "Prologue", "1A" … "9A", "1B" … "8B", "1C" … "8C".
    public string Chapter { get; set; } = "";
    /// The game checkpoint it starts at, in English ("Huge Mess", "500 M"), or "Start".
    public string Start { get; set; } = "";
    /// The room runs start in, when it isn't the Start checkpoint's.
    public string StartRoom { get; set; } = "";
    /// A time, or a rank name ("Pink").
    public string Goal { get; set; } = "";
    /// Seconds added to the room timer's time to match the goal.
    public double Offset { get; set; }
    /// Minutes, instead of goal × the list's time limit.
    public int? Limit { get; set; }
    /// The player's own quicksave: a path in QuickTools' quicksaves folder.
    public string Quicksave { get; set; } = "";
    /// A quicksave shipped with the mod, by name; Quicksave wins.
    public string ShippedQuicksave { get; set; } = "";
    /// The quicksave its runs start from, the player's or the shipped one; "" for none.
    [YamlIgnore] public string StartQuicksave => Quicksave.Length > 0 ? Quicksave : ShippedQuicksave;
    /// Its name on the rank sheet, when that isn't Name.
    public string SheetRow { get; set; } = "";
    /// SpeedrunTool's room timer for it: "next room" or "current room".
    public string Timer { get; set; } = "";
    /// How many rooms the room timer times, 0 for up to an end point.
    public int? Rooms { get; set; }
    /// Whether it's played: switched off, it's left out of Checkpoints.
    public bool Played { get; set; } = true;
    /// Its setup is the player's own, at least in part, not the category's.
    public bool OwnSetup { get; set; }

    /// Timer as a mode; null when empty or not one.
    [YamlIgnore] public SegmentTimer? TimerMode => ParseTimer(Timer);

    /// Timer and Rooms together; null until it has both.
    [YamlIgnore] public RoomTimer RoomTimer => TimerMode is { } mode && Rooms is int rooms ? new(mode, rooms) : null;

    public static SegmentTimer? ParseTimer(string timer) => (timer ?? "").Replace(" ", "").ToLowerInvariant() switch
    {
        "nextroom" => SegmentTimer.NextRoom,
        "currentroom" => SegmentTimer.CurrentRoom,
        _ => null,
    };

    public static string TimerText(SegmentTimer timer) => timer == SegmentTimer.NextRoom ? "next room" : "current room";

    /// The goal from the rank sheet, if any (set by StreakLists.ApplyRanks).
    [YamlIgnore] public long? RankTicks { get; set; }
    [YamlIgnore] public string RankName { get; set; }
    /// The rank sheet's times for it, best rank first (set with the goal).
    [YamlIgnore] public List<(string Rank, long Ticks)> Ranks { get; set; } = new();

    /// The best rank a time reaches; null when it's slower than all of them.
    public string RankOf(long ticks) => Ranks.FirstOrDefault(r => ticks <= r.Ticks).Rank;

    [YamlIgnore] public long? GoalTicks => RankTicks ?? StreakTime.Parse(Goal);
    /// As logged: "0:38.800 (Pink)" for a rank goal, else Goal as written.
    [YamlIgnore] public string GoalText => RankTicks is long t ? $"{StreakTime.Format(t)} ({RankName})" : Goal;

    /// Limit, else the goal times the list's time limit, in whole minutes rounded down; null
    /// for no limit.
    public int? LimitMinutes(double timeLimit)
    {
        if (Limit != null) return Limit;
        if (timeLimit <= 0 || GoalTicks is not long goal) return null;
        return (int)Math.Floor((decimal)goal / TimeSpan.TicksPerSecond * (decimal)timeLimit / 60);
    }
}

/// A plan applied to its category for one method: the segments as played, and the settings.
public class StreakList
{
    /// The plan's name: its file's name. Logs and progress go by it.
    public string Name { get; set; } = "";
    public PracticeMethod Method { get; set; }
    /// What its progress is saved under (state.yaml).
    public string RoundKey => RoundKeyOf(Name, Method);
    public static string RoundKeyOf(string plan, PracticeMethod method) => method == PracticeMethod.RankPass ? plan + " (rank pass)" : plan;
    public string Title { get; set; } = "";
    /// The category's Id.
    public string Category { get; set; } = "";
    /// The time limit in times the goal; 0 for none.
    public double LimitTimes { get; set; } = 24;
    public int Target { get; set; } = 3;
    /// Goal in the settings: a rank ("Pink"), or empty or Custom for the segments' own goals.
    public const string CustomGoal = "Custom";
    public string DefaultRank { get; set; } = "";
    /// The standards sheet's tabs (Saves/WonderMods/standards/&lt;name&gt;.csv), comma-separated.
    public string Sheet { get; set; } = "";
    public bool Shuffle { get; set; } = true;
    public bool ClockRightAway { get; set; }
    /// The category's route choices, and the option played in each.
    public List<(RouteChoice Choice, string Picked)> Routes { get; set; } = new();
    /// The segments played.
    public List<StreakCheckpoint> Checkpoints { get; set; } = new();
    /// Every segment of the category, in its order, played or not.
    public List<StreakCheckpoint> All { get => all ?? Checkpoints; set => all = value; }
    List<StreakCheckpoint> all;
    /// What in the plan isn't understood; shown in red with the list.
    public List<string> Problems { get; set; } = new();
    /// Why the plan can't be used at all, if it can't.
    public string Error { get; set; }
    /// The plan's file.
    public string Path { get; set; } = "";

    public string[] SheetNames =>
        Sheet.Length > 0 ? Sheet.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToArray() : new[] { Name };
    public bool HasDefaultRank => DefaultRank.Length > 0 && !DefaultRank.Equals(CustomGoal, StringComparison.OrdinalIgnoreCase);
    /// The category's title, with the plan's name when it isn't the category's own.
    public string DisplayName => Title.Length == 0 ? Name : Name == Category ? Title : $"{Title} ({Name})";

    /// Any segment, played or not.
    public StreakCheckpoint Find(string name) => All.FirstOrDefault(c => c.Name == name);
}

public static class StreakLists
{
    internal static readonly IDeserializer Yaml = new DeserializerBuilder().IgnoreUnmatchedProperties().Build();

    /// The category's segments with the plan's choices: goals, which are played (the
    /// segment's own choice, else its route choice's option, else the category's), and the
    /// player's setups. A player's quicksave or start room replaces both shipped ones; a quicksave
    /// alone starts in whatever room it was made in. A rank pass is one run at the goal, timed from the first savestate, with no time limit.
    public static StreakList Resolve(StreakCategory category, StreakPlan plan, string name, PracticeMethod method = PracticeMethod.Streaks)
    {
        bool rankPass = method == PracticeMethod.RankPass;
        var mine = plan.Method(method);
        var list = new StreakList
        {
            Name = name, Method = method, Title = category.Title, Category = category.Id, Sheet = category.Sheet,
            Target = rankPass ? 1 : Math.Max(1, mine.Target ?? category.Defaults.Target ?? 3),
            LimitTimes = rankPass ? 0 : StreakValues.Times(mine.TimeLimit) ?? StreakValues.Times(category.Defaults.TimeLimit) ?? 24,
            DefaultRank = (mine.Goal ?? "").Trim(),
            Shuffle = StreakValues.YesNo(mine.Shuffle) ?? false,
            ClockRightAway = rankPass || (StreakValues.ClockRightAway(mine.ClockStarts) ?? false),
            Problems = plan.Problems.ToList(),
        };
        var routeOf = new Dictionary<string, (RouteChoice Choice, string Picked)>();
        foreach (var choice in category.Routes)
        {
            string picked = choice.Picked;
            if (plan.Routes.TryGetValue(choice.Choice, out var pick))
            {
                if (choice.Options.ContainsKey(pick ?? "")) picked = pick;
                else list.Problems.Add($"{choice.Choice}: '{pick}'");
            }
            list.Routes.Add((choice, picked));
            foreach (string s in choice.Options.Keys.SelectMany(choice.Members)) routeOf[s] = (choice, picked);
        }
        foreach (string unknown in plan.Routes.Keys.Where(k => category.Routes.All(r => r.Choice != k))) list.Problems.Add($"Routes: {unknown}");

        var all = new List<StreakCheckpoint>();
        foreach (var s in category.Checkpoints)
        {
            var own = plan.Segments.TryGetValue(s.Name, out var m) ? m : null;
            bool played = StreakValues.YesNo(own?.Played)
                ?? (routeOf.TryGetValue(s.Name, out var r) ? r.Choice.Members(r.Picked).Contains(s.Name) : StreakValues.YesNo(s.Played) ?? true);
            var cp = new StreakCheckpoint
            {
                Name = s.Name, Chapter = s.Chapter, Start = s.Start, StartRoom = s.StartRoom, Goal = (own?.Goal ?? "").Trim(),
                Offset = StreakValues.Seconds(s.Offset) ?? 0, Limit = rankPass ? null : StreakValues.Minutes(s.Limit), SheetRow = s.SheetRow,
                Timer = s.Timer, Rooms = StreakValues.Rooms(s.Rooms), ShippedQuicksave = s.Quicksave, Played = played,
            };
            if (own?.HasSetup == true)
            {
                cp.OwnSetup = true;
                if (StreakCheckpoint.ParseTimer(own.Timer) != null) cp.Timer = own.Timer;
                if (StreakValues.Rooms(own.Rooms) is int rooms) cp.Rooms = rooms;
                if (own.StartRoom != null || own.Quicksave != null)
                    (cp.ShippedQuicksave, cp.Quicksave, cp.StartRoom) = ("", own.Quicksave ?? "", own.StartRoom ?? "");
            }
            all.Add(cp);
        }
        foreach (string unknown in plan.Segments.Keys.Where(k => category.Checkpoints.All(s => s.Name != k))) list.Problems.Add($"Segments: {unknown}");
        list.All = all;
        list.Checkpoints = all.Where(c => c.Played).ToList();
        return list;
    }

    /// Sets goals from the rank sheet. In a rank pass the list's DefaultRank wins, and a
    /// segment's own Goal is for one the sheet doesn't rank. For streaks its own Goal wins: a
    /// time is kept, a rank name takes that rank's time; only an empty one takes DefaultRank.
    public static void ApplyRanks(StreakList list, RankSheet sheet)
    {
        foreach (var c in list.All)
        {
            c.RankTicks = null;
            c.RankName = null;
            c.Ranks = new();
            if (sheet == null) continue;
            string row = c.SheetRow.Length > 0 ? c.SheetRow : c.Name;
            foreach (var (rank, _) in RankSheet.Tiers)
                if (sheet.Time(c.Chapter, row, rank) is long at) c.Ranks.Add((rank, at));
            bool Take(string rank)
            {
                if (sheet.Time(c.Chapter, row, rank) is not long t) return false;
                c.RankTicks = t;
                c.RankName = sheet.Rank(rank);
                return true;
            }
            if (list.HasDefaultRank && (list.Method == PracticeMethod.RankPass || c.Goal.Length == 0) && Take(list.DefaultRank)) continue;
            if (c.Goal.Length > 0 && StreakTime.Parse(c.Goal) == null) Take(c.Goal);
        }
    }
}
