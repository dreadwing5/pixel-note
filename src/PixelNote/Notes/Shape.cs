namespace PixelNote.Notes;

public enum ShapeKind
{
    Line,
    Arrow,
    Square,
    Round,
    Triangle,
}

/// <summary>Straight lines and round things as ink, and finding out which of them a drawing by hand was meant to be.</summary>
public static class Shape
{
    const float Even = 0.5f;

    /// <summary>The lines of a shape that is drawn from one corner to the other.</summary>
    public static (double X, double Y)[][] Draw(ShapeKind kind, double ax, double ay, double bx, double by) =>
        kind switch
        {
            ShapeKind.Line =>
            [
                [(ax, ay), (bx, by)],
            ],
            ShapeKind.Arrow => Arrow(ax, ay, bx, by),
            ShapeKind.Square =>
            [
                [(ax, ay), (bx, ay), (bx, by), (ax, by), (ax, ay)],
            ],
            ShapeKind.Triangle =>
            [
                [((ax + bx) / 2, ay), (bx, by), (ax, by), ((ax + bx) / 2, ay)],
            ],
            _ => [Ellipse((ax + bx) / 2, (ay + by) / 2, Math.Abs(bx - ax) / 2, Math.Abs(by - ay) / 2)],
        };

    static (double, double)[][] Arrow(double ax, double ay, double bx, double by)
    {
        const double Open = 0.5,
            LongestHead = 18,
            HeadShare = 0.3;
        var way = Math.Atan2(by - ay, bx - ax);
        var head = Math.Min(LongestHead, Math.Sqrt(Math.Pow(bx - ax, 2) + Math.Pow(by - ay, 2)) * HeadShare);
        (double, double) Barb(double turn) => (bx - Math.Cos(way + turn) * head, by - Math.Sin(way + turn) * head);
        return
        [
            [(ax, ay), (bx, by)],
            [Barb(Open), (bx, by), Barb(-Open)],
        ];
    }

    static (double, double)[] Ellipse(double x, double y, double wide, double tall)
    {
        const int Steps = 48;
        return [.. Enumerable.Range(0, Steps + 1).Select(n => (x + Math.Cos(n * Math.Tau / Steps) * wide, y + Math.Sin(n * Math.Tau / Steps) * tall))];
    }

    /// <summary>Holds a line to steps of 15 degrees, and a shape to equal sides.</summary>
    public static (double X, double Y) Straighten(ShapeKind kind, double ax, double ay, double bx, double by)
    {
        const double Step = Math.PI / 12;
        var (dx, dy) = (bx - ax, by - ay);
        if (kind is ShapeKind.Line or ShapeKind.Arrow)
        {
            var (way, length) = (Math.Round(Math.Atan2(dy, dx) / Step) * Step, Math.Sqrt(dx * dx + dy * dy));
            return (ax + Math.Cos(way) * length, ay + Math.Sin(way) * length);
        }
        var side = Math.Max(Math.Abs(dx), Math.Abs(dy));
        return (ax + Math.CopySign(side, dx), ay + Math.CopySign(side, dy));
    }

    public static Stroke[] Ink(IEnumerable<(double X, double Y)[]> lines, PenKind pen, uint colour, double width) =>
        [.. lines.Select(line => new Stroke(pen, colour, width, [.. line.Select((p, n) => new Dot((float)p.X, (float)p.Y, Even, n))]))];

