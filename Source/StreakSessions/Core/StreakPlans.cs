using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// The plans in a folder, read and written, and the lists made from them: one per method, with the
/// category's segments, the plan's choices and the goals from the rank sheets.
public class StreakPlans
{
    readonly ISessionGame game;
    readonly IReadOnlyList<StreakCategory> categories;
    readonly string folder, sheetsFolder, exportFolder;
    readonly Dictionary<string, (DateTime Written, RankSheet Sheet)> sheets = new();

    /// `sheetsFolder`: the standards sheet's tabs. `exportFolder`: what other tools read about
    /// each plan (the training dashboard).
    public StreakPlans(ISessionGame game, IReadOnlyList<StreakCategory> categories, string folder, string sheetsFolder, string exportFolder)
    {
        this.game = game;
        this.categories = categories;
        this.folder = folder;
        this.sheetsFolder = sheetsFolder;
        this.exportFolder = exportFolder;
    }

    /// Each plan's lists, by the plan's name. A plan that can't be used has lists with only an Error.
    public List<StreakList> Lists { get; private set; } = new();

    public StreakList Find(string plan, PracticeMethod method) => Lists.FirstOrDefault(l => l.Name == plan && l.Method == method);

    /// Reads every plan, after making one for each category that has none.
    public void Read()
    {
        var plans = new List<(string Name, string Path, StreakPlan Plan, string Error)>();
        game.TryFile(folder, () =>
        {
            Directory.CreateDirectory(folder);
            foreach (string path in Directory.GetFiles(folder, "*.yaml"))
            {
                string name = Path.GetFileNameWithoutExtension(path);
                try { plans.Add((name, path, StreakPlan.Load(path), null)); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or YamlDotNet.Core.YamlException)
                {
                    plans.Add((name, path, null, e.Message.Split('\n')[0]));
                }
            }
            foreach (var category in categories.Where(c => plans.All(p => p.Plan?.Category != c.Id)))
            {
                string path = Path.Combine(folder, category.Id + ".yaml");
                if (File.Exists(path)) continue;   // a plan that can't be read keeps its name
                var plan = new StreakPlan { Category = category.Id };
                plan.Save(path);
                plans.Add((category.Id, path, plan, null));
            }
        });
        Lists = plans.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).SelectMany(p => MakeLists(p.Name, p.Path, p.Plan, p.Error)).ToList();
    }

    /// Changes the list's plan as it's in the file now, and makes its lists again. Returns the new
    /// list, or null if the plan couldn't be read or written.
    public StreakList Edit(StreakList list, Action<StreakPlan> edit)
    {
        if (list is not { Error: null }) return null;
        StreakPlan plan = null;
        if (!game.TryFile(list.Path, () =>
        {
            plan = StreakPlan.Load(list.Path);
            edit(plan);
            if (CategoryOf(plan) is { } category) plan.DropStaleRoutes(category);
            plan.Save(list.Path);
        })) return null;
        var both = MakeLists(list.Name, list.Path, plan, null);
        Lists = Lists.Select(l => l.Name == list.Name ? both.First(b => b.Method == l.Method) : l).ToList();
        var fresh = both.First(l => l.Method == list.Method);
        if (fresh.HasDefaultRank && SheetOf(fresh) == null) game.Say("SAY_NO_STANDARDS", fresh.DisplayName);
        return fresh;
    }

    /// Picks a route option: its choice's segments follow it again, switched on or off.
    public void PickRoute(StreakList list, RouteChoice choice, string option) => Edit(list, plan =>
    {
        plan.Routes[choice.Choice] = option;
        foreach (string segment in choice.Options.Keys.SelectMany(choice.Members))
            if (plan.Segments.TryGetValue(segment, out var mine)) mine.Played = null;
    });

    /// Switches one segment on or off.
    public void SetPlayed(StreakList list, string segment, bool played) =>
        Edit(list, plan => plan.Segment(segment).Played = played ? "yes" : "no");

    StreakCategory CategoryOf(StreakPlan plan) => categories.FirstOrDefault(c => c.Id == plan?.Category);

    /// A plan's list for each method; also written out for other tools.
    List<StreakList> MakeLists(string name, string path, StreakPlan plan, string error)
    {
        var category = CategoryOf(plan);
        if (error == null && category == null) error = $"Category: '{plan?.Category}'";   // read before the dialog is loaded
        if (error != null) return StreakValues.Methods.Select(m => new StreakList { Name = name, Method = m, Path = path, Error = error }).ToList();
        var lists = StreakValues.Methods.Select(m => StreakLists.Resolve(category, plan, name, m)).ToList();
        foreach (var list in lists)
        {
            list.Path = path;
            StreakLists.ApplyRanks(list, SheetOf(list));
        }
        string export = Path.Combine(exportFolder, name + ".csv");
        game.TryFile(export, () => AtomicFile.Write(export, StreakLog.Export(lists[0])));   // the same for both
        return lists;
    }

    /// The list's rank sheet, from its tabs that exist, or null when there are none. It's kept until
    /// one of them changes.
    RankSheet SheetOf(StreakList list)
    {
        var tabs = list.SheetNames.Select(n => Path.Combine(sheetsFolder, n + ".csv")).Where(File.Exists).ToList();
        if (tabs.Count == 0) return null;
        string key = string.Join("|", tabs);
        var written = tabs.Max(File.GetLastWriteTimeUtc);
        if (sheets.TryGetValue(key, out var cached) && cached.Written == written) return cached.Sheet;
        var sheet = new RankSheet();
        bool all = true;
        foreach (string tab in tabs) all &= game.TryFile(tab, () => sheet.Add(File.ReadAllText(tab)));
        if (all) sheets[key] = (written, sheet);
        return sheet;
    }
}
