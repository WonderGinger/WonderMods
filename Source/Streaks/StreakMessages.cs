using System;
using System.Collections.Generic;
using System.Linq;
using Monocle;

namespace Celeste.Mod.WonderMods.Streaks;

/// The streaks' popups: everything said in one frame shows as one popup.
public static class StreakMessages
{
    static readonly List<Func<string>> messages = new();

    public static void Say(string message) => Say(() => message);

    /// For text from the dialog files, which can't be read before the language is loaded.
    public static void Say(Func<string> message) => messages.Add(message);

    /// Every frame. Messages wait for the loading screen to end: the popup needs the game's
    /// font, which loads on another thread.
    public static void Show()
    {
        if (messages.Count == 0 || Engine.Scene is null or GameLoader) return;
        WonderModsModule.PopupMessage(string.Join(" · ", messages.Select(m => m())));
        messages.Clear();
    }
}
