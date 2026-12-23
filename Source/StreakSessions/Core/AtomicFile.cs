using System.IO;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// A file replaced whole or not at all: written beside it, then moved over it.
public static class AtomicFile
{
    public static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, path, overwrite: true);
    }
}
