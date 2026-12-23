using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.VisualBasic.FileIO;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// The community sheet's rank times, one tab per CSV (see Standards):
///
///     Chapter,Checkpoint,Hidden,WR,Diamond,Gold,Pink,Purple 1,…,Red 3,Unranked
///     1a 🍓,Start to RTM,0:00.000,37.944,,38.4,38.8,…
///     ,Crossing to Heart,…          (an empty chapter cell continues the one above)
///
/// Only the first table is read, not the chapter totals below it. Two tabs differ: C-sides
/// has no Checkpoint column (a row per chapter, which ranks any checkpoint of that chapter),
/// and Farewell no Chapter column (every row is 9A's). Several files can be added; where two
/// have the same chapter and row, the first wins.
public class RankSheet
{
    /// The tiers offered as a list's default rank, best first, with the sheet's colours
    /// (RRGGBB, as srs shows them; the CSVs carry no colours). WR and Diamond are left out.
    public static readonly (string Rank, string Color)[] Tiers =
    {
        ("Gold", "ffbf00"), ("Pink", "a64d79"),
        ("Purple 1", "351c75"), ("Purple 2", "674ea7"), ("Purple 3", "8e7cc3"),
        ("Indigo 1", "4d31bf"), ("Indigo 2", "7980f7"), ("Indigo 3", "a2a7fe"),
        ("Blue 1", "073763"), ("Blue 2", "0b5394"), ("Blue 3", "3d85c6"),
        ("Cyan 1", "003d3b"), ("Cyan 2", "105755"), ("Cyan 3", "458e8c"),
        ("Green 1", "274e13"), ("Green 2", "38761d"), ("Green 3", "6aa84f"),
        ("Olive 1", "88995f"), ("Olive 2", "a0b275"), ("Olive 3", "bacc85"),
        ("Yellow 1", "bf9000"), ("Yellow 2", "dcac18"), ("Yellow 3", "f1c232"),
        ("Orange 1", "b45f06"), ("Orange 2", "d17618"), ("Orange 3", "e69138"),
        ("Red 1", "990000"), ("Red 2", "cc0000"), ("Red 3", "e06666"),
    };

    /// Whether the community sheet has a rank by this name.
    public static bool IsRank(string name) => Tiers.Select(t => t.Rank).Append("WR").Append("Diamond").Any(r => Key(r) == Key(name));

    static readonly string[] NotRanks = { "Chapter", "Checkpoint", "Hidden", "Unranked" };

    /// The rank columns, best first, as the sheet names them.
    public List<string> Ranks { get; } = new();

    readonly Dictionary<string, string> rankByKey = new();
    readonly Dictionary<(string Chapter, string Name), Dictionary<string, long>> rows = new();

    public static RankSheet Parse(string csv) => new RankSheet().Add(csv);

    /// Reads another category file into this sheet.
    public RankSheet Add(string csv)
    {
        using var parser = new TextFieldParser(new StringReader(csv)) { HasFieldsEnclosedInQuotes = true };
        parser.SetDelimiters(",");
        string[] header = null;
        int chapterColumn = -1, checkpointColumn = -1;
        var rankColumns = new List<int>();
        string chapter = "";
        while (!parser.EndOfData)
        {
            string[] cells;
            try { cells = parser.ReadFields() ?? Array.Empty<string>(); }
            catch (MalformedLineException) { continue; }
            string Cell(int i) => i < cells.Length ? cells[i].Trim() : "";
            if (header == null)
            {
                if (!Cell(0).Equals("Chapter", StringComparison.OrdinalIgnoreCase) && !Cell(0).Equals("Checkpoint", StringComparison.OrdinalIgnoreCase)) continue;
                header = cells.Select(c => c.Trim()).ToArray();
                chapterColumn = Array.FindIndex(header, h => h.Equals("Chapter", StringComparison.OrdinalIgnoreCase));
                checkpointColumn = Array.FindIndex(header, h => h.Equals("Checkpoint", StringComparison.OrdinalIgnoreCase));
                if (chapterColumn < 0) chapter = "9A";
                for (int i = 0; i < header.Length; i++)
                    if (header[i].Length > 0 && !NotRanks.Contains(header[i], StringComparer.OrdinalIgnoreCase))
                    {
                        rankColumns.Add(i);
                        if (rankByKey.TryAdd(Key(header[i]), header[i])) Ranks.Add(header[i]);
                    }
                continue;
            }
            string name = checkpointColumn >= 0 ? Cell(checkpointColumn) : "";
            if ((checkpointColumn >= 0 ? name : Cell(chapterColumn)).Length == 0) break;   // a blank row ends the table
            if (chapterColumn >= 0 && Cell(chapterColumn).Length > 0) chapter = ChapterOf(Cell(chapterColumn));
            var times = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            foreach (int i in rankColumns)
                if (StreakTime.Parse(Cell(i)) is long t) times[header[i]] = t;
            rows.TryAdd((chapter, Key(name)), times);
        }
        return this;
    }

    /// The sheet's chapter cell ("1a 🍓", "1a CP", "Prologue") as a list writes it ("1A").
    public static string ChapterOf(string cell)
    {
        var m = Regex.Match(cell.Trim(), @"^(\d)([abc])", RegexOptions.IgnoreCase);
        if (m.Success) return m.Groups[1].Value + m.Groups[2].Value.ToUpperInvariant();
        return cell.Trim().Split(' ')[0];
    }

    static string Key(string name) => Regex.Replace(name.Trim(), @"\s+", " ").ToLowerInvariant();

    /// The sheet's spelling of a rank name ("pink" → "Pink"), or null if it isn't one.
    public string Rank(string name) =>
        !string.IsNullOrWhiteSpace(name) && rankByKey.TryGetValue(Key(name), out string rank) ? rank : null;

    /// The rank's time for a checkpoint (matched by chapter and name, else its chapter's
    /// whole-chapter row), or null.
    public long? Time(string chapter, string checkpoint, string rank)
    {
        string ch = ChapterOf(chapter ?? "");
        return (rows.TryGetValue((ch, Key(checkpoint ?? "")), out var times) || rows.TryGetValue((ch, ""), out times))
            && Rank(rank) is string r && times.TryGetValue(r, out long t) ? t : null;
    }
}