    /// <summary>The clean shape that a stroke by hand comes close to, or null if it is not close to any.</summary>
    public static (double X, double Y)[]? Guess(IReadOnlyList<Dot> dots)
    {
        const double Smallest = 16,
            StraightEnough = 0.06,
            ClosedEnough = 0.22,
            RoundEnough = 0.13,
            CornerEnough = 0.075;
        if (dots.Count < 4)
            return null;
        var points = dots.Select(d => (X: (double)d.X, Y: (double)d.Y)).ToArray();
        var length = points.Zip(points.Skip(1), Far).Sum();
        if (length < Smallest)
            return null;
        var (first, last) = (points[0], points[^1]);
        var across = Far(first, last);
        if (across > length * 0.8 && points.Max(p => FromLine(p, first, last)) < across * StraightEnough)
            return [first, last];
        if (across > length * ClosedEnough)
            return null;
        var (x0, y0, x1, y1) = (points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X), points.Max(p => p.Y));
        var (wide, tall) = ((x1 - x0) / 2, (y1 - y0) / 2);
        if (wide < Smallest / 4 || tall < Smallest / 4)
            return null;
        var middle = (X: (x0 + x1) / 2, Y: (y0 + y1) / 2);
        var size = Math.Sqrt(wide * wide + tall * tall);
        var corners = Corners([.. points, first], size * 0.24);
        // NOTE: a circle also has "corners" when it is cut into straight parts, so whichever fits better wins.
        var round = points.Average(p => Math.Abs(Math.Sqrt(Math.Pow((p.X - middle.X) / wide, 2) + Math.Pow((p.Y - middle.Y) / tall, 2)) - 1));
        var edged = corners.Length is 3 or 4
            ? points.Average(p => corners.Select((c, n) => FromLine(p, c, corners[(n + 1) % corners.Length])).Min()) / size
            : 1;
        if (round < RoundEnough && round * 0.7 < edged)
        {
            var circle = Math.Abs(wide - tall) < Math.Max(wide, tall) * 0.15;
            var even = (wide + tall) / 2;
            return Ellipse(middle.X, middle.Y, circle ? even : wide, circle ? even : tall);
        }
        if (edged > CornerEnough)
            return null;
        if (corners.Length == 4 && IsUpright(corners))
            return [(x0, y0), (x1, y0), (x1, y1), (x0, y1), (x0, y0)];
        return [.. corners, corners[0]];
    }

    static double Far((double X, double Y) a, (double X, double Y) b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));

    static double FromLine((double X, double Y) p, (double X, double Y) a, (double X, double Y) b)
    {
        var (dx, dy) = (b.X - a.X, b.Y - a.Y);
        var length = dx * dx + dy * dy;
        var along = length == 0 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / length, 0, 1);
        return Far(p, (a.X + along * dx, a.Y + along * dy));
    }

    /// <summary>The corners of a closed line: its two points furthest apart, and between them every point that strays too far from the straight way.</summary>
    static (double X, double Y)[] Corners((double X, double Y)[] points, double most)
    {
        var start = 0;
        var middle = (X: points.Average(p => p.X), Y: points.Average(p => p.Y));
        for (var i = 1; i < points.Length; i++)
            if (Far(points[i], middle) > Far(points[start], middle))
                start = i;
        (double X, double Y)[] around = [.. points[start..], .. points[..start], points[start]];
        var opposite = 0;
        for (var i = 1; i < around.Length; i++)
            if (Far(around[i], around[0]) > Far(around[opposite], around[0]))
                opposite = i;
        var corners = new List<(double, double)> { around[0] };
        Split(0, opposite);
        corners.Add(around[opposite]);
        Split(opposite, around.Length - 1);
        return [.. corners];

        void Split(int from, int to)
        {
            var far = from;
            for (var i = from + 1; i < to; i++)
                if (FromLine(around[i], around[from], around[to]) > FromLine(around[far], around[from], around[to]))
                    far = i;
            if (far == from || FromLine(around[far], around[from], around[to]) < most)
                return;
            Split(from, far);
            corners.Add(around[far]);
            Split(far, to);
        }
    }

    static bool IsUpright((double X, double Y)[] corners)
    {
        const double Lean = 0.2;
        return corners
            .Select((c, n) => (From: c, To: corners[(n + 1) % corners.Length]))
            .All(side =>
            {
                var way = Math.Abs(Math.Atan2(side.To.Y - side.From.Y, side.To.X - side.From.X)) % (Math.PI / 2);
                return way < Lean || way > Math.PI / 2 - Lean;
            });
    }
}
