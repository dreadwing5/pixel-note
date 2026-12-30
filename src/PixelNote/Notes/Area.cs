namespace PixelNote.Notes;

/// <summary>A rectangle on a page, in points from its top left corner.</summary>
public readonly record struct Area(double X0, double Y0, double X1, double Y1)
{
    public double Width => X1 - X0;
    public double Height => Y1 - Y0;
    public (double X, double Y) Middle => ((X0 + X1) / 2, (Y0 + Y1) / 2);

    /// <summary>The area between two corners, given in any order.</summary>
    public static Area Of(double ax, double ay, double bx, double by) => new(Math.Min(ax, bx), Math.Min(ay, by), Math.Max(ax, bx), Math.Max(ay, by));

    public Area Grow(double by) => new(X0 - by, Y0 - by, X1 + by, Y1 + by);

    public Area Moved(double dx, double dy) => new(X0 + dx, Y0 + dy, X1 + dx, Y1 + dy);

    /// <summary>The area made larger or smaller by a factor, seen from one point that stays where it is.</summary>
    public Area Scaled(double by, double fromX, double fromY) =>
        new(fromX + (X0 - fromX) * by, fromY + (Y0 - fromY) * by, fromX + (X1 - fromX) * by, fromY + (Y1 - fromY) * by);

    public bool Holds(double x, double y, double reach = 0) => x >= X0 - reach && x <= X1 + reach && y >= Y0 - reach && y <= Y1 + reach;

    public bool Meets(Area other) => X0 < other.X1 && other.X0 < X1 && Y0 < other.Y1 && other.Y0 < Y1;

    public Area With(Area other) => new(Math.Min(X0, other.X0), Math.Min(Y0, other.Y0), Math.Max(X1, other.X1), Math.Max(Y1, other.Y1));

    public static Area? Around(IEnumerable<Area> all) => all.Aggregate((Area?)null, (sum, next) => sum?.With(next) ?? next);
}
