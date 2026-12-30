using PixelNote.Notes;

namespace PixelNote.Draw;

/// <summary>Short ways to say things to Cairo.</summary>
static class Brushes
{
    public static void Colour(this Cairo.Context on, uint colour, double alpha = 1) =>
        on.SetSourceRgba((colour >> 16 & 255) / 255.0, (colour >> 8 & 255) / 255.0, (colour & 255) / 255.0, alpha);

    public static void Box(this Cairo.Context on, Area a) => on.Rectangle(a.X0, a.Y0, a.Width, a.Height);

    /// <summary>The part of the page that is being drawn, so that the rest can be left out.</summary>
    public static Area Clipped(this Cairo.Context on)
    {
        on.ClipExtents(out var x0, out var y0, out var x1, out var y1);
        return new(x0, y0, x1, y1);
    }

    public static Cairo.ImageSurface Surface(int width, int height) => new(Cairo.Format.Argb32, Math.Max(1, width), Math.Max(1, height));

    /// <summary>A picture that repeats without end, in the units of the page.</summary>
    public static Cairo.SurfacePattern Repeating(Cairo.Surface of, double pixelsPerPoint)
    {
        var pattern = new Cairo.SurfacePattern(of) { Extend = Cairo.Extend.Repeat, Filter = Cairo.Filter.Good };
        var matrix = new Cairo.Matrix();
        matrix.InitScale(pixelsPerPoint, pixelsPerPoint);
        pattern.SetMatrix(matrix);
        return pattern;
    }
}
