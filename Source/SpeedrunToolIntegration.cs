using MonoMod.ModInterop;
using System;
using System.Collections.Generic;

namespace Celeste.Mod.WonderMods.Integration;
[ModImportName("SpeedrunTool.RoomTimer")]
public static class RoomTimerIntegration
{
    public static Func<bool> RoomTimerIsCompleted;
    public static Func<long> GetRoomTime;
}

/// QuickTools (Everest name QuicksaveMod). These aren't in a QuickTools release yet, so
/// they're null unless QuickTools is built with them.
[ModImportName("QuickTools")]
public static class QuickToolsIntegration
{
    public static Func<string, bool> LoadQuicksave;
    public static Func<string, string, bool> LoadQuicksaveText;
}

[ModImportName("SpeedrunTool.SaveLoad")]
public static class SaveLoadIntegration
{
    public static Func<Action<Dictionary<Type, Dictionary<string, object>>, Level>,
        Action<Dictionary<Type, Dictionary<string, object>>, Level>, Action,
        Action<Level>, Action<Level>, Action, object> RegisterSaveLoadAction;
    public static Action<object> Unregister;
}