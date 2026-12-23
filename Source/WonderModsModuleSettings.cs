using Microsoft.Xna.Framework.Input;

namespace Celeste.Mod.WonderMods;
[SettingName(DialogIds.WonderMods)]
public class WonderModsModuleSettings : EverestModuleSettings
{
    public static WonderModsModuleSettings Instance { get; private set; }
    public WonderModsModuleSettings()
    {
        Instance = this;
    }

    #region Streaks

    /// Streaks outside a session are counted.
    [SettingIgnore]   // added by StreakSessionMenus.AddOptions
    public bool StreakCounter { get; set; } = true;
    /// The plan in use (by name); set in the Practice menu.
    [SettingIgnore]
    public string StreakList { get; set; } = "";
    /// The method in use; set in the Practice menu.
    [SettingIgnore]
    public StreakSessions.PracticeMethod StreakMethod { get; set; }

    /// When the standards were last downloaded.
    [SettingIgnore]
    public System.DateTime? StandardsDownloaded { get; set; }

    //[SettingName(DialogIds.AlwaysShowStreakCounterId)]
    //public bool AlwaysShowStreakCounter { get; set; } = false;

    #endregion

    #region Hotkey

    [SettingName(DialogIds.KeyStreakUndoId)]
    [DefaultButtonBinding(0, Keys.None)]
    public ButtonBinding KeyStreakUndo { get; set; } = new(0, Keys.None);

    [SettingName(DialogIds.KeyOpenPracticeId)]
    [DefaultButtonBinding(0, Keys.None)]
    public ButtonBinding KeyOpenPractice { get; set; } = new(0, Keys.None);

    #endregion
}
