using System.Runtime.CompilerServices;
using PixelNote.Notes;

namespace PixelNote.Draw;

/// <summary>Draws all that is on a page, on the screen and into files alike.</summary>
static class PageArt
{
    /// <summary>What is left out of a page because it is drawn over it for now, such as something being moved.</summary>
    public sealed record Without(IReadOnlySet<string> Items, IReadOnlySet<Stroke> Ink, Page? Title = null)
    {
        public static readonly Without Nothing = new(new HashSet<string>(), new HashSet<Stroke>());
    }

    const double PageEdge = 14,
        NarrowestText = 60,
        NarrowestOnInfinite = 320;

    // NOTE: setting a text is slow, and a page is drawn in many small parts, so each text is set once for as long as it is the same.
    static readonly ConditionalWeakTable<Item, object> Known = [];

    /// <summary>How wide a text may get before it goes on in the next line. On an infinite page this does not change while the page grows.</summary>
    public static double MostWide(double x, Paper paper) => Math.Max(paper.Endless ? NarrowestOnInfinite : NarrowestText, paper.UsualWidth - PageEdge - x);

    public static Setting Set(TextItem item, Paper paper) =>
        Keep(item, paper, () =>
            new Setting(
                item.Text,
                item.HasWidth ? item.Place.Width : MostWide(item.Place.X0, paper),
                item.HasWidth,
                paper.Colour,
                paper.FirstRule is null ? 0 : paper.Spacing
            )
        );

    public static Grid Set(TableItem item, Paper paper) => Keep(item, paper, () => new Grid(item, paper.Colour));

    static T Keep<T>(Item item, Paper paper, Func<T> make)
        where T : class
    {
        if (Known.TryGetValue(item, out var kept) && kept is Tuple<Paper, T> tuple && tuple.Item1 == paper)
            return tuple.Item2;
        var made = make();
        Known.AddOrUpdate(item, Tuple.Create(paper, made));
        return made;
    }

    /// <summary>The item with its place as large as what is in it. On ruled paper text goes to the nearest line, so that it stands on it.</summary>
    public static Item Fit(Item item, Paper paper)
    {
        if (item is TextItem && paper.FirstRule is { } rule)
        {
            var from = rule - paper.Spacing;
            var line = Math.Max(Math.Round((item.Place.Y0 - from) / paper.Spacing), -Math.Floor(from / paper.Spacing));
            item = item.Moved(0, from + line * paper.Spacing - item.Place.Y0);
        }
        var (width, height) = item switch
        {
            TextItem text when Set(text, paper) is var set => (set.Width, set.Height),
            TableItem table when Set(table, paper) is var grid => (grid.Width, grid.Height),
            _ => (item.Place.Width, item.Place.Height),
        };
        return item with { Place = new(item.Place.X0, item.Place.Y0, item.Place.X0 + width, item.Place.Y0 + height) };
    }

    public static void Draw(Cairo.Context on, Page page, Leaf leaf, Without without, bool cut = true)
    {
        var seen = on.Clipped();
        PaperArt.Draw(on, leaf.Paper, cut);
        if (page.Problem is null && Heading.Place(leaf.Paper).Grow(2).Meets(seen))
            HeadingArt.Draw(on, leaf, without.Title == page);
        foreach (var item in leaf.Items)
            if (!without.Items.Contains(item.Id) && item.Place.Grow(2).Meets(seen))
                Draw(on, page, item, leaf.Paper);
        // NOTE: the marker lies over words and pictures but under the pen, whichever was there first.
        foreach (var stroke in leaf.Ink)
            if (stroke.Kind == PenKind.Marker && stroke.Bounds.Meets(seen) && !without.Ink.Contains(stroke))
                InkArt.Draw(on, stroke, leaf.Paper.Colour);
        foreach (var stroke in leaf.Ink)
            if (stroke.Kind != PenKind.Marker && stroke.Bounds.Meets(seen) && !without.Ink.Contains(stroke))
                InkArt.Draw(on, stroke, leaf.Paper.Colour);
    }

