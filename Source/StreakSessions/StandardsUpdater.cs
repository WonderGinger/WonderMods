using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using static Celeste.Mod.WonderMods.StreakSessions.StreakText;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// Downloads the standards sheet's tabs into a folder, in the background; nothing waits on the
/// network. A failed download keeps the last copy. Results are picked up on the main thread
/// (TakeChanged, TakeMessage).
public static class StandardsUpdater
{
    static int running;
    static int changed, downloaded;
    static DateTime nextTry;
    static readonly ConcurrentQueue<string> messages = new();

    /// Downloads the tabs that have no file yet, at most once a minute.
    public static void FetchMissing(string folder)
    {
        if (DateTime.UtcNow < nextTry) return;
        var missing = Standards.Tabs.Keys.Where(tab => !File.Exists(PathOf(folder, tab))).ToList();
        if (missing.Count > 0 && Start(folder, missing, report: false)) nextTry = DateTime.UtcNow.AddMinutes(1);
    }

    /// Downloads every tab again, and says how it went.
    public static void Refresh(string folder)
    {
        if (!Start(folder, Standards.Tabs.Keys.ToList(), report: true)) messages.Enqueue("SAY_STANDARDS_BUSY");
    }

    /// True once after a download changed a file.
    public static bool TakeChanged() => Interlocked.Exchange(ref changed, 0) == 1;

    /// True once after every tab was downloaded.
    public static bool TakeDownloaded() => Interlocked.Exchange(ref downloaded, 0) == 1;

    /// What to say about a download: a StreakText key.
    public static bool TakeMessage(out string key) => messages.TryDequeue(out key);

    /// For under Refresh Standards: downloading, or the day of the last download (before that
    /// was saved, the newest file's).
    public static string Status(string folder)
    {
        if (Volatile.Read(ref running) == 1) return T("STANDARDS_BUSY");
        var last = WonderModsModule.Settings.StandardsDownloaded ?? Standards.Tabs.Keys.Select(tab => PathOf(folder, tab))
            .Where(File.Exists).Select(p => (DateTime?)File.GetLastWriteTime(p)).Max();
        return last is DateTime day ? T("STANDARDS_DATE", day.ToString("M/d/yyyy", CultureInfo.InvariantCulture)) : T("STANDARDS_NEVER");
    }

    static string PathOf(string folder, string tab) => Path.Combine(folder, tab + ".csv");

    static bool Start(string folder, List<string> tabs, bool report)
    {
        if (Interlocked.Exchange(ref running, 1) == 1) return false;
        Task.Run(async () =>
        {
            try { await Download(folder, tabs, report); }
            finally { Volatile.Write(ref running, 0); }
        });
        return true;
    }

    static async Task Download(string folder, List<string> tabs, bool report)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        var failed = await Standards.Download(tabs, http.GetStringAsync, (tab, csv) =>
        {
            string path = PathOf(folder, tab);
            if (File.Exists(path) && File.ReadAllText(path) == csv) return;
            AtomicFile.Write(path, csv);
            Interlocked.Exchange(ref changed, 1);
        }, Task.Delay);
        foreach (var (tab, why) in failed) Logger.Warn(nameof(WonderModsModule), $"Couldn't download the standards sheet's {tab} tab: {why}");
        if (failed.Count == 0 && report) Interlocked.Exchange(ref downloaded, 1);
        if (failed.Count > 0) messages.Enqueue("SAY_STANDARDS_FAILED");
        else if (report) messages.Enqueue("SAY_STANDARDS_DONE");
    }
}
