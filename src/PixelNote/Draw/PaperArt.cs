using PixelNote.Notes;

namespace PixelNote.Draw;

/// <summary>Draws the empty page: its colour and the lines, dots or fibres on it.</summary>
static class PaperArt
{
    const double Hair = 0.55,
        Margin = 72,
        DotSize = 0.75,
        SummaryShare = 0.17;

    /// <summary>How many rows of a pattern go on above an infinite page, where the view shows some more paper.</summary>
    const int Above = 60;

    /// <summary>Where the lines that go down begin.</summary>
    static double Top(Paper paper, Area seen) => paper.Endless ? Math.Min(0, seen.Y0) : 0;

    /// <param name="cut">Whether the uneven edges and the holes of real paper are cut out. In a PDF the paper is whole.</param>
    public static void Draw(Cairo.Context on, Paper paper, bool cut = true)
    {
        const double Beyond = 200;
        var seen = on.Clipped();
        if (paper.Endless)
        {
            // NOTE: an infinite page has no edge, so its lines go on as far as it is being looked at.
            cut = false;
            paper = paper with { Width = Math.Max(paper.Width, seen.X1 + Beyond), Height = Math.Max(paper.Height, seen.Y1 + Beyond) };
        }
        var rule = Tone.Mix(paper.Colour, paper.IsDark ? 0xffffffu : 0x3b5b8cu, paper.IsDark ? 0.17 : 0.26);
        on.Save();
        if (paper.Kind == PaperKind.Real && cut)
        {
            RealPaper.Cut(on, paper);
            on.Clip();
        }
        on.Colour(paper.Colour);
        on.Paint();
        on.Colour(rule);
        on.LineWidth = Hair;
        switch (paper.Kind)
        {
            case PaperKind.Lines:
                Lines(on, paper, seen, paper.Height);
                break;
            case PaperKind.Grid:
                Grid(on, paper, seen);
                break;
            case PaperKind.Dots:
                Dots(on, paper, seen);
                break;
            case PaperKind.Cornell:
                Cornell(on, paper, seen);
                break;
            case PaperKind.Music:
                Music(on, paper, seen);
                break;
            case PaperKind.Real:
                RealPaper.Draw(on, paper, seen, cut);
                break;
        }
        on.Restore();
    }

    /// <summary>The places where lines go, a distance apart, that lie in the part being drawn.</summary>
    static IEnumerable<double> Steps(double first, double last, double by, double from, double to)
    {
        for (var at = first + Math.Max(0, Math.Floor((from - first) / by)) * by; at < last - 1 && at <= to + 1; at += by)
            yield return at;
    }

    public static void Lines(Cairo.Context on, Paper paper, Area seen, double last, double from = 0)
    {
        foreach (var y in Steps(paper.FirstRule ?? 0, last, paper.Spacing, seen.Y0, seen.Y1))
        {
            on.MoveTo(from, y);
            on.LineTo(paper.Width, y);
        }
        on.Stroke();
    }

    /// <summary>Where the pattern begins, so that what is left over is the same on both sides. An infinite page has only one side.</summary>
    static double Start(Paper paper, double length, double by) =>
        paper.Endless ? by - Above * by
        : length % by / 2 is var rest && rest < by * 0.25 ? rest + by / 2
        : rest;

    static void Grid(Cairo.Context on, Paper paper, Area seen)
    {
        var by = paper.Spacing * 0.7;
        foreach (var y in Steps(Start(paper, paper.Height, by), paper.Height, by, seen.Y0, seen.Y1))
        {
            on.MoveTo(0, y);
            on.LineTo(paper.Width, y);
        }
        foreach (var x in Steps(Start(paper, paper.Width, by), paper.Width, by, seen.X0, seen.X1))
        {
            on.MoveTo(x, Top(paper, seen));
            on.LineTo(x, paper.Height);
        }
        on.Stroke();
    }

    static void Dots(Cairo.Context on, Paper paper, Area seen)
    {
        var by = paper.Spacing * 0.7;
        on.Colour(Tone.Mix(paper.Colour, paper.IsDark ? 0xffffffu : 0x3b5b8cu, paper.IsDark ? 0.34 : 0.5));
        foreach (var y in Steps(Start(paper, paper.Height, by), paper.Height, by, seen.Y0, seen.Y1))
        foreach (var x in Steps(Start(paper, paper.Width, by), paper.Width, by, seen.X0, seen.X1))
        {
            on.NewSubPath();
            on.Arc(x, y, DotSize, 0, Math.Tau);
        }
        on.Fill();
    }

