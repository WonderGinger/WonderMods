using Celeste.Mod.WonderMods.Integration;
using Microsoft.Xna.Framework;
using Monocle;
using MonoMod.ModInterop;

namespace Celeste.Mod.WonderMods.Streaks;

/// Every game and mod event the streaks use, subscribed and dropped together.
public static class StreakHooks
{
    static object saveLoadAction;

    /// Mod interop runs here, after every mod's Load, where SpeedrunTool registers its exports.
    public static void Initialize()
    {
        typeof(RoomTimerIntegration).ModInterop();
        typeof(SaveLoadIntegration).ModInterop();
        saveLoadAction = SaveLoadIntegration.RegisterSaveLoadAction?.Invoke(
            (_, _) => StreakManager.OnSaved(), (_, _) => StreakManager.OnLoaded(), StreakManager.OnCleared,
            null, _ => StreakManager.Interrupt(), null);
    }

    public static void Load() => On.Monocle.Engine.Update += OnUpdate;

    public static void Unload()
    {
        On.Monocle.Engine.Update -= OnUpdate;
        if (saveLoadAction != null) SaveLoadIntegration.Unregister(saveLoadAction);
        saveLoadAction = null;
    }

    // the hotkey works in a level, not paused
    static void OnUpdate(On.Monocle.Engine.orig_Update orig, Engine self, GameTime gameTime)
    {
        orig(self, gameTime);
        if (Engine.Scene is Level) StreakManager.Update();
        if (Engine.Scene is Level { Paused: false } && WonderModsModule.Settings.KeyStreakUndo.Pressed) StreakManager.Undo();
        StreakMessages.Show();
    }
}
