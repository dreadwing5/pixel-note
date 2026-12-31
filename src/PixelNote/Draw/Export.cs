using PixelNote.Notes;

namespace PixelNote.Draw;

/// <summary>Pages as files for other programs.</summary>
static class Export
{
    const double PixelsPerPoint = 200 / 72.0;
    const int PicturesAtOnce = 6;

    /// <summary>So many pages are ready before anyone wonders.</summary>
    public const int Quick = 8;

    /// <summary>The part of an infinite page that goes on one sheet, and how much smaller it gets there.</summary>
    public readonly record struct Sheet(double From, double To, double Scale);

    /// <summary>Cuts an infinite page into sheets. What is wider than a sheet is made smaller, and a cut goes between lines where it can.</summary>
    public static List<Sheet> Sheets(Leaf leaf, double width, double height)
    {
        const double Edge = 24,
            FullEnough = 0.55;
        var (right, bottom) = leaf.Reach();
        var scale = Math.Min(1, width / (right + Edge));
        var high = height / scale;
        var things = leaf.Items.SelectMany(i => Whole(i, leaf.Paper)).Concat(leaf.Ink.Select(s => s.Bounds)).ToList();
        var sheets = new List<Sheet>();
        var from = 0.0;
        while (bottom + Edge > from + high)
        {
            var to = from + high;
            var least = from + high * FullEnough;
            while (things.Where(t => t.Y0 < to && t.Y1 > to).Select(t => (double?)t.Y0).Min() is { } above && to > least)
                to = above;
            if (to <= least)
                to = from + high;
            sheets.Add(new(from, to, scale));
            from = to;
        }
        sheets.Add(new(from, from + high, scale));
        return sheets;
    }

    /// <summary>The parts of something on a page that should not be cut through: the lines of a text and the rows of a table.</summary>
    static IEnumerable<Area> Whole(Item item, Paper paper)
    {
        switch (item)
        {
            case TextItem text:
                return PageArt.Set(text, paper).Lines().Select(l => l.Moved(text.Place.X0, text.Place.Y0));
            case TableItem table:
                var grid = PageArt.Set(table, paper);
                return Enumerable.Range(0, table.Rows.Length).Select(r => grid.Place(r, 0).Moved(table.Place.X0, table.Place.Y0));
            default:
                return [item.Place];
        }
    }

    /// <summary>A PDF in which text can be selected and everything stays sharp.</summary>
    /// <param name="sheet">The size of the sheets for infinite pages, or null to keep each of them in one piece.</param>
    public static async Task Pdf(IReadOnlyList<Page> pages, string file, (double Width, double Height)? sheet)
    {
        // NOTE: written beside the target first, so that a full disk does not spoil an older PDF of the same name.
        var fresh = file + ".new";
        var first = pages[0].Leaf.Paper;
        var handle = Native.cairo_pdf_surface_create(fresh, first.Width, first.Height);
        using (var surface = new Cairo.Surface(new Cairo.Internal.SurfaceOwnedHandle(handle)))
        {
            using (var on = new Cairo.Context(surface))
                foreach (var page in pages)
                {
                    page.Load();
                    if (page.Leaf.Paper.Endless && sheet is var (width, height))
                    {
                        Native.cairo_pdf_surface_set_size(handle, width, height);
                        foreach (var part in Sheets(page.Leaf, width, height))
                        {
                            on.Save();
                            on.Scale(part.Scale, part.Scale);
                            on.Translate(0, -part.From);
                            PaperArt.Draw(on, page.Leaf.Paper, cut: false);
                            on.Rectangle(0, part.From, width / part.Scale, part.To - part.From);
                            on.Clip();
                            PageArt.Draw(on, page, page.Leaf, PageArt.Without.Nothing, cut: false);
                            on.Restore();
                            on.ShowPage();
                        }
                    }
                    else
                    {
                        Native.cairo_pdf_surface_set_size(handle, page.Leaf.Paper.Width, page.Leaf.Paper.Height);
                        PageArt.Draw(on, page, page.Leaf, PageArt.Without.Nothing, cut: false);
                        on.ShowPage();
                    }
                    // NOTE: lets the window live between two pages, as a whole notebook takes a while.
                    await Task.Delay(1);
                }
            surface.Finish();
            if (surface.Status != Cairo.Status.Success)
                throw new IOException($"The PDF could not be written: {surface.Status}");
        }
        File.Move(fresh, file, true);
    }

    /// <summary>Every page as a picture in a file of its own.</summary>
    public static async Task Pictures(IReadOnlyList<Page> pages, Func<int, string> fileOf)
    {
        var writing = new List<Task>();
        for (var n = 0; n < pages.Count; n++)
        {
            pages[n].Load();
            var leaf = pages[n].Leaf;
            var picture = Draw(leaf.Paper, PixelsPerPoint, on => PageArt.Draw(on, pages[n], leaf, PageArt.Without.Nothing));
            var file = fileOf(n);
            // NOTE: making the file small takes far longer than drawing, so that is done beside the window.
            writing.Add(Task.Run(() => Write(picture, file)));
            await Task.Delay(1);
            if (writing.Count < PicturesAtOnce)
                continue;
            var ready = await Task.WhenAny(writing);
            writing.Remove(ready);
            await ready;
        }
        await Task.WhenAll(writing);
    }

    static void Write(Cairo.ImageSurface picture, string file)
    {
        using (picture)
            if (picture.WriteToPng(file) is var status && status != Cairo.Status.Success)
                throw new IOException($"The picture could not be written: {status}");
    }

    static Cairo.ImageSurface Draw(Paper paper, double scale, Action<Cairo.Context> draw)
    {
        // NOTE: Cairo makes no pictures that are larger than this on one side.
        const double Largest = 32000;
        scale = Math.Min(scale, Largest / Math.Max(paper.Width, paper.Height));
        var surface = Brushes.Surface((int)Math.Ceiling(paper.Width * scale), (int)Math.Ceiling(paper.Height * scale));
        using var on = new Cairo.Context(surface);
        on.Scale(scale, scale);
        draw(on);
        return surface;
    }
}
