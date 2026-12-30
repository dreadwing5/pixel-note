using PixelNote.Draw;
using PixelNote.Notes;

namespace PixelNote.Ui;

/// <summary>A sheet of paper that is crumpled into a ball and tossed away, as in the Focus app of Sachin's Corner. No two sheets have the same creases.</summary>
sealed class Crumple
{
    public const double TotalMs = 800;
    const double FoldMs = 520,
        LeaveMs = 320,
        WordsMs = 170,
        FadeMs = 700,
        SmallestBall = 29,
        LargestBall = 64,
        BallShare = 0.075,
        ThrowBalls = 9,
        RiseBalls = 3.6,
        DropBalls = 1.7,
        Turn = 320 * Math.PI / 180;

    /// <summary>The share of the crumpling that a single corner takes. The outer ones go first.</summary>
    const double CornerShare = 0.62;
    static readonly (double X, double Y, double Z) Light = (-0.42, -0.56, 0.71);

    /// <summary>A corner of a facet: where it lies on the flat sheet and in the ball, how it strays between them, and when it starts.</summary>
    readonly record struct Corner(
        (double X, double Y, double Z) Flat,
        (double X, double Y, double Z) Balled,
        (double X, double Y, double Z) Stray,
        double Start
    );

    readonly Corner[] corners;
    readonly List<(int A, int B, int C)> facets = [];
    readonly Random dice = new();
    readonly double width,
        height,
        ball,
        room;
    readonly (double X, double Y) middle,
        drift;
    readonly uint front,
        back;
    readonly Cairo.ImageSurface words;

    /// <param name="sheet">Where the page lies in the view.</param>
    /// <param name="seen">The part of it that can be seen. The ball ends up in its middle.</param>
    /// <param name="words">The page as it looked, which fades while the paper creases.</param>
    public Crumple(Area sheet, Area seen, double room, uint paper, Cairo.ImageSurface words)
    {
        (width, height, middle, this.room, front, this.words) = (sheet.Width, sheet.Height, sheet.Middle, room, paper, words);
        drift = (seen.Middle.X - middle.X, seen.Middle.Y - middle.Y);
        back = Tone.Mix(paper, 0x8a6a48, 0.38);
        ball = Math.Clamp(width * BallShare, SmallestBall, LargestBall);
        var by = ball / SmallestBall;
        var (columns, rows) = (Math.Max(6, (int)(width / (58 * by))), Math.Max(4, (int)(height / (46 * by))));
        double Stray(double most) => (dice.NextDouble() * 2 - 1) * most;
        double Shift(int index, int count) => (index % count != 0 ? index + Stray(0.36) : index) / count * 2 - 1;
        corners = new Corner[(columns + 1) * (rows + 1)];
        for (var row = 0; row <= rows; row++)
        for (var column = 0; column <= columns; column++)
        {
            var (u, v) = (Shift(column, columns), Shift(row, rows));
            var far = Math.Max(Math.Abs(u), Math.Abs(v));
            corners[row * (columns + 1) + column] = new(
                (u * width / 2, v * height / 2, 0),
                Balled(u, v, Stray),
                (Stray(16 * by), Stray(16 * by), Stray(34 * by) + far * 26 * by),
                (1 - CornerShare) * ((1 - far) * 0.7 + dice.NextDouble() * 0.3)
            );
            if (row == rows || column == columns)
                continue;
            var a = row * (columns + 1) + column;
            var (b, c, d) = (a + 1, a + columns + 2, a + columns + 1);
            facets.AddRange(dice.NextDouble() < 0.5 ? [(a, b, d), (b, c, d)] : [(a, b, c), (a, c, d)]);
        }
    }

    /// <summary>Where a corner lies in the ball: the middle of the sheet at the back, and its edges folded over to the front.</summary>
    (double, double, double) Balled(double u, double v, Func<double, double> stray)
    {
        var (around, over) = (Math.Atan2(v, u), Math.Max(Math.Abs(u), Math.Abs(v)) * Math.PI * 0.8 + stray(0.3));
        var reach = ball * (0.74 + dice.NextDouble() * 0.26);
        return (Math.Cos(around) * Math.Sin(over) * reach + stray(3), Math.Sin(around) * Math.Sin(over) * reach + stray(3), -Math.Cos(over) * reach);
    }

