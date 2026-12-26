using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Celeste.Mod.WonderMods.StreakSessions;
using Xunit;

/// Rules for the repo's own files: what may ship, which words it uses, and docs that match the code.
public class RepoFilesTests
{
    static string Root([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here), ".."));
    static string Read(params string[] path) => File.ReadAllText(Path.Combine(path.Prepend(Root()).ToArray())).Replace("\r", "");
    static string Relative(string file) => Path.GetRelativePath(Root(), file).Replace('\\', '/');

    /// A test of a file that's kept out of git, skipped without it.
    class LocalFactAttribute : FactAttribute
    {
        public LocalFactAttribute(string file) { if (!File.Exists(Path.Combine(Root(), file))) Skip = $"no {file}"; }
    }

    static readonly string Data = Path.Combine(Root(), "Source", "StreakSessions");
    static readonly string[] Quicksaves = Directory.GetFiles(Path.Combine(Data, "Quicksaves"), "*.qs");
    static readonly StreakCategory[] Categories = Directory.GetFiles(Path.Combine(Data, "Categories"), "*.yaml").Select(f => StreakCategory.Parse(File.ReadAllText(f))).ToArray();

    // the repo's text files, without build output
    static IEnumerable<string> TextFiles(params string[] folders) => folders.SelectMany(f => Directory.GetFiles(Path.Combine(Root(), f), "*", SearchOption.AllDirectories))
        .Where(f => Regex.IsMatch(f, @"\.(cs|csproj|py|txt|md|yaml)$") && !Regex.IsMatch(Relative(f), "(^|/)(bin|obj)/"));

    /// What a quicksave has from its player's save, which tools/pack_presets.py takes out.
    static List<string> SaveData(string quicksave)
    {
        using var json = JsonDocument.Parse(quicksave);
        var found = json.RootElement.EnumerateObject().Select(p => p.Name).Except(new[] { "version", "createdUtc", "start", "inputs", "sessionXml" }).ToList();
        string xml = json.RootElement.TryGetProperty("sessionXml", out var x) ? x.GetString() ?? "" : "";
        if (xml.Contains("<OldStats")) found.Add("OldStats");
        found.AddRange(Regex.Matches(Regex.Match(xml, @"<Session\b[^>]*>").Value, @"\b(Time|Deaths|Dashes|DashesAtLevelStart|DeathsInCurrentLevel)=""(?!0"")").Select(m => m.Groups[1].Value));
        return found;
    }

    [Fact]
    public void No_quicksave_ships_with_the_players_save_data() =>
        Assert.Empty(Quicksaves.SelectMany(f => SaveData(File.ReadAllText(f)).Select(what => $"{Path.GetFileName(f)}: {what} (copy it with tools/pack_presets.py)")));

    [Fact]
    public void Every_shipped_quicksave_is_used() =>
        Assert.Empty(Quicksaves.Select(Path.GetFileNameWithoutExtension).Except(Categories.SelectMany(c => c.Segments).Select(s => s.Quicksave)));

    [Fact]
    public void Nothing_names_a_players_folders_or_a_private_script() =>
        Assert.Empty(TextFiles("Source", "Tests", "tools", "Dialog").Append(Path.Combine(Root(), "README.md"))
            .Where(f => Regex.IsMatch(File.ReadAllText(f), @"[A-Za-z]:[\\/]+Users[\\/]+\w|script\.google\.com/macros/s/\w")).Select(Relative));

    // where a word GLOSSARY.md says to avoid means something else: the game's own checkpoint, the
    // sheet's Checkpoint column, and the name segments have in older files
    static readonly Dictionary<string, string[]> OtherMeaning = new()
    {
        ["Checkpoint"] = new[] { "SegmentStart.cs", "RankSheet.cs", "StreakSession.cs" },
    };

    [LocalFact("GLOSSARY.md")]
    public void Code_and_menus_dont_use_the_words_the_glossary_avoids()
    {
        var avoided = Regex.Matches(Read("GLOSSARY.md"), @"\*\*(.+)\*\*:\n(?:.+\n)*?_Avoid_: (.+)").SelectMany(m => m.Groups[2].Value.Split(',').Select(w => (Word: w.Trim(), Use: m.Groups[1].Value))).ToList();
        Assert.Contains(("Checkpoint", "Segment"), avoided);
        var terms = Regex.Matches(Read("GLOSSARY.md"), @"^\*\*(.+)\*\*:", RegexOptions.Multiline).Select(m => m.Groups[1].Value).Except(new[] { "Checkpoint" }).ToList();
        var problems = new List<string>();
        foreach (var (word, use) in avoided.Where(a => !terms.Contains(a.Word)))   // Standing is a term itself
        {
            foreach (string file in TextFiles("Source").Where(f => f.EndsWith(".cs") && !OtherMeaning.GetValueOrDefault(word, new string[0]).Contains(Path.GetFileName(f))))
            {
                string code = Regex.Replace(File.ReadAllText(file), @"""(\\.|[^""\\\n])*""|//.*", "");
                problems.AddRange(Regex.Matches(code, $@"\w*{word}\w*", RegexOptions.IgnoreCase).Select(m => $"{Relative(file)}: {m.Value} ({use})").Distinct());
            }
            problems.AddRange(Regex.Matches(Read("Dialog", "English.txt"), $@"^(WM_\w+)=.*\b{word}", RegexOptions.Multiline | RegexOptions.IgnoreCase).Select(m => $"{m.Groups[1].Value}: {word} ({use})"));
        }
        Assert.Empty(problems);
    }

    [Fact]
    public void The_overlays_words_are_lowercase() =>
        Assert.All(Regex.Matches(Read("Dialog", "English.txt"), @"^WM_STREAK_HUD_\w+=(.*)$", RegexOptions.Multiline).Select(m => m.Groups[1].Value.Trim()), w => Assert.Equal(w.ToLowerInvariant(), w));

    static string[] DocExamples => Regex.Matches(Read("docs", "streak-sessions.md"), @"^```yaml\n(.*?)^```", RegexOptions.Multiline | RegexOptions.Singleline).Select(m => m.Groups[1].Value).ToArray();

    [LocalFact("docs/streak-sessions.md")]
    public void The_docs_plan_works_with_the_shipped_category()
    {
        var plan = StreakPlan.Parse(DocExamples.Single(e => !e.Contains("Id:")));
        var category = Categories.Single(c => c.Id == plan.Category);
        foreach (var method in StreakValues.Methods) Assert.Empty(StreakLists.Resolve(category, plan, "arb", method).Problems);
    }

    [LocalFact("docs/streak-sessions.md")]
    public void The_docs_log_columns_are_the_logs()
    {
        using var dir = new TempDir();
        StreakLog.Append(dir.File("log.csv"), new SessionResult());
        Assert.Contains($"`{File.ReadLines(dir.File("log.csv")).First().Replace(",", ", ")}`", Read("docs", "streak-sessions.md"));
    }
}
