using System;
using System.Linq;
using Celeste.Mod.WonderMods.Integration;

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

    /// The area and side as a segment's chapter; a custom map's name.
    public static string ChapterOf(AreaKey area)
    {
        if (area.ID is < 0 or > 10) return area.SID;
        if (area.ID == 0) return "Prologue";
        if (area.ID == 8) return "Epilogue";
        return (area.ID > 8 ? area.ID - 1 : area.ID).ToString() + (char)('A' + (int)area.Mode);
    }

    static bool FromTheStart(StreakSegment segment) => segment.Start.Length == 0 || segment.Start.Equals("Start", StringComparison.OrdinalIgnoreCase);

    /// The room of its Start checkpoint (by English name); null at the chapter's start or if
    /// there's no such checkpoint.
    static string CheckpointRoom(StreakSegment segment, AreaKey area)
    {
        if (FromTheStart(segment)) return null;
        var english = Dialog.Languages.TryGetValue("english", out var lang) ? lang : Dialog.Language;
        static string Key(string s) => new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        return AreaData.Get(area)?.Mode?.ElementAtOrDefault((int)area.Mode)?.Checkpoints?
            .FirstOrDefault(c => c?.Name != null && Key(Dialog.Clean(c.Name, english)) == Key(segment.Start))?.Level;
    }

    /// A game session at the segment's StartRoom, else its Start checkpoint, else the chapter's first
    /// room; null if it can't be found. A StartRoom just before the checkpoint gets what the game sets
    /// up at the checkpoint too (dream dash, two dashes, dreaming, core mode, flags).
    static Session SessionAt(StreakSegment segment)
    {
        if (AreaOf(segment.Chapter) is not AreaKey area) return null;
        string checkpoint = CheckpointRoom(segment, area);
        if (checkpoint == null && segment.StartRoom.Length == 0 && !FromTheStart(segment)) return null;
        var session = new Session(area, checkpoint) { FirstLevel = false, StartedFromBeginning = false };
        if (segment.StartRoom.Length > 0) session.Level = segment.StartRoom;
        return session.MapData?.Get(session.Level) == null ? null : session;
    }

    /// Loads the segment's quicksave if it has one and QuickTools can load it, else enters its
    /// start room the way the chapter select does. With no save file loaded it uses the debug
    /// save, like the game's `load` command. Returns whether the game is on its way there.
    public static bool Go(StreakSegment segment)
    {
        // Everest caches each chapter's level set in a dictionary that isn't thread-safe; read it
        // here on the main thread so the loading thread doesn't race another reader filling it,
        // which can crash the first load of a chapter.
        if (AreaOf(segment.Chapter) is AreaKey area) _ = area.LevelSet;
        if (segment.Quicksave.Length > 0)
        {
            if (TryLoad(segment.Quicksave, QuickToolsIntegration.LoadQuicksave)) return true;
            StreakSessionsManager.Game.Say("SAY_NO_QUICKSAVE", segment.Quicksave);
        }
        else if (segment.ShippedQuicksave.Length > 0 && QuickToolsIntegration.LoadQuicksaveText is { } load
            && StreakSessionsManager.ShippedQuicksave(segment.ShippedQuicksave) is string json)
        {
            if (TryLoad(segment.ShippedQuicksave, name => load(json, name))) return true;
            StreakSessionsManager.Game.Say("SAY_NO_QUICKSAVE", segment.ShippedQuicksave);
        }
        if (SaveData.Instance == null) SaveData.InitializeDebugMode(true);
        if (SessionAt(segment) is not Session session)
        {
            StreakSessionsManager.Game.Say("SAY_NO_START", segment.Name);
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