    public static void Draw(Cairo.Context on, Page page, Item item, Paper paper)
    {
        on.Save();
        on.Translate(item.Place.X0, item.Place.Y0);
        switch (item)
        {
            case TextItem text:
                Set(text, paper).Draw(on);
                break;
            case TableItem table:
                Set(table, paper).Draw(on);
                break;
            case PictureItem picture:
                Pictures.Draw(on, page.FileOf(picture), picture.Place.Width, picture.Place.Height);
                break;
        }
        on.Restore();
    }

    /// <summary>A small picture of a page, or of the top of a long one.</summary>
    public static Cairo.ImageSurface Small(Page page, double width, double scale, double tallest = double.MaxValue)
    {
        var by = width * scale / page.Leaf.Paper.Width;
        var surface = Brushes.Surface((int)Math.Round(width * scale), (int)Math.Round(Math.Min(tallest * scale, page.Leaf.Paper.Height * by)));
        using var on = new Cairo.Context(surface);
        on.Scale(by, by);
        Draw(on, page, page.Leaf, Without.Nothing);
        return surface;
    }
}

/// <summary>Pictures read from files, kept while they are being used.</summary>
static class Pictures
{
    const int MostKept = 24,
        LargestSide = 2400;

    static readonly string[] Endings = [".png", ".jpg", ".jpeg", ".webp", ".gif", ".bmp", ".svg", ".tif", ".tiff", ".avif", ".heic"];
    static readonly Dictionary<string, Cairo.ImageSurface?> Kept = [];

    /// <summary>Whether a file is called as pictures are.</summary>
    public static bool IsNamed(string file) => Endings.Contains(Path.GetExtension(file).ToLowerInvariant());

    public static void Draw(Cairo.Context on, string file, double width, double height)
    {
        if (Read(file) is not { } picture)
        {
            on.Colour(0x8a8a90, 0.25);
            on.Rectangle(0, 0, width, height);
            on.Fill();
            return;
        }
        on.Scale(width / picture.Width, height / picture.Height);
        using var pattern = new Cairo.SurfacePattern(picture) { Filter = Cairo.Filter.Good };
        on.SetSource(pattern);
        on.Rectangle(0, 0, picture.Width, picture.Height);
        on.Fill();
    }

    static Cairo.ImageSurface? Read(string file)
    {
        if (Kept.TryGetValue(file, out var known))
            return known;
        if (Kept.Count >= MostKept)
            Kept.Remove(Kept.Keys.First());
        try
        {
            return Kept[file] = Load(file);
        }
        catch (Exception e) when (e is GLib.GException or IOException)
        {
            return Kept[file] = null;
        }
    }

    /// <summary>Reads any picture this PC knows, the right way up, as a camera may have written it on its side.</summary>
    static Cairo.ImageSurface? Load(string file)
    {
        if (!File.Exists(file))
            return null;
        using var raw =
            GdkPixbuf.Pixbuf.NewFromFileAtScale(file, LargestSide, LargestSide, true) is { } large && IsLarger(file, large)
                ? large
                : GdkPixbuf.Pixbuf.NewFromFile(file);
        if (raw?.ApplyEmbeddedOrientation() is not { } upright)
            return null;
        using var texture = Gdk.Texture.NewForPixbuf(upright);
        var surface = Brushes.Surface(texture.GetWidth(), texture.GetHeight());
        surface.Flush();
        Native.gdk_texture_download(texture.Handle.DangerousGetHandle(), surface.GetData(), (nuint)surface.Stride);
        surface.MarkDirty();
        return surface;
    }

    static bool IsLarger(string file, GdkPixbuf.Pixbuf shrunk)
    {
        GdkPixbuf.Pixbuf.GetFileInfo(file, out var width, out var height);
        return width > shrunk.Width || height > shrunk.Height;
    }

    /// <summary>The size of a picture in a file, or null if it is none.</summary>
    public static (int Width, int Height)? SizeOf(string file) => Read(file) is { } picture ? (picture.Width, picture.Height) : null;
}