    /// <summary>Notes on the right, questions on the left and a summary below.</summary>
    static void Cornell(Cairo.Context on, Paper paper, Area seen)
    {
        var (cue, bottom) = (paper.UsualWidth * Paper.CueShare, paper.Endless ? paper.Height : paper.Height * (1 - SummaryShare));
        var head = paper.FirstRule!.Value - paper.Spacing;
        Lines(on, paper, seen, bottom - paper.Spacing / 2, cue);
        on.LineWidth = Hair * 2.4;
        on.Colour(Tone.Mix(paper.Colour, 0xb4532f, 0.55));
        on.MoveTo(0, head);
        on.LineTo(paper.Width, head);
        on.MoveTo(cue, head);
        on.LineTo(cue, bottom);
        on.MoveTo(0, bottom);
        on.LineTo(paper.Width, bottom);
        on.Stroke();
    }

    static void Music(Cairo.Context on, Paper paper, Area seen)
    {
        const int Lines = 5;
        const double Side = 36;
        var (gap, staff) = (paper.Spacing * 0.3, paper.Spacing * 3);
        on.Colour(Tone.Mix(paper.Colour, paper.IsDark ? 0xffffffu : 0x2b2b31u, paper.IsDark ? 0.35 : 0.5));
        foreach (var top in Steps(Margin, paper.Height - staff, staff, seen.Y0 - staff, seen.Y1))
        {
            for (var line = 0; line < Lines; line++)
            {
                on.MoveTo(Side, top + line * gap);
                on.LineTo(paper.Width - Side, top + line * gap);
            }
            on.MoveTo(Side, top);
            on.LineTo(Side, top + (Lines - 1) * gap);
            on.MoveTo(paper.Width - Side, top);
            on.LineTo(paper.Width - Side, top + (Lines - 1) * gap);
        }
        on.Stroke();
    }
}

/// <summary>A leaf out of a real notebook.</summary>
static class RealPaper
{
    const int TileSize = 512,
        Fibres = 420,
        Specks = 240;
    const double PixelsPerPoint = 1.6,
        Rough = 1.5,
        EdgeStep = 5,
        HoleSize = 8.5,
        HoleX = 26,
        MarginX = 74,
        HoleEvery = 260;

    static readonly Dictionary<bool, Cairo.SurfacePattern> Tiles = [];
    static readonly Dictionary<(double, double), (double X, double Y)[]> Edges = [];

    /// <summary>The outline of the sheet: edges that are not quite straight, and the punched holes.</summary>
    public static void Cut(Cairo.Context on, Paper paper)
    {
        on.NewPath();
        foreach (var (x, y) in Edge(paper))
            on.LineTo(x, y);
        on.ClosePath();
        foreach (var y in Holes(paper))
        {
            on.NewSubPath();
            // NOTE: drawn the other way round than the edge, so the hole is left out of the sheet.
            on.ArcNegative(HoleX, y, HoleSize, Math.Tau, 0);
        }
    }

    static IEnumerable<double> Holes(Paper paper)
    {
        var count = Math.Max(2, (int)Math.Round(paper.Height / HoleEvery));
        return Enumerable.Range(0, count).Select(n => paper.Height * (n + 0.5) / count);
    }

    static (double X, double Y)[] Edge(Paper paper)
    {
        var (w, h) = (paper.Width, paper.Height);
        if (Edges.TryGetValue((w, h), out var known))
            return known;
        var dice = new Random(41);
        var edge = new List<(double, double)>();
        var stray = 0.0;
        double Next() => stray = Math.Clamp(stray * 0.75 + (dice.NextDouble() - 0.5) * Rough, 0 - Rough / 2, Rough / 2);
        for (var x = 0.0; x < w; x += EdgeStep)
            edge.Add((Math.Max(Rough, x), Rough / 2 + Next()));
        for (var y = 0.0; y < h; y += EdgeStep)
            edge.Add((w - Rough / 2 + Next(), Math.Max(Rough, y)));
        for (var x = w; x > 0; x -= EdgeStep)
            edge.Add((Math.Min(w - Rough, x), h - Rough / 2 + Next()));
        for (var y = h; y > 0; y -= EdgeStep)
            edge.Add((Rough / 2 + Next(), Math.Min(h - Rough, y)));
        return Edges[(w, h)] = [.. edge];
    }

