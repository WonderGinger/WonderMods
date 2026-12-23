using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Monocle;

namespace Celeste.Mod.WonderMods.StreakSessions;

/// A table row in a two-column menu: the game's button for the label, plus right-hand cells in
/// their own colours, drawn like option values (0.8 scale). Align lines a table's cells up in
/// columns; a heading row is smaller and grey.
public class RowButton : TextMenu.Button
{
    const float ValueScale = 0.8f, HeadingScale = 0.6f;
    const float Gap = 80f, ColumnGap = 50f;

    readonly (string Text, Color Color)[] cells;
    readonly float scale;
    readonly bool heading;
    float[] widths;

    public RowButton(string label, params (string, Color)[] cells) : this(label, false, cells) { }

    RowButton(string label, bool heading, (string, Color)[] cells) : base(label)
    {
        this.cells = cells;
        this.heading = heading;
        scale = heading ? HeadingScale : ValueScale;
        widths = cells.Select(c => ActiveFont.Measure(c.Item1).X * scale).ToArray();
        if (heading) Selectable = false;
    }

    public static RowButton Heading(string label, params string[] cells) =>
        new(label, true, cells.Select(c => (c, Color.Gray)).ToArray());

    /// Gives every row the widest cell of each column. The rows have the same number of cells.
    public static void Align(IReadOnlyCollection<RowButton> rows)
    {
        if (rows.Count == 0) return;
        var columns = Enumerable.Range(0, rows.First().cells.Length).Select(i => rows.Max(r => r.widths[i]))
            .Select((w, i) => i == 0 || w == 0f ? w : w + ColumnGap).ToArray();
        foreach (var row in rows) row.widths = columns;
    }

    /// Where a cell ends, from the menu's left edge.
    public float RightOf(int cell) => Container.Width - widths.Skip(cell + 1).Sum();

    public override float RightWidth() => widths.Sum() + Gap;
    public override float LeftWidth() => base.LeftWidth() * (heading ? HeadingScale : 1f);
    public override float Height() => base.Height() * (heading ? HeadingScale : 1f);

    public override void Render(Vector2 position, bool highlighted)
    {
        float alpha = Container.Alpha;
        Color stroke = Color.Black * (alpha * alpha * alpha);
        if (heading) ActiveFont.DrawOutline(Label, position, new Vector2(0f, 0.5f), Vector2.One * scale, Color.Gray * alpha, 2f, stroke);
        else base.Render(position, highlighted);
        float x = position.X + Container.Width;   // right to left, ending at the menu's edge
        for (int i = cells.Length - 1; i >= 0; i--)
        {
            if (cells[i].Text.Length > 0)
                ActiveFont.DrawOutline(cells[i].Text, new Vector2(x, position.Y), new Vector2(1f, 0.5f), Vector2.One * scale,
                    Disabled ? Color.DarkSlateGray : cells[i].Color * alpha, 2f, stroke);
            x -= widths[i];
        }
    }
}
