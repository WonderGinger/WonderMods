using System;
using System.IO;
using System.Linq;
using Celeste.Mod.WonderMods.Integration;
using static Celeste.Mod.WonderMods.StreakSessions.StreakText;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// Where a segment starts, and going there.
public static class SegmentStart
{
    /// "Prologue", "3A", "8B", "9A" → the area and side.
    public static AreaKey? AreaOf(string chapter)
    {
        string c = (chapter ?? "").Trim().ToUpperInvariant();
        if (c == "PROLOGUE") return new AreaKey(0);
        if (c == "EPILOGUE") return new AreaKey(8);
        if (c.Length != 2 || !char.IsDigit(c[0])) return null;
        int n = c[0] - '0';
        int id = n switch { >= 1 and <= 7 => n, 8 => 9, 9 => 10, _ => -1 };
        var mode = c[1] switch { 'A' => AreaMode.Normal, 'B' => AreaMode.BSide, 'C' => AreaMode.CSide, _ => (AreaMode)(-1) };
        if (id < 0 || (int)mode < 0 || (id == 10 && mode != AreaMode.Normal)) return null;
        return new AreaKey(id, mode);
    }

    static bool FromTheStart(StreakCheckpoint cp) => cp.Start.Length == 0 || cp.Start.Equals("Start", StringComparison.OrdinalIgnoreCase);

    /// The room of its Start checkpoint (by English name); null at the chapter's start or if
    /// there's no such checkpoint.
    static string CheckpointRoom(StreakCheckpoint cp, AreaKey area)
    {
        if (FromTheStart(cp)) return null;
        var english = Dialog.Languages.TryGetValue("english", out var lang) ? lang : Dialog.Language;
        static string Key(string s) => new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        return AreaData.Get(area)?.Mode?.ElementAtOrDefault((int)area.Mode)?.Checkpoints?
            .FirstOrDefault(c => c?.Name != null && Key(Dialog.Clean(c.Name, english)) == Key(cp.Start))?.Level;
    }

    /// A game session at the segment's StartRoom, else its Start checkpoint, else the chapter's first
    /// room; null if it can't be found. A StartRoom just before the checkpoint gets what the game sets
    /// up at the checkpoint too (dream dash, two dashes, dreaming, core mode, flags).
    static Session SessionAt(StreakCheckpoint cp)
    {
        if (AreaOf(cp.Chapter) is not AreaKey area) return null;
        string checkpoint = CheckpointRoom(cp, area);
        if (checkpoint == null && cp.StartRoom.Length == 0 && !FromTheStart(cp)) return null;
        var session = new Session(area, checkpoint) { FirstLevel = false, StartedFromBeginning = false };
        if (cp.StartRoom.Length > 0) session.Level = cp.StartRoom;
        return session.MapData?.Get(session.Level) == null ? null : session;
    }

    /// Loads the segment's quicksave if it has one and QuickTools can load it, else enters its
    /// start room the way the chapter select does. With no save file loaded it uses the debug
    /// save, like the game's `load` command. Returns whether the game is on its way there.
    public static bool Go(StreakCheckpoint cp)
    {
        // Everest caches each chapter's level set in a dictionary that isn't thread-safe; read it
        // here on the main thread so the loading thread doesn't race another reader filling it,
        // which can crash the first load of a chapter.
        if (AreaOf(cp.Chapter) is AreaKey area) _ = area.LevelSet;
        if (cp.Quicksave.Length > 0)
        {
            if (TryLoad(cp.Quicksave, QuickToolsIntegration.LoadQuicksave)) return true;
            Say("SAY_NO_QUICKSAVE", cp.Quicksave);
        }
        else if (cp.ShippedQuicksave.Length > 0 && QuickToolsIntegration.LoadQuicksaveText is { } load
            && StreakSessionsManager.ShippedQuicksave(cp.ShippedQuicksave) is string json)
        {
            if (TryLoad(cp.ShippedQuicksave, name => load(json, name))) return true;
            Say("SAY_NO_QUICKSAVE", cp.ShippedQuicksave);
        }
        if (SaveData.Instance == null) SaveData.InitializeDebugMode(true);
        if (SessionAt(cp) is not Session session)
        {
            Say("SAY_NO_START", cp.Name);
            return false;
        }
        LevelEnter.Go(session, false);
        return true;
    }

    // another mod's code: any failure only means there's no quicksave
    static bool TryLoad(string path, Func<string, bool> load)
    {
        try { return load?.Invoke(path) == true; }
        catch (Exception e)
        {
            Logger.Warn(nameof(WonderModsModule), $"QuickTools couldn't load {path}: {e}");
            return false;
        }
    }
}
