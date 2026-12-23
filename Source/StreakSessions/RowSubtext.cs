using System.Linq;
using Microsoft.Xna.Framework;
using Monocle;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// Small text under a table row while it's selected: one under its label, in light grey, and one
/// under some of the cells, in colours of their own. Any can be empty.
public class RowSubtext : TextMenuExt.EaseInSubHeaderExt
{
    readonly RowButton row;
    readonly (int Cell, string Text, Color Color)[] underCells;

    /// Adds a row's subtext to the menu, after the row.
    public static void Add(TextMenu menu, RowButton row, string underLabel, params (int Cell, string Text, Color)[] underCells)
    {
        if (underLabel.Length == 0 && underCells.All(c => c.Text.Length == 0)) return;
        var line = new RowSubtext(menu, row, underLabel, underCells);
        row.OnEnter += () => line.FadeVisible = true;
        row.OnLeave += () => line.FadeVisible = false;
        menu.Add(line);
    }

    // a space keeps the line's height without a label
    RowSubtext(TextMenu menu, RowButton row, string underLabel, (int, string, Color)[] underCells)
        : base(underLabel.Length > 0 ? underLabel : " ", false, menu)
    {
        this.row = row;
        this.underCells = underCells;
        TextColor = Color.LightGray;
        HeightExtra = 0f;
    }

    public override void Render(Vector2 position, bool highlighted)
    {
        base.Render(position, highlighted);
        float alpha = Container.Alpha * Alpha;
        foreach (var (cell, text, color) in underCells)
            if (text.Length > 0)
                ActiveFont.DrawOutline(text, position + new Vector2(row.RightOf(cell), 0f), new Vector2(1f, 0.5f), Vector2.One * 0.6f,
                    color * alpha, 2f, Color.Black * (alpha * alpha * alpha));
    }
}
