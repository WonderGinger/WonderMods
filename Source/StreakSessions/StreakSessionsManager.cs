using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Celeste.Mod.WonderMods.Streaks;
using static Celeste.Mod.WonderMods.StreakSessions.StreakText;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// The game side of sessions (streaks and rank passes): the mod's folders and shipped files, the
/// plans, the menus' choice among them, and the runner with the session.
public static class StreakSessionsManager
{
    public static string Root => Path.Combine(Everest.PathSettings, "WonderMods", "streaks");
    /// The players' plans: one file each, named after the plan.
    public static string PlansFolder => Path.Combine(Root, "plans");
    /// The standards sheet's tabs, as last downloaded (StandardsUpdater).
    public static string SheetsFolder => Path.Combine(Everest.PathSettings, "WonderMods", "standards");
    static string HistoryPath(string list) => Path.Combine(Root, list + ".html");

    static WonderModsModuleSettings Settings => WonderModsModule.Settings;   // not Celeste.Settings

    public static readonly ISessionGame Game = new SessionGame();
    public static readonly StreakPlans Plans = new(Game, Shipped("StreakCategories.", _ => true).Select(StreakCategory.Parse).ToList(),
        PlansFolder, SheetsFolder, Path.Combine(Root, "export"));
    public static readonly SessionRunner Runner = new(Game, StreakManager.Runs, Root, Plans.Find, Plans.Edit);

    public static void Load()
    {
        Line = (key, clean) => clean ? Dialog.Clean(key) : Dialog.Get(key);
        Runner.Load();
        Reload();
        Runner.Leave();
    }

    /// Reads the plans and their results again.
    public static void Reload()
    {
        StandardsUpdater.FetchMissing(SheetsFolder);
        Plans.Read();
        foreach (var list in Plans.Lists) Runner.ReadResults(list);
    }

    /// Text files built into the mod whose names pass `wanted`, after their prefix: the
    /// categories ("StreakCategories.") and their quicksaves ("StreakQuicksaves.").
    static IEnumerable<string> Shipped(string prefix, Func<string, bool> wanted)
    {
        var asm = typeof(StreakSessionsManager).Assembly;
        foreach (var name in asm.GetManifestResourceNames().Where(n => n.StartsWith(prefix) && wanted(n.Substring(prefix.Length))))
        {
            using var reader = new StreamReader(asm.GetManifestResourceStream(name), System.Text.Encoding.UTF8);
            yield return reader.ReadToEnd();
        }
    }

    /// A quicksave shipped with the mod, by name; null if there's none.
    public static string ShippedQuicksave(string name) =>
        Shipped("StreakQuicksaves.", f => Path.GetFileNameWithoutExtension(f).Equals(name, StringComparison.OrdinalIgnoreCase)).FirstOrDefault();

    // ---- the menus' choice ----------------------------------------------------------

    /// The list the menus show: the plan and method chosen last, else the first plan; null with
    /// no plans.
    public static StreakList MenuList => Plans.Find(Settings.StreakList, Settings.StreakMethod) ?? Plans.Lists.FirstOrDefault(l => l.Method == Settings.StreakMethod);

    /// Shows this plan and method in the menus from now on.
    public static void Choose(string plan, PracticeMethod method)
    {
        if (Settings.StreakList == plan && Settings.StreakMethod == method) return;
        (Settings.StreakList, Settings.StreakMethod) = (plan, method);
        WonderModsModule.Instance.SaveSettings();
    }

    /// The menus' plan in this method.
    public static StreakList InMethod(PracticeMethod method) => MenuList is { } list ? Plans.Find(list.Name, method) : null;

    /// Whether the Practice menu was used: a plan has progress.
    public static bool Used => Plans.Lists.Any(Runner.HasProgress);

    // ---- results and files ----------------------------------------------------------

    public static void CopyResults(StreakList list)
    {
        TextInput.SetClipboardText(StreakLog.CopyRows(list, Runner.Round(list)));
        Game.Say("SAY_COPIED");
    }

    public static void OpenFolder() => Open(Root);

    /// Writes the list's history page from its log and opens it.
    public static void OpenHistory(StreakList list)
    {
        if (Game.TryFile(HistoryPath(list.Name), () => AtomicFile.Write(HistoryPath(list.Name), StreakLog.Html(list.DisplayName, Runner.LogPath(list.Name)))))
            Open(HistoryPath(list.Name));
    }

    /// Opens a folder or file with the system's default program.
    static void Open(string path)
    {
        try
        {
            Directory.CreateDirectory(Root);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is InvalidOperationException)
        {
            Game.Say("SAY_FILE_ERROR", path);
        }
    }
}
