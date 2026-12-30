using PixelNote.Notes;

namespace PixelNote.Draw;

/// <summary>A table with its text set: where its cells are. All in points from its top left corner.</summary>
sealed class Grid
{
    public const double PadX = 7,
        PadY = 5;
    const double Line = 0.8;

    readonly TableItem table;
    readonly Setting[][] cells;
    readonly double[] lefts,
        tops;
    readonly uint paper;

    public double Width => lefts[^1];
    public double Height => tops[^1];

    public Grid(TableItem table, uint paper)
    {
        (this.table, this.paper) = (table, paper);
        lefts = [0, .. Sums(table.Columns)];
        cells = [.. table.Rows.Select(row => row.Select((cell, c) => new Setting(cell, table.Columns[c] - 2 * PadX, true, paper)).ToArray())];
        tops = [0, .. Sums(cells.Select(row => row.Max(cell => cell.Height) + 2 * PadY))];
    }

    static IEnumerable<double> Sums(IEnumerable<double> all)
    {
        var sum = 0.0;
        return all.Select(one => sum += one);
    }

    public Setting Cell(int row, int column) => cells[row][column];

    public Area Place(int row, int column) => new(lefts[column], tops[row], lefts[column + 1], tops[row + 1]);

    /// <summary>The cell at a place, or the nearest one.</summary>
    public (int Row, int Column) CellAt(double x, double y) =>
        (
            Math.Clamp(Array.FindLastIndex(tops, t => t <= y), 0, cells.Length - 1),
            Math.Clamp(Array.FindLastIndex(lefts, l => l <= x), 0, table.Columns.Length - 1)
        );

    /// <summary>The column whose right edge is at a place, or null.</summary>
    public int? EdgeAt(double x, double reach)
    {
        for (var c = 1; c < lefts.Length; c++)
            if (Math.Abs(lefts[c] - x) <= reach)
                return c - 1;
        return null;
    }

    public void Draw(Cairo.Context on, (int Row, int Column)? without = null)
    {
        var line = Tone.Mix(paper, Tone.Light(paper) < 0.35 ? 0xffffffu : 0x242329u, 0.42);
        if (table.Head)
        {
            on.Colour(line, 0.16);
            on.Rectangle(0, 0, Width, tops[1]);
            on.Fill();
        }
        for (var r = 0; r < cells.Length; r++)
        for (var c = 0; c < cells[r].Length; c++)
        {
            if (without == (r, c))
                continue;
            on.Save();
            on.Translate(lefts[c] + PadX, tops[r] + PadY);
            cells[r][c].Draw(on);
            on.Restore();
        }
        on.Colour(line);
        on.LineWidth = Line;
        foreach (var x in lefts)
        {
            on.MoveTo(x, 0);
            on.LineTo(x, Height);
        }
        foreach (var y in tops)
        {
            on.MoveTo(0, y);
            on.LineTo(Width, y);
        }
        on.LineCap = Cairo.LineCap.Square;
        on.Stroke();
    }
}
