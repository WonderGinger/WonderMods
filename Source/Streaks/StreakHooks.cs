using Celeste.Mod.WonderMods.Integration;
using Celeste.Mod.WonderMods.StreakSessions;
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
        typeof(QuickToolsIntegration).ModInterop();
        saveLoadAction = SaveLoadIntegration.RegisterSaveLoadAction?.Invoke(
            (_, level) => StreakManager.OnSaved(level), (_, level) => StreakManager.OnLoaded(level), StreakManager.OnCleared,
            null, _ => StreakManager.Interrupt(), null);
    }

    public static void Load()
    {
        On.Monocle.Engine.Update += OnUpdate;
        Everest.Events.Level.OnCreatePauseMenuButtons += StreakSessionMenus.AddPauseButton;
        Everest.Events.Level.OnExit += OnLevelExit;
        Everest.Events.LevelLoader.OnLoadingThread += StreakSessionHud.AddTo;
        On.Celeste.TotalStrawberriesDisplay.Render += StreakSessionHud.MoveBerriesDown;
        Everest.Events.Celeste.OnExiting += StreakSessionsManager.OnClosing;
        StreakSessionsManager.Load();
    }

    public static void Unload()
    {
        On.Monocle.Engine.Update -= OnUpdate;
        Everest.Events.Level.OnCreatePauseMenuButtons -= StreakSessionMenus.AddPauseButton;
        Everest.Events.Level.OnExit -= OnLevelExit;
        Everest.Events.LevelLoader.OnLoadingThread -= StreakSessionHud.AddTo;
        On.Celeste.TotalStrawberriesDisplay.Render -= StreakSessionHud.MoveBerriesDown;
        Everest.Events.Celeste.OnExiting -= StreakSessionsManager.OnClosing;
        StreakSessionsManager.OnClosing();
        if (saveLoadAction != null) SaveLoadIntegration.Unregister(saveLoadAction);
        saveLoadAction = null;
    }

    // the hotkeys work in a level, not paused
    static void OnUpdate(On.Monocle.Engine.orig_Update orig, Engine self, GameTime gameTime)
    {
        orig(self, gameTime);
        var keys = WonderModsModule.Settings;
        StreakSessionsManager.Update();
        if (Engine.Scene is Level) StreakManager.Update();
        if (Engine.Scene is Level { Paused: false } level)
        {
            if (keys.KeyStreakUndo.Pressed) StreakManager.Undo();
            if (keys.KeyOpenPractice.Pressed) StreakSessionMenus.OpenFromGame(level);
        }
        if (StandardsUpdater.TakeDownloaded())
        {
            keys.StandardsDownloaded = System.DateTime.Now;
            WonderModsModule.Instance.SaveSettings();
        }
        if (StandardsUpdater.TakeChanged()) StreakSessionsManager.Reload();
        while (StandardsUpdater.TakeMessage(out string key)) StreakText.Say(key);
        StreakMessages.Show();
    }

    static void OnLevelExit(Level level, LevelExit exit, LevelExit.Mode mode, global::Celeste.Session session, HiresSnow snow) =>
        StreakSessionsManager.OnLevelExit(mode);
}
