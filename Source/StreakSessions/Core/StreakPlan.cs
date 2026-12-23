using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using YamlDotNet.RepresentationModel;
using YamlDotNet.Serialization;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// What a plan changes about one segment: its goal, whether it's played, and the player's own
/// setup.
public class SegmentChoice
{
    public string Goal { get; set; }
    public string Played { get; set; }
    public string Timer { get; set; }
    public string Rooms { get; set; }
    public string StartRoom { get; set; }
    /// A path in QuickTools' Quicksaves folder.
    public string Quicksave { get; set; }

    [YamlIgnore] public bool HasSetup => Timer != null || Rooms != null || StartRoom != null || Quicksave != null;
    [YamlIgnore] public bool IsEmpty => Goal == null && Played == null && !HasSetup;
}

/// A plan's settings for one method. A rank pass only has Goal and Shuffle.
public class MethodSettings
{
    /// A rank, or "Custom" for the segments' own goals.
    public string Goal { get; set; }
    public int? Target { get; set; }
    public string TimeLimit { get; set; }
    public string Shuffle { get; set; }
    public string ClockStarts { get; set; }

    [YamlIgnore] public bool IsEmpty => Goal == null && Target == null && TimeLimit == null && Shuffle == null && ClockStarts == null;
}

/// A player's choices for a category (Saves/WonderMods/streaks/plans/*.yaml). The file's name
/// is the plan's name; the game writes the file.
public class StreakPlan
{
    public string Category { get; set; } = "";
    /// By name: "Streaks", "Rank pass".
    public Dictionary<string, MethodSettings> Methods { get; set; } = new();
    public Dictionary<string, string> Routes { get; set; } = new();
    public Dictionary<string, SegmentChoice> Segments { get; set; } = new();

    /// What in the file isn't understood: fields and values; shown with the list.
    [YamlIgnore] public List<string> Problems { get; set; } = new();

    public const string Header = "# Configuration for a streak category, written by the Practice menu automatically but able to be manually edited.\n";

    static readonly string[] Fields = { "Category", "Methods", "Routes", "Segments" };
    static readonly string[] RankPassFields = { "Goal", "Shuffle" };
    static readonly string[] StreaksFields = { "Goal", "Target", "TimeLimit", "Shuffle", "ClockStarts" };
    static readonly string[] SegmentFields = { "Goal", "Played", "Timer", "Rooms", "StartRoom", "Quicksave" };

    static readonly ISerializer Writer = new SerializerBuilder().ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull).Build();

    public static StreakPlan Parse(string yaml)
    {
        var plan = StreakLists.Yaml.Deserialize<StreakPlan>(yaml) ?? new StreakPlan();
        plan.Category = (plan.Category ?? "").Trim();
        plan.Routes ??= new();
        plan.Methods = Named(plan.Methods);
        plan.Segments = Named(plan.Segments);
        plan.Problems = UnknownFields(yaml);
        void Check(string value, Func<string, bool> ok, string field) { if (value != null && !ok(value)) plan.Problems.Add($"{field} '{value}'"); }
        foreach (var (name, m) in plan.Methods)
        {
            Check(m.Goal, v => v.Trim().Length == 0 || v.Trim().Equals(StreakList.CustomGoal, StringComparison.OrdinalIgnoreCase) || RankSheet.IsRank(v), $"{name}: Goal");
            Check(m.TimeLimit, v => StreakValues.Times(v) != null, $"{name}: TimeLimit");
            Check(m.Shuffle, v => StreakValues.YesNo(v) != null, $"{name}: Shuffle");
            Check(m.ClockStarts, v => StreakValues.ClockRightAway(v) != null, $"{name}: ClockStarts");
        }
        foreach (var (name, s) in plan.Segments)
        {
            Check(s.Goal, v => v.Trim().Length == 0 || StreakTime.Parse(v) != null || RankSheet.IsRank(v), $"{name}: Goal");
            Check(s.Played, v => StreakValues.YesNo(v) != null, $"{name}: Played");
            Check(s.Timer, v => StreakCheckpoint.ParseTimer(v) != null, $"{name}: Timer");
            Check(s.Rooms, v => StreakValues.Rooms(v) != null, $"{name}: Rooms");
        }
        return plan;
    }

    // an entry written without a value is an empty one
    static Dictionary<string, T> Named<T>(Dictionary<string, T> entries) where T : new() =>
        (entries ?? new()).Where(e => e.Key != null).ToDictionary(e => e.Key, e => e.Value ?? new T());

    // keys the plan doesn't have: at the top, in a method or in a segment
    static List<string> UnknownFields(string yaml)
    {
        var unknown = new List<string>();
        var stream = new YamlStream();
        stream.Load(new StringReader(yaml));
        if (stream.Documents.FirstOrDefault()?.RootNode is not YamlMappingNode root) return unknown;
        foreach (var (key, value) in root.Children)
        {
            string name = (key as YamlScalarNode)?.Value ?? "";
            if (!Fields.Contains(name)) unknown.Add(name);
            if (name is not ("Segments" or "Methods") || value is not YamlMappingNode entries) continue;
            foreach (var (key2, fields) in entries.Children)
            {
                string entry = (key2 as YamlScalarNode)?.Value ?? "";
                var known = SegmentFields;
                if (name == "Methods")
                {
                    if (StreakValues.Method(entry) is not { } method) { unknown.Add($"Methods: {entry}"); continue; }
                    known = method == PracticeMethod.RankPass ? RankPassFields : StreaksFields;
                }
                if (fields is YamlMappingNode map)
                    foreach (var field in map.Children.Keys.OfType<YamlScalarNode>().Where(k => !known.Contains(k.Value)))
                        unknown.Add($"{entry}: {field.Value}");
            }
        }
        return unknown;
    }

    public static StreakPlan Load(string path) => Parse(File.ReadAllText(path));

    public string Write()
    {
        foreach (string empty in Segments.Where(s => s.Value.IsEmpty).Select(s => s.Key).ToList()) Segments.Remove(empty);
        var copy = new StreakPlan
        {
            Category = Category, Routes = Routes.Count > 0 ? Routes : null, Segments = Segments.Count > 0 ? Segments : null,
            Methods = Methods.Any(m => !m.Value.IsEmpty) ? Methods.Where(m => !m.Value.IsEmpty).ToDictionary(m => m.Key, m => m.Value) : null,
        };
        return Header + Writer.Serialize(copy);
    }

    public void Save(string path) => AtomicFile.Write(path, Write());

    /// Drops the picks of routes and options the category doesn't have (any more): they do nothing.
    public void DropStaleRoutes(StreakCategory category)
    {
        foreach (string choice in Routes.Keys.ToList())
            if (category.Routes.FirstOrDefault(r => r.Choice == choice)?.Options.ContainsKey(Routes[choice] ?? "") != true) Routes.Remove(choice);
    }

    /// The method's settings, made if there are none.
    public MethodSettings Method(PracticeMethod method)
    {
        string key = Methods.Keys.FirstOrDefault(k => StreakValues.Method(k) == method) ?? StreakValues.MethodText(method);
        return Methods.TryGetValue(key, out var m) ? m : Methods[key] = new MethodSettings();
    }

    /// The segment's choices, made if there are none.
    public SegmentChoice Segment(string name) => Segments.TryGetValue(name, out var s) ? s : Segments[name] = new SegmentChoice();
}
