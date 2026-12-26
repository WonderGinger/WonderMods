using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// The record: a CSV log per list (one row per session), an HTML history page built from it,
/// and the list's progress as rows to paste anywhere.
public static class StreakLog
{
    /// Columns that logs from before them get when they're next written.
    static readonly string[] Newer = { "played (min)", "method", "best run", "tries" };
    static readonly string[] Header =
        new[] { "round", "segment", "goal", "limit (min)", "target", "result", "reasons", "best streak", "time (min)", "started", "ended" }.Concat(Newer).ToArray();
    static readonly char[] CsvSpecial = { ',', '"', '\n' };

    static string N(int n) => n.ToString(CultureInfo.InvariantCulture);

    /// One line per row: a newline inside a cell becomes a space.
    static string Csv(IEnumerable<string> cells) =>
        string.Join(",", cells.Select(c => c.Replace('\r', ' ').Replace('\n', ' ')).Select(c => c.IndexOfAny(CsvSpecial) >= 0 ? "\"" + c.Replace("\"", "\"\"") + "\"" : c));

    /// A line's cells. A quote only opens a quoted cell at the cell's start; an unclosed one
    /// runs to the end of the line.
    static List<string> Cells(string line)
    {
        var cells = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false, start = true;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quoted)
            {
                if (c != '"') cell.Append(c);
                else if (i + 1 < line.Length && line[i + 1] == '"') { cell.Append('"'); i++; }
                else quoted = false;
            }
            else if (c == '"' && start) quoted = true;
            else if (c == ',') { cells.Add(cell.ToString()); cell.Clear(); start = true; continue; }
            else cell.Append(c);
            start = false;
        }
        cells.Add(cell.ToString());
        return cells;
    }

    /// The file's non-blank lines, the header first. A file whose header was deleted (its first
    /// line has no "round" column) gets the default one back, so its first row stays a row. An
    /// older log's "checkpoint" column is the segment.
    static List<string> Lines(string path)
    {
        var lines = File.Exists(path) ? File.ReadAllLines(path, Encoding.UTF8).Where(l => l.Trim().Length > 0).ToList() : new List<string>();
        if (lines.Count > 0 && !Cells(lines[0]).Select(c => c.Trim()).Contains("round")) lines.Insert(0, Csv(Header));
        if (lines.Count > 0 && Cells(lines[0]) is var header && !header.Contains("segment") && header.IndexOf("checkpoint") is >= 0 and var old)
        {
            header[old] = "segment";
            lines[0] = Csv(header);
        }
        return lines;
    }

    static string[] SessionCells(SessionResult r) => new[]
    {
        r.Round, r.Segment, r.Goal, r.LimitMinutes is int m ? N(m) : "", N(r.Target), r.Result, r.Reasons, N(r.Best),
        r.Minutes.ToString("0.00", CultureInfo.InvariantCulture), StreakTime.Stamp(r.Started), StreakTime.Stamp(r.Ended),
        r.Played?.ToString("0.00", CultureInfo.InvariantCulture) ?? "", StreakValues.MethodText(r.Method).ToLowerInvariant(),
        r.BestRun is long run ? StreakTime.Format(run) : "", r.Tries is int tries ? N(tries) : "",
    };

    public static void Append(string path, SessionResult r) => Put(path, null, r);

    /// Replaces the last copy of `line` with the result's line, or removes it when the result
    /// is null; adds the result's line when `line` isn't there. Returns the result's line.
    /// The line follows the file's own columns; ones the mod doesn't write keep their cells.
    public static string Put(string path, string line, SessionResult result)
    {
        var lines = Lines(path);
        if (lines.Count == 0) lines.Add(Csv(Header));
        if (result != null) lines[0] += string.Concat(Newer.Except(Cells(lines[0])).Select(c => "," + c));
        int at = line == null ? -1 : lines.LastIndexOf(line);
        string next = null;
        if (result != null)
        {
            var columns = Cells(lines[0]);
            var old = at > 0 ? Cells(lines[at]) : new List<string>();
            var cells = Header.Zip(SessionCells(result)).ToDictionary(c => c.First, c => c.Second);
            next = Csv(columns.Select((c, i) => cells.TryGetValue(c, out var v) ? v : i < old.Count ? old[i] : ""));
        }
        if (at > 0)
        {
            if (next == null) lines.RemoveAt(at);
            else lines[at] = next;
        }
        else if (next != null) lines.Add(next);
        else return null;
        AtomicFile.Write(path, string.Join("\n", lines) + "\n");
        return next;
    }

    /// The log's rows, by header name, each with its line; a missing cell reads as "".
    /// `containing`: only lines with this text (a quick filter before parsing).
    static List<(string Line, Dictionary<string, string> Row)> Rows(string path, string containing = null)
    {
        var lines = Lines(path);
        if (lines.Count == 0) return new();
        var header = Cells(lines[0]);
        return lines.Skip(1).Where(line => containing == null || line.Contains(containing, StringComparison.Ordinal)).Select(line =>
        {
            var row = Header.ToDictionary(h => h, _ => "");
            var cells = Cells(line);
            for (int i = 0; i < header.Count && i < cells.Count; i++) row[header[i]] = cells[i];
            return (line, row);
        }).ToList();
    }

    public static List<Dictionary<string, string>> Read(string path) => Rows(path).Select(r => r.Row).ToList();

    /// The session log's results, each with its line (to replace or remove it with Put).
    public static List<(string Line, SessionResult Result)> Sessions(string path) =>
        Rows(path).Select(r => (r.Line, Result(r.Row))).ToList();

    /// One round's results in a method. Only lines that contain its id are parsed, so this stays quick
    /// however long the log gets.
    public static List<SessionResult> RoundSessions(string path, string round, PracticeMethod method = PracticeMethod.Streaks) =>
        Rows(path, round).Select(r => Result(r.Row)).Where(r => r.Round == round && r.Method == method).ToList();

    /// A row back as a result. A fail without a reason counts as below target, and one without
    /// a method (from before there were two) is a streak.
    static SessionResult Result(Dictionary<string, string> r)
    {
        static int? Int(string s) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : null;
        static double? Number(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) ? n : null;
        static DateTime Time(string s) => DateTime.TryParseExact(s, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : default;
        bool pass = r["result"].Trim().Equals("pass", StringComparison.OrdinalIgnoreCase);
        bool overTime = !pass && r["reasons"].Contains(SessionResult.OverTimeLimit);
        return new SessionResult
        {
            Round = r["round"], Method = StreakValues.Method(r["method"]) ?? PracticeMethod.Streaks, BestRun = StreakTime.Parse(r["best run"]), Segment = r["segment"], Goal = r["goal"], LimitMinutes = Int(r["limit (min)"]),
            Target = Int(r["target"]) ?? 0, Best = Int(r["best streak"]) ?? 0, Tries = Int(r["tries"]),
            ReachedTarget = pass || (overTime && !r["reasons"].Contains(SessionResult.BelowTarget)), OverTime = overTime,
            Minutes = Number(r["time (min)"]) ?? 0, Played = Number(r["played (min)"]),
            Started = Time(r["started"]), Ended = Time(r["ended"]),
        };
    }

    /// One list's history page: a table for each time through it, newest first.
    public static string Html(string list, string logPath)
    {
        static string E(string s) => WebUtility.HtmlEncode(s ?? "");
        var rows = Read(logPath);
        var sb = new StringBuilder();
        sb.Append(@"<!doctype html><html lang=""en""><head><meta charset=""utf-8""><meta name=""viewport"" content=""width=device-width, initial-scale=1"">
<title>").Append(E(list)).Append(@" History</title><style>
:root { --bg:#fafafa; --fg:#1d1d1f; --muted:#6e6e73; --line:#d9d9de; --green:#1f7a3a; --green-bg:#dff3e5; --red:#a12b2b; --red-bg:#f8e1e1; }
@media (prefers-color-scheme: dark) { :root { --bg:#161618; --fg:#ececf0; --muted:#9a9aa2; --line:#33333a; --green:#7ad99a; --green-bg:#173823; --red:#f09a9a; --red-bg:#3d1c1c; } }
body { background:var(--bg); color:var(--fg); font:14px/1.4 system-ui, sans-serif; margin:0; padding:24px 16px; }
h1 { font-size:20px; margin:0 0 4px; } h2 { font-size:16px; margin:22px 0 8px; } p { color:var(--muted); margin:0 0 12px; }
table { border-collapse:collapse; font-variant-numeric:tabular-nums; }
th, td { padding:5px 10px; border-bottom:1px solid var(--line); text-align:right; white-space:nowrap; }
th:first-child, td:first-child { text-align:left; } th { color:var(--muted); font-weight:600; }
td.pass { background:var(--green-bg); color:var(--green); } td.fail { background:var(--red-bg); color:var(--red); }
</style></head><body><h1>").Append(E(list)).Append(" History</h1>");
        static PracticeMethod Method(Dictionary<string, string> r) => StreakValues.Method(r["method"]) ?? PracticeMethod.Streaks;
        foreach (var round in rows.GroupBy(r => (Id: r["round"], Method: Method(r))).OrderByDescending(g => g.Key.Id, StringComparer.Ordinal))
        {
            sb.Append("<h2>").Append(StreakValues.MethodText(round.Key.Method)).Append(", ").Append(E(round.Key.Id)).Append(" to ").Append(E(round.Max(r => r["ended"]))).Append(" - ")
              .Append(round.Select(r => r["segment"]).Distinct().Count()).Append(" segments, ")
              .Append(round.Where(r => r["result"] == "pass").Select(r => r["segment"]).Distinct().Count()).Append(" passed</h2>");
            bool streaks = round.Key.Method == PracticeMethod.Streaks;   // a rank pass has no limit, streak or reasons
            sb.Append("<table><thead><tr><th>Segment</th><th>Goal</th>").Append(streaks ? "<th>Limit</th>" : "").Append("<th>Result</th>").Append(streaks ? "<th>Best</th>" : "").Append("<th>Best run</th><th>Tries</th><th>Time</th>").Append(streaks ? "<th>Reason</th>" : "").Append("<th>Ended</th></tr></thead><tbody>");
            foreach (var r in round)
            {
                static string Cell(string text) => "<td>" + E(text) + "</td>";
                sb.Append("<tr>").Append(Cell(r["segment"])).Append(Cell(r["goal"])).Append(streaks ? Cell(r["limit (min)"]) : "")
                  .Append("<td class=\"").Append(r["result"] == "pass" ? "pass" : "fail").Append("\">").Append(E(r["result"])).Append("</td>")
                  .Append(streaks ? Cell(r["best streak"] + "/" + r["target"]) : "").Append(Cell(r["best run"])).Append(Cell(r["tries"]))
                  .Append(Cell(r["time (min)"] + " min")).Append(streaks ? Cell(r["reasons"]) : "").Append(Cell(r["ended"])).Append("</tr>");
            }
            sb.Append("</tbody></table>");
        }
        if (rows.Count == 0) sb.Append("<p>No sessions yet</p>");
        return sb.Append("</body></html>").ToString();
    }

    /// What other tools need of a list: every segment, its chapter, whether it's played, the
    /// standards sheet's tabs its ranks come from, and its setup (the player's own, or shipped).
    public static string Export(StreakList list)
    {
        var sb = new StringBuilder(Csv(new[] { "segment", "chapter", "played", "sheet", "category", "setup", "timer", "rooms", "start_room", "quicksave" }));
        string sheet = string.Join(", ", list.SheetNames);
        foreach (var c in list.All)
            sb.Append('\n').Append(Csv(new[]
            {
                c.Name, c.Chapter, c.Played ? "yes" : "no", sheet, list.Category, c.OwnSetup ? "own" : "shipped",
                c.Timer, c.Rooms is int r ? StreakValues.RoomsText(r) : "", c.StartRoom, c.StartQuicksave,
            }));
        return sb.Append('\n').ToString();
    }

    /// The list's progress as tab-separated rows (with a header), each segment at its goal now.
    public static string CopyRows(StreakList list, StreakRound round)
    {
        if (list.Method == PracticeMethod.RankPass) return CopyRankPass(list, round);
        var sb = new StringBuilder("segment\tgoal\tlimit (min)\tresult\tbest streak\ttime (min)\treasons");
        foreach (var segment in round.Ordered(list))
        {
            var s = round.ResultOf(segment);
            sb.Append('\n').Append(segment.Name).Append('\t').Append(segment.GoalText).Append('\t')
              .Append(segment.LimitMinutes(list.LimitTimes) is int m ? N(m) : "").Append('\t')
              .Append(s == null ? "" : round.Passed(segment) ? "pass" : "fail").Append('\t').Append(s == null ? "" : $"{s.Best}/{s.Target}").Append('\t')
              .Append(s?.Minutes.ToString("0.0", CultureInfo.InvariantCulture) ?? "").Append('\t').Append(s?.Reasons ?? "");
        }
        return sb.ToString();
    }

    static string CopyRankPass(StreakList list, StreakRound round)
    {
        var sb = new StringBuilder("segment\tgoal\tresult\tbest run\ttime (min)\ttries");
        foreach (var segment in round.Ordered(list))
        {
            var s = round.ResultOf(segment);
            sb.Append('\n').Append(segment.Name).Append('\t').Append(segment.GoalText).Append('\t').Append(s == null ? "" : round.Passed(segment) ? "pass" : "fail").Append('\t')
              .Append(s?.BestRun is long run ? StreakTime.Format(run) : "").Append('\t').Append(s?.Minutes.ToString("0.0", CultureInfo.InvariantCulture) ?? "")
              .Append('\t').Append(s?.Tries is int tries ? N(tries) : "");
        }
        return sb.ToString();
    }
}
