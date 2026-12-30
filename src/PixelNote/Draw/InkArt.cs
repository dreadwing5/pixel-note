using PixelNote.Notes;

namespace PixelNote.Draw;

/// <summary>Draws ink. A stroke is one closed outline, as wide at every place as the pen pressed there.</summary>
static class InkArt
{
    /// <summary>A turn sharper than this, as the cosine between two steps, gets a round corner of its own.</summary>
    const double Sharp = 0.35;
    const int CapSteps = 6,
        GrainSize = 96;
    const double GrainPerPoint = 2.2;

    static readonly Dictionary<uint, Cairo.SurfacePattern> Grains = [];

    public static double WidthAt(PenKind kind, double width, double press) =>
        kind switch
        {
            PenKind.Fountain => width * (0.3 + 1.4 * press),
            PenKind.Pencil => width * (0.75 + 0.5 * press),
            PenKind.Ball => width * (0.88 + 0.24 * press),
            _ => width,
        };

    public static void Draw(Cairo.Context on, Stroke stroke, uint paper)
    {
        if (stroke.Kind == PenKind.Marker)
            Mark(on, stroke, paper);
        else
        {
            var colour = Tone.Seen(stroke.Colour, paper);
            Outline(on, stroke);
            if (stroke.Kind == PenKind.Pencil)
                on.SetSource(Grain(colour));
            else
                on.Colour(colour);
            on.Fill();
        }
    }

    static void Mark(Cairo.Context on, Stroke stroke, uint paper)
    {
        const double OnDark = 0.38;
        var dark = Tone.Light(paper) < 0.35;
        on.Save();
        on.Colour(stroke.Colour, dark ? OnDark : 1);
        // NOTE: multiplying keeps words and lines under the marker as dark as they were, like real ink on paper.
        on.Operator = dark ? Cairo.Operator.Over : Cairo.Operator.Multiply;
        (on.LineWidth, on.LineCap, on.LineJoin) = (stroke.Width, stroke.Dots.Length == 1 ? Cairo.LineCap.Round : Cairo.LineCap.Butt, Cairo.LineJoin.Round);
        Middle(on, stroke.Dots);
        on.Stroke();
        on.Restore();
    }

    /// <summary>The way of the pen as one smooth line.</summary>
    static void Middle(Cairo.Context on, Dot[] dots)
    {
        on.MoveTo(dots[0].X, dots[0].Y);
        if (dots.Length < 3)
        {
            on.LineTo(dots[^1].X, dots[^1].Y);
            return;
        }
        for (var i = 1; i < dots.Length - 1; i++)
            Bend(on, dots[i].X, dots[i].Y, (dots[i].X + dots[i + 1].X) / 2.0, (dots[i].Y + dots[i + 1].Y) / 2.0);
        on.LineTo(dots[^1].X, dots[^1].Y);
    }

    /// <summary>A curve with one control point. Cairo only knows those with two.</summary>
    static void Bend(Cairo.Context on, double cx, double cy, double x, double y)
    {
        on.GetCurrentPoint(out var fromX, out var fromY);
        on.CurveTo(fromX + (cx - fromX) * 2 / 3, fromY + (cy - fromY) * 2 / 3, x + (cx - x) * 2 / 3, y + (cy - y) * 2 / 3, x, y);
    }

    static void Outline(Cairo.Context on, Stroke stroke)
    {
        var dots = stroke.Dots;
        on.NewPath();
        if (dots.Length == 1)
        {
            on.Arc(dots[0].X, dots[0].Y, WidthAt(stroke.Kind, stroke.Width, dots[0].Press) / 2, 0, Math.Tau);
            return;
        }
        // NOTE: at a sharp corner the outline would fold over itself, so the stroke is drawn as pieces that overlap there. Together they are filled only once.
        var from = 0;
        for (var i = 1; i < dots.Length; i++)
            if (i == dots.Length - 1 || IsCorner(dots[i - 1], dots[i], dots[i + 1]))
            {
                Piece(on, stroke, from, i);
                from = i;
            }
    }