    public static void Draw(Cairo.Context on, Paper paper, Area seen, bool cut)
    {
        on.SetSource(Fibre(paper.IsDark));
        on.Paint();
        on.Colour(Tone.Mix(paper.Colour, paper.IsDark ? 0x9db8e8u : 0x5b86c4u, paper.IsDark ? 0.3 : 0.42));
        on.LineWidth = 0.7;
        PaperArt.Lines(on, paper, seen, paper.Height);
        on.Colour(Tone.Mix(paper.Colour, 0xd0555f, 0.6));
        on.LineWidth = 0.9;
        on.MoveTo(MarginX, paper.Endless ? Math.Min(0, seen.Y0) : 0);
        on.LineTo(MarginX, paper.Height);
        on.Stroke();
        if (!cut)
            return;
        // NOTE: the edge is a little darker, as paper is where hands and air have been at it.
        foreach (var (width, alpha) in new[] { (9.0, 0.025), (4.5, 0.04), (1.4, 0.10) })
        {
            Cut(on, paper);
            on.LineWidth = width;
            on.Colour(0x6b4a26, alpha);
            on.Stroke();
        }
    }

    /// <summary>A piece of paper that repeats: clouds, short fibres and a few specks. Its edges fit each other.</summary>
    static Cairo.SurfacePattern Fibre(bool dark)
    {
        if (Tiles.TryGetValue(dark, out var known))
            return known;
        var tile = Brushes.Surface(TileSize, TileSize);
        var dice = new Random(5);
        using (var on = new Cairo.Context(tile))
        {
            on.LineCap = Cairo.LineCap.Round;
            for (var i = 0; i < Fibres; i++)
            {
                var (x, y, way, length) = (
                    dice.NextDouble() * TileSize,
                    dice.NextDouble() * TileSize,
                    dice.NextDouble() * Math.Tau,
                    6 + dice.NextDouble() * 22
                );
                var (dx, dy, bend) = (Math.Cos(way) * length, Math.Sin(way) * length, (dice.NextDouble() - 0.5) * 12);
                on.LineWidth = 0.6 + dice.NextDouble() * 1.1;
                var light = dice.NextDouble() < 0.5;
                on.Colour(light ? 0xffffffu : 0x6b4a26u, (light ? 0.34 : 0.095) * (dark ? 0.22 : 1));
                foreach (var ox in new[] { 0, TileSize, -TileSize })
                foreach (var oy in new[] { 0, TileSize, -TileSize })
                {
                    on.MoveTo(x + ox, y + oy);
                    on.CurveTo(
                        x + ox + dx / 3 + bend,
                        y + oy + dy / 3 - bend,
                        x + ox + dx * 2 / 3 + bend,
                        y + oy + dy * 2 / 3 - bend,
                        x + ox + dx,
                        y + oy + dy
                    );
                    on.Stroke();
                }
            }
            for (var i = 0; i < Specks; i++)
            {
                on.Colour(0x6b4a26, 0.05 + dice.NextDouble() * 0.10);
                on.Arc(4 + dice.NextDouble() * (TileSize - 8), 4 + dice.NextDouble() * (TileSize - 8), 0.4 + dice.NextDouble() * 0.7, 0, Math.Tau);
                on.Fill();
            }
        }
        Roughen(tile, dice, dark);
        return Tiles[dark] = Brushes.Repeating(tile, PixelsPerPoint);
    }

    /// <summary>Lays a fine unevenness over the tile, so that no part of it is quite flat.</summary>
    static void Roughen(Cairo.ImageSurface tile, Random dice, bool dark)
    {
        const double Most = 0.05;
        tile.Flush();
        var pixels = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(tile.GetData());
        for (var i = 0; i < pixels.Length; i++)
        {
            var alpha = dice.NextDouble() * Most * (dark ? 0.8 : 1);
            var under = 1 - alpha;
            var before = pixels[i];
            uint Lay(int shift, double part) => (uint)Math.Min(255, (before >> shift & 255) * under + part * alpha) << shift;
            pixels[i] = Lay(24, 255) | Lay(16, 0x5a) | Lay(8, 0x3c) | Lay(0, 0x1c);
        }
        tile.MarkDirty();
    }
}