    static double Smooth(double share) => share * share * (3 - 2 * share);

    (double X, double Y, double Z)[] Folded(double share)
    {
        var points = new (double, double, double)[corners.Length];
        for (var i = 0; i < corners.Length; i++)
        {
            var (flat, balled, stray, start) = corners[i];
            var own = Math.Clamp((share - start) / CornerShare, 0, 1);
            var (along, midway) = (Smooth(own), Math.Sin(Math.PI * own));
            double Mix(double from, double to, double off) => from + (to - from) * along + off * midway;
            points[i] = (Mix(flat.X, balled.X, stray.X), Mix(flat.Y, balled.Y, stray.Y), Mix(flat.Z, balled.Z, stray.Z));
        }
        return points;
    }

    /// <summary>Draws the paper as it is some milliseconds after it was grabbed.</summary>
    public void Draw(Cairo.Context on, double elapsed)
    {
        var share = Math.Min(1, elapsed / FoldMs);
        var flown = Math.Pow(Math.Max(0, (elapsed - LeaveMs) / (TotalMs - LeaveMs)), 1.35);
        var up = 4 * RiseBalls * ball * flown * (1 - flown) - DropBalls * ball * flown * flown;
        var alpha = 1 - Math.Clamp((elapsed - FadeMs) / (TotalMs - FadeMs), 0, 1);
        var along = Smooth(share);
        on.Save();
        on.Translate(middle.X + drift.X * along + flown * Math.Min(ThrowBalls * ball, room), middle.Y + drift.Y * along - up);
        on.Rotate(flown * Turn);
        on.Scale(1 - flown * 0.3, 1 - flown * 0.3);
        Facets(on, Folded(share), alpha);
        if (elapsed < WordsMs)
        {
            on.Scale(width / words.Width, height / words.Height);
            on.SetSourceSurface(words, -words.Width / 2.0, -words.Height / 2.0);
            on.PaintWithAlpha(1 - elapsed / WordsMs);
        }
        on.Restore();
    }

    /// <summary>Draws the facets from the back to the front, each in one flat tone by how it faces the light.</summary>
    void Facets(Cairo.Context on, (double X, double Y, double Z)[] points, double alpha)
    {
        foreach (var (a, b, c) in facets.OrderBy(f => points[f.A].Z + points[f.B].Z + points[f.C].Z))
        {
            var (p, q, r) = (points[a], points[b], points[c]);
            var (ax, ay, az) = (q.X - p.X, q.Y - p.Y, q.Z - p.Z);
            var (bx, by, bz) = (r.X - p.X, r.Y - p.Y, r.Z - p.Z);
            var (x, y, z) = (ay * bz - az * by, az * bx - ax * bz, ax * by - ay * bx);
            var length = Math.Sqrt(x * x + y * y + z * z);
            var lit = (x * Light.X + y * Light.Y + z * Light.Z) * Math.Sign(z) / (length == 0 ? 1 : length);
            var dark = Math.Max(0, Light.Z - lit);
            // NOTE: the light falls off through the paper's own warm fibre first, as ink alone would turn it grey.
            var paper = Tone.Mix(front, back, z < 0 ? 1 : Math.Min(0.85, dark * 1.5));
            on.Colour(Tone.Mix(paper, 0x242329, Math.Min(0.42, dark * 0.32)), alpha);
            var (mx, my) = ((p.X + q.X + r.X) / 3, (p.Y + q.Y + r.Y) / 3);
            foreach (var corner in (ReadOnlySpan<(double X, double Y, double Z)>)[p, q, r])
            {
                // NOTE: a little further out than it is, or what lies below would show through the seams.
                var far = Math.Max(1, Math.Sqrt(Math.Pow(corner.X - mx, 2) + Math.Pow(corner.Y - my, 2)));
                on.LineTo(mx + (corner.X - mx) * (1 + 1 / far), my + (corner.Y - my) * (1 + 1 / far));
            }
            on.Fill();
        }
    }
}