    static bool IsCorner(Dot a, Dot b, Dot c)
    {
        var (ax, ay, bx, by) = ((double)b.X - a.X, (double)b.Y - a.Y, (double)c.X - b.X, (double)c.Y - b.Y);
        var lengths = Math.Sqrt((ax * ax + ay * ay) * (bx * bx + by * by));
        return lengths > 0 && (ax * bx + ay * by) / lengths < Sharp;
    }

    static void Piece(Cairo.Context on, Stroke stroke, int from, int to)
    {
        var count = to - from + 1;
        Span<(double X, double Y)> left = count <= 256 ? stackalloc (double, double)[count] : new (double, double)[count];
        Span<(double X, double Y)> right = count <= 256 ? stackalloc (double, double)[count] : new (double, double)[count];
        var dots = stroke.Dots.AsSpan(from, count);
        var (wayX, wayY) = (1.0, 0.0);
        for (var i = 0; i < count; i++)
        {
            var (before, after) = (dots[Math.Max(0, i - 1)], dots[Math.Min(count - 1, i + 1)]);
            var (dx, dy) = ((double)after.X - before.X, (double)after.Y - before.Y);
            var length = Math.Sqrt(dx * dx + dy * dy);
            if (length > 0)
                (wayX, wayY) = (dx / length, dy / length);
            var half = WidthAt(stroke.Kind, stroke.Width, dots[i].Press) / 2;
            left[i] = (dots[i].X + wayY * half, dots[i].Y - wayX * half);
            right[i] = (dots[i].X - wayY * half, dots[i].Y + wayX * half);
        }
        on.MoveTo(left[0].X, left[0].Y);
        Along(on, left);
        Cap(on, dots[^1], left[^1], right[^1]);
        right.Reverse();
        Along(on, right);
        Cap(on, dots[0], right[^1], left[0]);
        on.ClosePath();
    }

    static void Along(Cairo.Context on, Span<(double X, double Y)> side)
    {
        for (var i = 1; i < side.Length - 1; i++)
            Bend(on, side[i].X, side[i].Y, (side[i].X + side[i + 1].X) / 2, (side[i].Y + side[i + 1].Y) / 2);
        on.LineTo(side[^1].X, side[^1].Y);
    }

    /// <summary>Half a circle around the end of a stroke, from one side to the other.</summary>
    static void Cap(Cairo.Context on, Dot end, (double X, double Y) from, (double X, double Y) to)
    {
        var (x, y) = (from.X - end.X, from.Y - end.Y);
        for (var step = 1; step < CapSteps; step++)
        {
            var (sin, cos) = Math.SinCos(Math.PI * step / CapSteps);
            on.LineTo(end.X + x * cos - y * sin, end.Y + x * sin + y * cos);
        }
        on.LineTo(to.X, to.Y);
    }

    /// <summary>The colour of a pencil, which only sticks to the high spots of the paper.</summary>
    static Cairo.SurfacePattern Grain(uint colour)
    {
        if (Grains.TryGetValue(colour, out var known))
            return known;
        var surface = Brushes.Surface(GrainSize, GrainSize);
        var dice = new Random(7);
        surface.Flush();
        var pixels = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(surface.GetData());
        for (var i = 0; i < pixels.Length; i++)
        {
            var alpha = dice.NextDouble() is var luck && luck < 0.16 ? 0.25 : 0.62 + luck * 0.33;
            uint Part(int shift) => (uint)((colour >> shift & 255) * alpha) << shift;
            pixels[i] = (uint)(alpha * 255) << 24 | Part(16) | Part(8) | Part(0);
        }
        surface.MarkDirty();
        return Grains[colour] = Brushes.Repeating(surface, GrainPerPoint);
    }
}
