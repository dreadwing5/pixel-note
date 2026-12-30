using PixelNote.Notes;

namespace PixelNote.Draw;

/// <summary>Pages as files for other programs.</summary>
static class Export
{
    const double PixelsPerPoint = 200 / 72.0;
    const int PicturesAtOnce = 6;

    /// <summary>So many pages are ready before anyone wonders.</summary>
    public const int Quick = 8;

    /// <summary>A PDF in which text can be selected and everything stays sharp.</summary>
    public static async Task Pdf(IReadOnlyList<Page> pages, string file)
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
                    Native.cairo_pdf_surface_set_size(handle, page.Leaf.Paper.Width, page.Leaf.Paper.Height);
                    PageArt.Draw(on, page, page.Leaf, PageArt.Without.Nothing, cut: false);
                    on.ShowPage();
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
        var surface = Brushes.Surface((int)Math.Ceiling(paper.Width * scale), (int)Math.Ceiling(paper.Height * scale));
        using var on = new Cairo.Context(surface);
        on.Scale(scale, scale);
        draw(on);
        return surface;
    }
}
