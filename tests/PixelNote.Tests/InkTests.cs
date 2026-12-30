using PixelNote.Notes;

namespace PixelNote.Tests;

public sealed class InkTests
{
    [Fact]
    public void Rubbing_the_middle_leaves_two_ends()
    {
        var line = Desk.Line(0, 0, 100, 0);
        var left = line.Rubbed(50, 0, 5);
        Assert.Equal(2, left.Count);
        Assert.True(left[0].Bounds.X1 < 50 && left[1].Bounds.X0 > 50);
        Assert.InRange(left[0].Dots[^1].X, 40, 45);
    }

    [Fact]
    public void Rubbing_beside_a_line_leaves_the_same_line()
    {
        var line = Desk.Line(0, 0, 100, 0);
        Assert.Same(line, Assert.Single(line.Rubbed(50, 20, 5)));
    }

    [Fact]
    public void A_fast_stroke_is_cut_between_its_dots()
    {
        var line = Desk.Line(0, 0, 300, 0, dots: 2);
        Assert.Equal(2, line.Rubbed(150, 0, 5).Count);
    }

    [Fact]
    public void A_dot_can_be_rubbed_out() => Assert.Empty(new Stroke(PenKind.Ball, 0, 2, [new(5, 5, 1, 0)]).Rubbed(5, 5, 3));

    [Fact]
    public void A_loop_picks_what_is_mostly_inside()
    {
        (double, double)[] loop = [(0, 0), (100, 0), (100, 100), (0, 100)];
        Assert.True(Desk.Line(10, 10, 110, 10).IsInside(loop));
        Assert.False(Desk.Line(60, 10, 260, 10).IsInside(loop));
    }

    static Dot[] Along(Func<double, (double X, double Y)> way, int dots = 80)
    {
        var dice = new Random(3);
        return
        [
            .. Enumerable
                .Range(0, dots + 1)
                .Select(i => way((double)i / dots))
                .Select((p, i) => new Dot((float)(p.X + dice.NextDouble() * 2 - 1), (float)(p.Y + dice.NextDouble() * 2 - 1), 0.5f, i * 8)),
        ];
    }

    static (double, double) Corner((double X, double Y)[] corners, double share)
    {
        var at = share * (corners.Length - 1);
        var n = Math.Min((int)at, corners.Length - 2);
        var (a, b, part) = (corners[n], corners[n + 1], at - n);
        return (a.X + (b.X - a.X) * part, a.Y + (b.Y - a.Y) * part);
    }

    [Fact]
    public void A_shaky_circle_becomes_a_round_one()
    {
        var clean = Shape.Guess(Along(t => (100 + 50 * Math.Cos(t * 6.2), 100 + 50 * Math.Sin(t * 6.2))));
        Assert.NotNull(clean);
        Assert.All(clean, p => Assert.Equal(50, Math.Sqrt(Math.Pow(p.X - 100, 2) + Math.Pow(p.Y - 100, 2)), 4.0));
    }

    [Fact]
    public void A_shaky_line_becomes_straight() => Assert.Equal(2, Shape.Guess(Along(t => (10 + 200 * t, 50)))!.Length);

    [Fact]
    public void A_shaky_rectangle_gets_four_corners()
    {
        (double, double)[] corners = [(0, 0), (150, 0), (150, 90), (0, 90), (2, 2)];
        var clean = Shape.Guess(Along(t => Corner(corners, t)))!;
        Assert.Equal(5, clean.Length);
    }

    [Fact]
    public void Handwriting_is_left_alone() => Assert.Null(Shape.Guess(Along(t => (t * 120, 40 + 18 * Math.Sin(t * 30)))));
}
