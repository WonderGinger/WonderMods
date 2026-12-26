using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Celeste.Mod.SpeedrunTool;
using Celeste.Mod.SpeedrunTool.RoomTimer;
using Microsoft.Xna.Framework;
using Monocle;
using static Celeste.Mod.WonderMods.StreakSessions.StreakText;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// The session under the game's timer, drawn like its small row: the streak and the time left
/// ("2/3 11:58"), a rank pass's tries, or why it's paused. Hidden while the berry count is there.
[Tracked]
public class StreakSessionHud : Entity
{
    // The game's timer is a 38px row at y 60, with 0.6-scale rows under it for the file
    // timer or SpeedrunTool's room timer.
    private const float TimerY = 60f, Row = 38f, SmallScale = 0.6f, Gap = 6f, WordScale = 0.4f, TextLeft = 32f;

    // The game's finished-time colours, red for over time, and amber for paused.
    private static readonly Color Passed = Calc.HexToColor("6ded87"), PassedDim = Calc.HexToColor("43d14c");
    private static readonly Color Over = Color.LightCoral, OverDim = Color.IndianRed;
    private static readonly Color Paused = Calc.HexToColor("ffc04d");

    private SpeedrunTimerDisplay timer;
    private TotalStrawberriesDisplay berries;

    public StreakSessionHud()
    {
        Tag = Tags.HUD | Tags.Global | Tags.PauseUpdate | Tags.TransitionUpdate;
    }

    public static void AddTo(Level level) => level.Add(new StreakSessionHud());

    private static Standing Shown =>
        StreakSessionsManager.Runner.Session is { Paused: not PauseReason.Left } s ? Standing.Of(s, DateTime.Now) : null;

    private bool BerriesShown
    {
        get
        {
            if (berries?.Scene != Scene) berries = Scene.Entities.FindFirst<TotalStrawberriesDisplay>();
            return berries is { DrawLerp: > 0f };
        }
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
    private float TimersBottom()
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

    public override void Render()
    {
        if (BerriesShown || Shown is not { } s) return;
        if (SpeedrunTimerDisplay.numberWidth == 0f) SpeedrunTimerDisplay.CalculateBaseSizes();
        DrawRow(TimersBottom(), s.Paused == PauseReason.None ? Pieces(s) : new() { Words(PausedText(s.Paused), Paused) });
    }

    private static List<Piece> Pieces(Standing s)
    {
        bool over = s.Outcome == Outcome.OverTime;
        var plain = s.Passed ? (Passed, PassedDim) : (Color.White, Color.LightGray);
        if (s.IsRankPass) return new() { Digits($"{s.Tries}", plain), Words(T(s.Tries == 1 ? "HUD_TRY" : "HUD_TRIES"), Color.LightGray) };
        var pieces = new List<Piece> { Digits($"{s.Streak}/{s.Target}", plain) };
        if (s.Left is TimeSpan l) pieces.Add(Digits((over ? "-" : "") + StreakTime.Clock(l.Duration()), over ? (Over, OverDim) : plain));
        return pieces;
    }

    /// Part of the row: digits like the timer's, or words.
    private readonly record struct Piece(string Text, bool IsDigits, Color Main, Color Dim)
    {
        public float Width => IsDigits ? SpeedrunTimerDisplay.GetTimeWidth(Text, SmallScale) : ActiveFont.Measure(Text).X * WordScale;
    }

    private static Piece Digits(string text, (Color Main, Color Dim) color) => new(text, true, color.Main, color.Dim);
    private static Piece Words(string text, Color color) => new(text, false, color, color);

    private static void DrawRow(float top, List<Piece> pieces)
    {
        const float space = 14f;
        float right = TextLeft + pieces.Sum(p => p.Width) + space * (pieces.Count - 1);
        // a pixel up, to close the gap the game leaves between its two timer rows
        DrawBackground(top - 1f, Math.Max(GFX.Gui["strawberryCountBG"].Width, right / SmallScale + 40f) * SmallScale);
        float x = TextLeft;
        foreach (var piece in pieces)
        {
            if (piece.IsDigits) DrawDigits(new Vector2(x, top + 28.4f), piece);
            else ActiveFont.DrawOutline(piece.Text, new Vector2(x, top + 26f), new Vector2(0f, 1f), Vector2.One * WordScale, piece.Main, 2f, Color.Black);
            x += piece.Width + space;
        }
    }

    /// The timer's background, stretched with black on the left.
    private static void DrawBackground(float top, float width)
    {
        MTexture bg = GFX.Gui["strawberryCountBG"];
        float left = width - bg.Width * SmallScale;
        Draw.Rect(0f, top, left + 2f, bg.Height * SmallScale, Color.Black);
        bg.Draw(new Vector2(left, top), Vector2.Zero, Color.White, SmallScale);
    }

    /// Digits spaced like the game's timer (SpeedrunTimerDisplay.DrawTime), in any colour.
    private static void DrawDigits(Vector2 at, Piece piece)
    {
        Language english = Dialog.Languages["english"];
        foreach (char c in piece.Text)
        {
            bool spacer = c is ':' or '.';
            float width = ((spacer ? SpeedrunTimerDisplay.spacerWidth : SpeedrunTimerDisplay.numberWidth) + 4f) * SmallScale;
            english.Font.DrawOutline(english.FontFaceSize, c.ToString(), new Vector2(at.X + width / 2f, at.Y),
                new Vector2(0.5f, 1f), Vector2.One * SmallScale, spacer ? piece.Dim : piece.Main, 2f, Color.Black);
            at.X += width;
        }
    }
}
