using System;
using System.IO;
using static Celeste.Mod.WonderMods.StreakSessions.StreakText;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// What a session needs of the game and SpeedrunTool: the game itself, or a stand-in in the tests.
public interface ISessionGame
{
    DateTime Now { get; }
    /// The level being played, a new object each time one is entered; null outside one.
    object Level { get; }
    bool OnMap { get; }
    /// SpeedrunTool is saving or loading a savestate: its end points may be missing.
    bool SavestateBusy { get; }

    /// Goes to a segment's start. Returns whether the game is on its way.
    bool GoTo(StreakSegment segment);

    /// SpeedrunTool is on.
    bool TimerAvailable { get; }
    /// The room timer as it's set now.
    RoomTimer Timer { get; }
    void SetTimer(RoomTimer timer);
    /// An end point overrides the room count.
    bool HasEndPoint { get; }
    void ClearEndPoints();

    /// Shows a popup. The text is read later: the dialog may not be loaded yet.
    void Say(Func<string> message);
    void Warn(string message);
}

public static class SessionGameExtensions
{
    public static void Say(this ISessionGame game, string key, params object[] values) => game.Say(() => T(key, values));

    /// Runs a file operation; a failure is said, not thrown. Returns whether it worked.
    public static bool TryFile(this ISessionGame game, string file, Action action, string message = "SAY_FILE_ERROR")
    {
        try { action(); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or YamlDotNet.Core.YamlException)
        {
            game.Warn($"{file}: {e}");
            game.Say(message, Path.GetFileName(file));
            return false;
        }
    }

    /// The room timer is shown.
    public static bool TimerOn(this ISessionGame game) => game.TimerAvailable && game.Timer.Mode != null;

    /// The room timer as a segment would save it: up to the end point, if there is one.
    public static RoomTimer TimerToSave(this ISessionGame game) => game.HasEndPoint ? game.Timer with { Rooms = 0 } : game.Timer;

    /// What keeps a session that needs this timer from counting.
    public static PauseReason TimerProblem(this ISessionGame game, RoomTimer needed)
    {
        if (!game.TimerAvailable || game.Timer.Mode != needed.Mode) return PauseReason.RoomTimer;
        if (needed.Rooms == 0) return game.HasEndPoint ? PauseReason.None : PauseReason.EndPoint;
        return game.Timer.Rooms == needed.Rooms && !game.HasEndPoint ? PauseReason.None : PauseReason.RoomTimer;
    }
}
