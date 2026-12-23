using Celeste.Mod.WonderMods.Streaks;
using Celeste.Mod.WonderMods.StreakSessions;
using Celeste.Mod.SpeedrunTool.Message;

using System;

namespace Celeste.Mod.WonderMods
{
    public class WonderModsModule : EverestModule
    {
        public static WonderModsModule Instance { get; private set; }

        public override Type SettingsType => typeof(WonderModsModuleSettings);
        public static WonderModsModuleSettings Settings => (WonderModsModuleSettings)Instance._Settings;
        public override Type SessionType => typeof(WonderModsModuleSession);
        public static WonderModsModuleSession Session => (WonderModsModuleSession)Instance._Session;

        public WonderModsModule()
        {
            Instance = this;
            
#if DEBUG
            // debug builds use verbose logging
            Logger.SetLogLevel(nameof(WonderModsModule), LogLevel.Verbose);
#else
            // release builds use info logging to reduce spam in log files
            Logger.SetLogLevel(nameof(WonderModsModule), LogLevel.Info);
#endif
        }

        public override void Load() => StreakHooks.Load();

        public override void Initialize() => StreakHooks.Initialize();

        public override void Unload() => StreakHooks.Unload();

        public override void CreateModMenuSection(TextMenu menu, bool inGame, FMOD.Studio.EventInstance snapshot)
		{
            // Everest's own section, with the options between the header and the hotkey config.
            // Every setting is SettingIgnore or a ButtonBinding, so base adds nothing else.
            CreateModMenuSectionHeader(menu, inGame, snapshot);
            StreakSessionMenus.AddOptions(menu);
            CreateModMenuSectionKeyBindings(menu, inGame, snapshot);
		}
        public static void WonderLog(string s)
        {
            Logger.Log(LogLevel.Debug, nameof(WonderModsModule), s);
        }

        public static void PopupMessage(string message) {
            PopupMessageUtils.Show(message, null);
            WonderLog(message);
        }
    }
}
