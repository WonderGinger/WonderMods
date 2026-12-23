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

    [SettingName(DialogIds.EnableStreaksId)]
    public bool StreakCounter { get; set; } = true;
    //[SettingName(DialogIds.AlwaysShowStreakCounterId)]
    //public bool AlwaysShowStreakCounter { get; set; } = false;

    #endregion

    #region Hotkey

    [SettingName(DialogIds.KeyStreakUndoId)]
    [DefaultButtonBinding(0, Keys.None)]
    public ButtonBinding KeyStreakUndo { get; set; } = new(0, Keys.None);

    #endregion
}
