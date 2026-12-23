using System.Linq;
using Microsoft.Xna.Framework;
using Monocle;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// A centred line of small text in coloured pieces, like the game's sub-headers.
public class MenuLine : TextMenu.Item
{
    const float Scale = 0.6f;

    readonly (string Text, Color Color)[] pieces;

    public MenuLine(params (string, Color)[] pieces)
    {
        this.pieces = pieces;
        Selectable = false;
        IncludeWidthInMeasurement = false;
    }

    public MenuLine(string text) : this((text, Color.Gray)) { }

    public override float Height() => ActiveFont.LineHeight * Scale + 12f;

    public override void Render(Vector2 position, bool highlighted)
    {
        float alpha = Container.Alpha;
        Color stroke = Color.Black * (alpha * alpha * alpha);
        var at = position + new Vector2((Container.Width - pieces.Sum(p => ActiveFont.Measure(p.Text).X) * Scale) / 2f, 0f);
        foreach (var (text, color) in pieces)
        {
            ActiveFont.DrawOutline(text, at, new Vector2(0f, 0.5f), Vector2.One * Scale, color * alpha, 2f, stroke);
            at.X += ActiveFont.Measure(text).X * Scale;
        }
    }
}
