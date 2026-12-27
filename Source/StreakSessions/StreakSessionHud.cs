using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Monocle;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// The session under the game's timer, drawn like its small rows (SessionOverlay has what they say).
/// The berry count is moved down below them.
[Tracked]
public class StreakSessionHud : Entity
{
    // The game's timer is a 38px row at y 60, with 0.6-scale rows under it for the file
    // timer or SpeedrunTool's room timer.
    private const float TimerY = 60f, Row = 38f, SmallScale = 0.6f, WordScale = 0.4f, TextLeft = 32f, Space = 14f;
    // each row's background reaches a pixel into the next, so nothing shows between them
    private const float Step = 24f, Overlap = 1f;
    // from the bottom of the second row to the berry count's Y, with room for the berry's leaf
    private const float ToBerries = 45f;

    // The game's finished-time colours, red for over time, and amber for paused.
    private static readonly Color Passed = Calc.HexToColor("6ded87"), PassedDim = Calc.HexToColor("43d14c");
    private static readonly Color Over = Color.LightCoral, OverDim = Color.IndianRed;
    private static readonly Color Paused = Calc.HexToColor("ffc04d");

    private SpeedrunTimerDisplay timer;

    public StreakSessionHud()
    {
        Tag = Tags.HUD | Tags.Global | Tags.PauseUpdate | Tags.TransitionUpdate;
        Depth = -99;   // over dialog like the game's timer, which is at -100
    }

    public static void AddTo(Level level) => level.Add(new StreakSessionHud());

    private static StreakSession Shown => StreakSessionsManager.Runner.Session is { Paused: not PauseReason.Left } s ? s : null;

    // srta (SpeedrunTool Additions) can draw a delta row under the room timer's PB row. It's
    // optional and closed source, so its setting is read by name.
    private static readonly Lazy<Func<bool>> SrtaDeltasOn = new(() =>
    {
        EverestModule srta = Everest.Modules.FirstOrDefault(m => m.Metadata.Name == "srta");
        PropertyInfo setting = srta?.SettingsType?.GetProperty("ShowRoomDeltas");
        return setting == null ? () => false : () => setting.GetValue(srta._Settings) is true;
    });

    /// Just under the game's timer and the rows mods add to it, following it as it slides in and out.
    private float TimersBottom()
    {
        if (timer?.Scene != Scene) timer = Scene.Entities.FindFirst<SpeedrunTimerDisplay>();
        if (timer == null) return TimerY;
        float rows = 1f;
        if (StreakSessionsManager.Game.TimerOn())
            rows += SmallScale * (SrtaDeltasOn.Value() ? 2f : 1f);
        else if (Settings.Instance.SpeedrunClock == SpeedrunType.File)
            rows += SmallScale;
        return TimerY + Row * rows * timer.DrawLerp;
    }

    /// Keeps the berry count below both rows during a session, whether they're there or not.
    public static void MoveBerries(On.Celeste.TotalStrawberriesDisplay.orig_Render orig, TotalStrawberriesDisplay self)
    {
        float y = self.Y;
        if (Shown != null && self.Scene?.Tracker.GetEntity<StreakSessionHud>() is { } hud)
            self.Y = Math.Max(y, hud.TimersBottom() + 2f * Step + ToBerries);
        orig(self);
        self.Y = y;
    }

    public override void Render()
    {
        if (Shown is not { } s) return;
        if (SpeedrunTimerDisplay.numberWidth == 0f) SpeedrunTimerDisplay.CalculateBaseSizes();
        var rows = SessionOverlay.Rows(s, DateTime.Now, StreakSessionsManager.Runner.BetweenRuns || Scene is Level { Paused: true });
        float top = TimersBottom() - Overlap;
        // every background first, and the text from the bottom up, or a row would cover the letters hanging out of the one above
        for (int i = 0; i < rows.Count; i++) DrawBackground(top + i * Step, RightOf(rows[i]));
        for (int i = rows.Count - 1; i >= 0; i--) DrawPieces(top + i * Step, rows[i]);
    }

    private static float CharWidth(char c) => ((c is ':' or '.' ? SpeedrunTimerDisplay.spacerWidth : SpeedrunTimerDisplay.numberWidth) + 4f) * SmallScale;
    private static float WidthOf(OverlayPiece p) => p.IsDigits ? p.Text.Sum(CharWidth) : ActiveFont.Measure(p.Text).X * WordScale;
    private static float RightOf(List<OverlayPiece> row) => TextLeft + row.Sum(WidthOf) + Space * (row.Count - 1);

    private static void DrawPieces(float top, List<OverlayPiece> row)
    {
        float x = TextLeft;
        foreach (var piece in row)
        {
            var (main, dim) = piece.Tone switch
            {
                Tone.Passed => (Passed, PassedDim),
                Tone.Over => (Over, OverDim),
                Tone.Paused => (Paused, Paused),
                _ => (piece.IsDigits ? Color.White : Color.LightGray, Color.LightGray),
            };
            if (piece.IsDigits) DrawDigits(new Vector2(x, top + 31.6f), piece.Text, main, dim);
            else ActiveFont.DrawOutline(piece.Text, new Vector2(x, top + 27.2f), new Vector2(0f, 1f), Vector2.One * WordScale, main, 2f, Color.Black);
            x += WidthOf(piece) + Space;
        }
    }

    /// The timer's background, a row high, stretched with black on the left.
    private static void DrawBackground(float top, float textRight)
    {
        MTexture bg = GFX.Gui["strawberryCountBG"];
        float left = Math.Max(0f, textRight + (40f - bg.Width) * SmallScale), height = Step + Overlap;
        Draw.Rect(0f, top, left + 2f, height, Color.Black);
        bg.Draw(new Vector2(left, top), Vector2.Zero, Color.White, new Vector2(SmallScale, height / bg.Height));
    }

    /// Digits spaced like the game's timer (SpeedrunTimerDisplay.DrawTime), in any colour.
    private static void DrawDigits(Vector2 at, string text, Color main, Color dim)
    {
        Language english = Dialog.Languages["english"];
        foreach (char c in text)
        {
            float width = CharWidth(c);
            english.Font.DrawOutline(english.FontFaceSize, c.ToString(), new Vector2(at.X + width / 2f, at.Y),
                new Vector2(0.5f, 1f), Vector2.One * SmallScale, c is ':' or '.' ? dim : main, 2f, Color.Black);
            at.X += width;
        }
    }
}
