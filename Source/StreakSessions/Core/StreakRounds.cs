using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using YamlDotNet.Serialization;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// Progress through a list: its start, its segment order and the results since then (read from
/// the list's log). It goes on, across days, until the player starts over.
public class StreakRound
{
    public DateTime Started { get; set; }
    public List<string> Order { get; set; } = new();
    /// Whether Order is shuffled; null in a state file from before it was saved.
    public bool? Shuffled { get; set; }
    /// From the log: its rows with this round's id.
    [YamlIgnore] public List<SessionResult> Sessions { get; set; } = new();

    [YamlIgnore] public string Id => StreakTime.Stamp(Started);

    /// The list's segments in this round's order; ones added to the list since go last.
    public List<StreakSegment> Ordered(StreakList list)
    {
        var byName = list.Segments.ToDictionary(c => c.Name);
        var ordered = Order.Where(byName.ContainsKey).Select(n => byName[n]).ToList();
        ordered.AddRange(list.Segments.Where(c => !Order.Contains(c.Name)));
        return ordered;
    }

    /// The segment's latest session in this round, if it was played.
    public SessionResult Latest(string segment) => Sessions.LastOrDefault(s => s.Segment == segment);

    /// The session a segment's result comes from: the latest, or in a rank pass the one with
    /// the fastest run.
    public SessionResult ResultOf(StreakSegment segment)
    {
        var latest = Latest(segment.Name);
        if (latest is not { Method: PracticeMethod.RankPass }) return latest;
        return Sessions.Where(s => s.Segment == segment.Name).Reverse()
            .OrderByDescending(s => s.Meets(segment.GoalTicks)).ThenBy(s => s.BestRun ?? long.MaxValue).First();
    }

    /// The segment's result at its goal as it is now; null if it wasn't played.
    public Standing StandingOf(StreakSegment segment) => ResultOf(segment) is { } result ? Standing.Of(result, segment.GoalTicks) : null;

    public bool Passed(StreakSegment segment) => StandingOf(segment)?.Passed == true;

    /// How many segments the round has, were played, and are passed.
    public (int Segments, int Played, int Passed) Progress(StreakList list)
    {
        var ordered = Ordered(list);
        return (ordered.Count, ordered.Count(c => Latest(c.Name) != null), ordered.Count(Passed));
    }

    /// The next segment to play after this one, going round: not passed, and with a goal.
    public StreakSegment Next(StreakList list, string after)
    {
        var ordered = Ordered(list);
        int at = ordered.FindIndex(c => c.Name == after);
        return ordered.Skip(at + 1).Concat(ordered.Take(Math.Max(0, at)))
            .FirstOrDefault(c => c.GoalTicks != null && !Passed(c));
    }

    /// An estimate of the time left to pass the round: the time limits of the segments not
    /// passed yet (a failed one needs a new session). The running session counts what it has
    /// left, or nothing once passed. Segments without a limit are only counted.
    public (TimeSpan Left, int ToPass, int NoLimit) Remaining(StreakList list, StreakSession running, DateTime now)
    {
        var left = TimeSpan.Zero;
        int toPass = 0, noLimit = 0;
        foreach (var segment in Ordered(list))
        {
            var session = running?.Round == Id && running.Segment == segment.Name ? running : null;
            bool passed = session is { IsRankPass: false } ? Standing.Of(session, now).Passed : Passed(segment);
            if (passed) continue;
            toPass++;
            if (session?.Left(now) is TimeSpan l && l > TimeSpan.Zero) left += l;
            else if (segment.LimitMinutes(list.LimitTimes) is int m) left += TimeSpan.FromMinutes(m);
            else noLimit++;
        }
        return (left, toPass, noLimit);
    }

    /// Puts the segments in the file's order, or shuffles them.
    public void Arrange(StreakList list, bool shuffle, Random random = null)
    {
        Order = list.All.Select(c => c.Name).ToList();   // a route played later keeps its place
        Shuffled = shuffle;
        if (!shuffle) return;
        random ??= new Random();
        for (int i = Order.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (Order[i], Order[j]) = (Order[j], Order[i]);
        }
    }

    public static StreakRound New(StreakList list, bool shuffle, DateTime now, Random random = null)
    {
        var round = new StreakRound { Started = now };
        round.Arrange(list, shuffle, random);
        return round;
    }
}

/// What survives a restart (state.yaml): each list's progress (by RoundKey), the session, and the player's
/// room timer while the session uses its own.
public class StreakSessionState
{
    public Dictionary<string, StreakRound> Rounds { get; set; } = new();
    public StreakSession Session { get; set; }
    public TimerLoan TimerLoan { get; set; }
    /// When this was last saved: how far a session had got if the game crashed.
    public DateTime Saved { get; set; }

    static readonly ISerializer Writer = new SerializerBuilder().ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull).Build();

    public StreakRound RoundOf(StreakList list) => Rounds.TryGetValue(list.RoundKey, out var round) ? round : null;

    /// Starts the list over.
    public StreakRound StartRound(StreakList list, bool shuffle, DateTime now, Random random = null) =>
        Rounds[list.RoundKey] = StreakRound.New(list, shuffle, now, random);

    public static StreakSessionState Load(string path) => Load(path, out _);

    /// The saved state; a missing or unreadable file gives an empty one, and empty entries
    /// in a hand-edited file are dropped. A file that can't be read is copied to .bad first,
    /// since the next save replaces it; `broken` says why.
    public static StreakSessionState Load(string path, out string broken)
    {
        StreakSessionState state;
        broken = null;
        try { state = File.Exists(path) ? StreakLists.Yaml.Deserialize<StreakSessionState>(File.ReadAllText(path)) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or YamlDotNet.Core.YamlException)
        {
            state = null;
            broken = e.Message.Split('\n')[0];
            try { File.Copy(path, path + ".bad", overwrite: true); }
            catch (Exception c) when (c is IOException or UnauthorizedAccessException) { }
        }
        state ??= new StreakSessionState();
        state.Rounds = (state.Rounds ?? new()).Where(r => r.Key != null && r.Value != null).ToDictionary(r => r.Key, r => r.Value);
        foreach (var round in state.Rounds.Values) round.Order ??= new();
        if (state.Session is { } s)
        {
            s.Chapter ??= "";
            s.Room ??= "";
            if (string.IsNullOrEmpty(s.List) || string.IsNullOrEmpty(s.Segment)) state.Session = null;
        }
        // the game was closed, or crashed, since
        state.Session?.Pause(PauseReason.Left, state.Saved);
        if (state.TimerLoan is { } loan) { loan.Original ??= new(); loan.Set ??= new(); }
        return state;
    }

    /// Keeps the running session's row in the log in step with it. A session that reached its
    /// target is written right away and kept up to date as it goes on (undo below the target
    /// takes it back out); any other is written when it ends. Returns the result, if written.
    public SessionResult Record(string logPath, DateTime now, bool ending = false)
    {
        var s = Session;
        if (s == null) return null;
        var result = ending || s.Reached ? s.Finish(now) : null;
        s.Logged = StreakLog.Put(logPath, s.Logged, result);
        return result;
    }

    /// Ends the session and returns its result, which is written to the log. One without a run
    /// has no result and leaves no row.
    public SessionResult EndSession(string logPath, DateTime now)
    {
        var result = Session is { Runs: 0, Best: 0, Recorded: false } ? null : Record(logPath, now, ending: true);
        Session = null;
        return result;
    }

    public void Save(string path, DateTime now)
    {
        Saved = now;
        AtomicFile.Write(path, Writer.Serialize(this));
    }
}
