using System;
using System.Linq;
using System.Reflection;
using Celeste.Mod.SpeedrunTool;
using Celeste.Mod.SpeedrunTool.RoomTimer;
using Microsoft.Xna.Framework;
using Monocle;
using static Celeste.Mod.WonderMods.StreakSessions.StreakText;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// The session as a segment under the game's timer, drawn like it: the streak ("2/3", best 2)
/// or a rank pass's tries, then a smaller row with the time left, the goal and a rank pass's
/// best run. While it's paused, "paused" and why.
/// The berry count moves down when it would overlap.
[Tracked]
public class StreakSessionHud : Entity
{
    // The game's timer is a 38px row at y 60, with 0.6-scale rows under it for the file
    // timer or SpeedrunTool's room timer.
    private const float TimerY = 60f, Row = 38f, SmallScale = 0.6f, Gap = 6f, TextLeft = 32f;
    private const float SegmentHeight = Row * (1f + SmallScale);
    // TotalStrawberriesDisplay centres its 38px background 12px below its Y.
    private const float BerryTop = 12f - Row / 2f;

    // The game's finished-time colours, red for over time, and amber for paused.
    private static readonly Color Passed = Calc.HexToColor("6ded87"), PassedDim = Calc.HexToColor("43d14c");
    private static readonly Color Over = Color.LightCoral, OverDim = Color.IndianRed;
    private static readonly Color Paused = Calc.HexToColor("ffc04d");

    private float lerp;
    private SpeedrunTimerDisplay timer;

    public StreakSessionHud()
    {
        Tag = Tags.HUD | Tags.Global | Tags.PauseUpdate | Tags.TransitionUpdate;
    }

    public static void AddTo(Level level) => level.Add(new StreakSessionHud());

    private static StreakSession Shown =>
        StreakSessionsManager.Session is { Paused: not PauseReason.Left } s ? s : null;

    public override void Update()
    {
        base.Update();
        lerp = Shown == null ? 0f : Calc.Approach(lerp, 1f, Engine.RawDeltaTime * 4f);
    }

    // srta (SpeedrunTool Additions) can draw a delta row under the room timer's PB row. It's
    // optional and closed source, so its setting is read by name.
    private static readonly Lazy<Func<bool>> SrtaDeltasOn = new(() =>
    {
        EverestModule srta = Everest.Modules.FirstOrDefault(m => m.Metadata.Name == "srta");
        PropertyInfo setting = srta?.SettingsType?.GetProperty("ShowRoomDeltas");
        return setting == null ? () => false : () => setting.GetValue(srta._Settings) is true;
    });

    /// Just under the game's timer and the rows mods add to it, following it as it slides in and out.
    private float SegmentTop()
    {
        if (timer?.Scene != Scene) timer = Scene.Entities.FindFirst<SpeedrunTimerDisplay>();
        if (timer == null) return TimerY;
        float rows = 1f;
        if (SpeedrunToolSettings.Instance is { Enabled: true, RoomTimerType: not RoomTimerType.Off })
            rows += SmallScale * (SrtaDeltasOn.Value() ? 2f : 1f);
        else if (Settings.Instance.SpeedrunClock == SpeedrunType.File)
            rows += SmallScale;
        return TimerY + (Row * rows + Gap) * timer.DrawLerp;
    }

    public static void MoveBerriesDown(On.Celeste.TotalStrawberriesDisplay.orig_Render orig, TotalStrawberriesDisplay self)
    {
        float push = self.Scene?.Tracker.GetEntity<StreakSessionHud>() is { lerp: > 0f } hud
            ? Math.Max(0f, hud.SegmentTop() + SegmentHeight + Gap - (self.Y + BerryTop)) * Ease.CubeOut(hud.lerp)
            : 0f;
        self.Y += push;
        orig(self);
        self.Y -= push;
    }

