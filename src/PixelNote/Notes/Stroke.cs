namespace PixelNote.Notes;

public enum PenKind
{
    Ball,
    Fountain,
    Pencil,
    Marker,
}

/// <summary>One sample of the pen: where it was in points, how hard it pressed from 0 to 1, and the milliseconds since the stroke began.</summary>
public readonly record struct Dot(float X, float Y, float Press, int Ms);

/// <summary>A line of ink. It never changes: moving or cutting it makes a new one. The times are kept because reading handwriting works better with them.</summary>
public sealed class Stroke(PenKind kind, uint colour, double width, Dot[] dots)
{
    /// <summary>A pen without pressure, such as a mouse, presses this hard.</summary>
    public const float UsualPress = 0.5f;

    public PenKind Kind => kind;
    public uint Colour => colour;
    public double Width => width;
    public Dot[] Dots => dots;

    /// <summary>All the area the ink can cover.</summary>
    public Area Bounds { get; } = Measure(dots, width);

    static Area Measure(Dot[] dots, double width)
    {
        var (x0, y0, x1, y1) = (float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
        foreach (var dot in dots)
            (x0, y0, x1, y1) = (Math.Min(x0, dot.X), Math.Min(y0, dot.Y), Math.Max(x1, dot.X), Math.Max(y1, dot.Y));
        return new Area(x0, y0, x1, y1).Grow(width);
    }

    public Stroke Coloured(uint to) => new(kind, to, width, dots);

    public Stroke Moved(double dx, double dy) => new(kind, colour, width, [.. dots.Select(d => d with { X = (float)(d.X + dx), Y = (float)(d.Y + dy) })]);

    public Stroke Scaled(double by, double fromX, double fromY) =>
        new(kind, colour, width * by, [.. dots.Select(d => d with { X = (float)(fromX + (d.X - fromX) * by), Y = (float)(fromY + (d.Y - fromY) * by) })]);

    /// <summary>Whether a round tip at x and y touches the ink.</summary>
    public bool Touches(double x, double y, double reach)
    {
        reach += width / 2;
        if (!Bounds.Holds(x, y, reach))
            return false;
        if (dots.Length == 1)
            return Far(x, y, dots[0], dots[0]) <= reach;
        for (var i = 1; i < dots.Length; i++)
            if (Far(x, y, dots[i - 1], dots[i]) <= reach)
                return true;
        return false;
    }

    /// <summary>How far a point is from the straight line between two dots.</summary>
    static double Far(double x, double y, Dot a, Dot b)
    {
        var (dx, dy) = ((double)b.X - a.X, (double)b.Y - a.Y);
        var length = dx * dx + dy * dy;
        var along = length == 0 ? 0 : Math.Clamp(((x - a.X) * dx + (y - a.Y) * dy) / length, 0, 1);
        return Math.Sqrt(Math.Pow(a.X + along * dx - x, 2) + Math.Pow(a.Y + along * dy - y, 2));
    }

    /// <summary>What is left after a round tip was rubbed over it: this stroke itself if it was not touched, else the pieces.</summary>
    public IReadOnlyList<Stroke> Rubbed(double x, double y, double reach)
    {
        if (!Touches(x, y, reach))
            return [this];
        const float FinestStep = 1.5f;
        var pieces = new List<Stroke>();
        var piece = new List<Dot>();
        void Close()
        {
            if (piece.Count > 1 || piece.Count == 1 && dots.Length == 1)
                pieces.Add(new(kind, colour, width, [.. piece]));
            piece.Clear();
        }
        // NOTE: the dots of a fast stroke or a shape lie far apart, so the way between them is walked in small steps to cut it cleanly.
        for (var i = 0; i < dots.Length; i++)
        {
            var from = dots[Math.Max(0, i - 1)];
            var to = dots[i];
            var steps = Math.Max(1, (int)(MathF.Sqrt(MathF.Pow(to.X - from.X, 2) + MathF.Pow(to.Y - from.Y, 2)) / FinestStep));
            var near = steps > 1 && Far(x, y, from, to) <= reach + width / 2;
            for (var step = near ? 1 : steps; step <= steps; step++)
            {
                var share = (float)step / steps;
                var dot = new Dot(
                    from.X + (to.X - from.X) * share,
                    from.Y + (to.Y - from.Y) * share,
                    from.Press + (to.Press - from.Press) * share,
                    (int)(from.Ms + (to.Ms - from.Ms) * share)
                );
                if (Far(x, y, dot, dot) <= reach + width / 2)
                    Close();
                else
                    piece.Add(dot);
            }
        }
        Close();
        return pieces;
    }

    /// <summary>Whether most of the ink lies inside a closed line.</summary>
    public bool IsInside(IReadOnlyList<(double X, double Y)> loop)
    {
        const double Most = 0.6;
        return dots.Count(d => Loop.Holds(loop, d.X, d.Y)) >= dots.Length * Most;
    }
}

public static class Loop
{
    /// <summary>Whether a point lies inside a closed line, by counting how often a ray from it crosses that line.</summary>
    public static bool Holds(IReadOnlyList<(double X, double Y)> loop, double x, double y)
    {
        var inside = false;
        for (int i = 0, j = loop.Count - 1; i < loop.Count; j = i++)
        {
            var (a, b) = (loop[i], loop[j]);
            if (a.Y > y != b.Y > y && x < (b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X)
                inside = !inside;
        }
        return inside;
    }
}
