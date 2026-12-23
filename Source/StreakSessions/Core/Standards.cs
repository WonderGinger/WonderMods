using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// The community standards sheet ("Time References for the Celeste Master Practice Sheet"),
/// which is shared by link: each tab downloads as CSV. A list's Sheet: names tabs from here.
public static class Standards
{
    const string SpreadsheetId = "1Gjr0t5Ncl30SnD34HYvdihVZToMMau3L2mw-b6XWSDY";

    /// Tab name -> the tab's id (gid).
    public static readonly IReadOnlyDictionary<string, long> Tabs = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase)
    {
        ["asides"] = 1796170425,
        ["bsides"] = 1885706573,
        ["csides"] = 1027544212,
        ["farewell"] = 1826331297,
        ["arb"] = 1460343170,
        ["fc"] = 1408391498,
    };

    public static string ExportUrl(long gid) =>
        $"https://docs.google.com/spreadsheets/d/{SpreadsheetId}/export?format=csv&gid={gid}";

    /// Whether a download is a standards table, not (say) a sign-in page.
    public static bool IsTable(string csv) => !string.IsNullOrEmpty(csv) && RankSheet.Parse(csv).Ranks.Count > 0;

    /// Downloads tabs, trying the ones that fail twice more. Returns why those still missing failed.
    public static async Task<Dictionary<string, string>> Download(IEnumerable<string> tabs, Func<string, Task<string>> get, Action<string, string> save, Func<TimeSpan, Task> wait)
    {
        var failed = tabs.ToDictionary(tab => tab, _ => "");
        for (int tries = 1; ; tries++)
        {
            foreach (string tab in failed.Keys.ToList())
            {
                try
                {
                    string csv = await get(ExportUrl(Tabs[tab]));
                    if (!IsTable(csv)) throw new InvalidDataException("the download isn't a standards table");
                    save(tab, csv);
                    failed.Remove(tab);
                }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidDataException or IOException or UnauthorizedAccessException)
                {
                    failed[tab] = e.Message;
                }
            }
            if (failed.Count == 0 || tries == 3) return failed;
            await wait(TimeSpan.FromSeconds(2 * tries));
        }
    }
}