    public override void Render()
    {
        if (lerp <= 0f || Shown is not StreakSession s) return;
        if (SpeedrunTimerDisplay.numberWidth == 0f) SpeedrunTimerDisplay.CalculateBaseSizes();
        float x = -300f * Ease.CubeIn(1f - lerp), top = SegmentTop();
        bool paused = s.Paused != PauseReason.None;
        TimeSpan? left = s.Left(DateTime.Now);
        bool over = left < TimeSpan.Zero, passed = s.Reached && !over;
        var plain = paused ? (Color.Gray, Color.Gray) : (Color.White, Color.LightGray);

        string streak = s.IsRankPass ? s.Runs.ToString() : $"{s.Streak}/{s.Target}";
        string beside = paused ? T("HUD_PAUSED") : !s.IsRankPass ? T("HUD_BEST", s.Best) : T(s.Runs == 1 ? "HUD_TRY" : "HUD_TRIES");
        float besideX = TextLeft + SpeedrunTimerDisplay.GetTimeWidth(streak) + 10f;
        DrawBackground(x, top, 1f, besideX + ActiveFont.Measure(beside).X * 0.5f);
        DrawDigits(new Vector2(x + TextLeft, top + 44f), streak, 1f, passed && !paused ? (Passed, PassedDim) : plain);
        DrawWords(new Vector2(x + besideX, top + 36f), beside, 0.5f, paused ? Paused : Color.LightGray);

        string why = s.Paused switch
        {
            PauseReason.RoomTimer => T("HUD_ROOM_TIMER"),
            PauseReason.EndPoint => T("HUD_END_POINT"),
            PauseReason.Room => T("HUD_ROOM"),
            _ => null,
        };
        if (why != null) DrawSecondRow(x, top + Row, null, default, why);
        else DrawSecondRow(x, top + Row, left is TimeSpan l ? (over ? "-" : "") + StreakTime.Clock(l.Duration()) : null,
            over ? (Over, OverDim) : passed ? (Passed, PassedDim) : plain, Goal(s));
    }

    private static string Goal(StreakSession s) => s.IsRankPass && s.BestRun is long best
        ? T("HUD_GOAL_BEST", StreakTime.Short(s.GoalTicks), StreakTime.Short(best)) : T("HUD_GOAL", StreakTime.Short(s.GoalTicks));

    /// The smaller row: a clock, if there is one, then words.
    private static void DrawSecondRow(float x, float top, string clock, (Color, Color) clockColor, string words)
    {
        float wordsX = TextLeft + (clock == null ? 0f : SpeedrunTimerDisplay.GetTimeWidth(clock, SmallScale) + 8f);
        // a pixel up, to close the gap the game leaves between its two timer rows
        DrawBackground(x, top - 1f, SmallScale, wordsX + ActiveFont.Measure(words).X * 0.4f);
        if (clock != null) DrawDigits(new Vector2(x + TextLeft, top + 28.4f), clock, SmallScale, clockColor);
        DrawWords(new Vector2(x + wordsX, top + 26f), words, 0.4f, Color.LightGray);
    }

    /// The timer's background, stretched with black on the left to fit the text.
    private static void DrawBackground(float x, float top, float scale, float textRight)
    {
        MTexture bg = GFX.Gui["strawberryCountBG"];
        float width = Math.Max(bg.Width, textRight / scale + 40f) * scale;
        float bgLeft = width - bg.Width * scale;
        Draw.Rect(x, top, bgLeft + 2f, bg.Height * scale, Color.Black);
        bg.Draw(new Vector2(x + bgLeft, top), Vector2.Zero, Color.White, scale);
    }

    /// Digits spaced like the game's timer (SpeedrunTimerDisplay.DrawTime), in any colour.
    private static void DrawDigits(Vector2 at, string text, float scale, (Color Main, Color Dim) color)
    {
        Language english = Dialog.Languages["english"];
        foreach (char c in text)
        {
            bool spacer = c is ':' or '.';
            float width = ((spacer ? SpeedrunTimerDisplay.spacerWidth : SpeedrunTimerDisplay.numberWidth) + 4f) * scale;
            english.Font.DrawOutline(english.FontFaceSize, c.ToString(), new Vector2(at.X + width / 2f, at.Y),
                new Vector2(0.5f, 1f), Vector2.One * scale, spacer ? color.Dim : color.Main, 2f, Color.Black);
            at.X += width;
        }
    }

    private static void DrawWords(Vector2 at, string text, float scale, Color color) =>
        ActiveFont.DrawOutline(text, at, new Vector2(0f, 1f), Vector2.One * scale, color, 2f, Color.Black);
}
