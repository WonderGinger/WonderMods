using System;
using Microsoft.Xna.Framework;
using Monocle;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// The game's slider with its value in a colour that depends on the value. Drawn like the
/// game's TextMenu.Option (label, wiggling value, swaying arrows), except for the value's colour.
public class ColoredSlider : TextMenu.Slider
{
    readonly Func<int, Color> valueColor;

    public ColoredSlider(string label, Func<int, string> values, int min, int max, int value, Func<int, Color> valueColor)
        : base(label, values, min, max, value)
    {
        this.valueColor = valueColor;
    }

    public override void Render(Vector2 position, bool highlighted)
    {
        float alpha = Container.Alpha;
        Color stroke = Color.Black * (alpha * alpha * alpha);
        Color color = Disabled ? Color.DarkSlateGray : (highlighted ? Container.HighlightColor : UnselectedColor) * alpha;
        ActiveFont.DrawOutline(Label, position, new Vector2(0f, 0.5f), Vector2.One, color, 2f, stroke);
        if (Values.Count == 0) return;

        float right = RightWidth();
        float wiggle = ValueWiggler.Value * 8f;
        Color value = Disabled ? Color.DarkSlateGray : valueColor(Index) * alpha;
        ActiveFont.DrawOutline(Values[Index].Item1, position + new Vector2(Container.Width - right * 0.5f + lastDir * wiggle, 0f),
            new Vector2(0.5f, 0.5f), Vector2.One * 0.8f, value, 2f, stroke);

        Vector2 sway = Vector2.UnitX * (highlighted ? (float)Math.Sin(sine * 4f) * 4f : 0f);
        bool canLeft = Index > 0, canRight = Index < Values.Count - 1;
        ActiveFont.DrawOutline("<", position + new Vector2(Container.Width - right + 40f + (lastDir < 0 ? -wiggle : 0f), 0f) - (canLeft ? sway : Vector2.Zero),
            new Vector2(0.5f, 0.5f), Vector2.One, canLeft ? color : Color.DarkSlateGray * alpha, 2f, stroke);
        ActiveFont.DrawOutline(">", position + new Vector2(Container.Width - 40f + (lastDir > 0 ? wiggle : 0f), 0f) + (canRight ? sway : Vector2.Zero),
            new Vector2(0.5f, 0.5f), Vector2.One, canRight ? color : Color.DarkSlateGray * alpha, 2f, stroke);
    }
}
