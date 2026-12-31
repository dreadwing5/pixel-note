using System.Diagnostics;
using PixelNote.Draw;
using PixelNote.Notes;

namespace PixelNote.Ui;

/// <summary>This part puts the picture of the view together. Pages are kept as tiles, so that scrolling and writing do not draw them anew.</summary>
public sealed partial class Canvas
{
    const int TilePixels = 512;
    const double TileBudgetMs = 9,
        Shadow = 4;

    /// <summary>A part of a page as pixels. Part is where it lies on the page, in points.</summary>
    sealed class Tile(Cairo.ImageSurface surface, Area part) : IDisposable
    {
        public Cairo.ImageSurface Surface => surface;
        public Area Part => part;
        public Gdk.Texture? Texture { get; set; }

        /// <summary>Whether the page has changed here since.</summary>
        public bool Stale { get; set; }

        public void Dispose()
        {
            Texture?.Dispose();
            surface.Dispose();
        }
    }

    sealed class Sheet
    {
        public double Scale;
        public readonly Dictionary<(int X, int Y), Tile> Tiles = [];

        /// <summary>Tiles of another zoom. They are stretched until those of this zoom are there.</summary>
        public readonly List<Tile> Old = [];
    }

    readonly Dictionary<Page, Sheet> sheets = [];
    readonly HashSet<Page> reading = [];

    PageArt.Without without = PageArt.Without.Nothing;
    IDisposable? shown;
    bool waiting;
    List<(string Page, string Words)> hits = [];

    /// <summary>Asks for a new picture with the next frame, however often it is called.</summary>
    void Redraw()
    {
        if (waiting)
            return;
        waiting = true;
        picture.AddTickCallback(
            (_, _) =>
            {
                waiting = false;
                Compose();
                return false;
            }
        );
    }

    static Graphene.Rect Rect(double x, double y, double width, double height) => new Graphene.Rect().Init((float)x, (float)y, (float)width, (float)height);

    static Graphene.Rect Rect(Area a) => Rect(a.X0, a.Y0, a.Width, a.Height);

    static Gdk.RGBA Rgba(string colour, float alpha = 1)
    {
        var rgba = new Gdk.RGBA();
        rgba.Parse(colour);
        rgba.Alpha = alpha;
        return rgba;
    }

    /// <summary>Draws with Cairo on a part of the view.</summary>
    static void Paint(Gtk.Snapshot on, Area where, Action<Cairo.Context> draw)
    {
        using var context = on.AppendCairo(Rect(where));
        draw(context);
    }

    void Compose()
    {
        var on = Gtk.Snapshot.New();
        var look = Theme.Now;
        on.AppendColor(Rgba(look.Chip), Rect(0, 0, ViewWidth, ViewHeight));
        if (section is not null && places.Length == Pages.Count)
        {
            StepClosing();
            on.PushClip(Rect(0, 0, ViewWidth, ViewHeight));
            var clock = Stopwatch.StartNew();
            var unfinished = false;
            var near = OnScreen(ViewHeight / 2 + ClosingGap).ToList();
            foreach (var page in sheets.Keys.Where(p => !near.Any(n => Pages[n] == p)).ToList())
                Forget(page);
            foreach (var n in near)
                unfinished |= !DrawPage(on, n, clock);
            DrawAdd(on);
            DrawOver(on);
            DrawCrumple(on);
            on.Pop();
            if (unfinished)
                Redraw();
        }
        var next = on.ToPaintable(new Graphene.Size().Init((float)ViewWidth, (float)ViewHeight));
        picture.SetPaintable(next);
        // NOTE: freed at once, because the garbage collector does not see how much memory a picture takes.
        shown?.Dispose();
        shown = next as IDisposable;
    }

    /// <summary>Where a page begins in the view, on a whole pixel of the screen, so that its tiles stay sharp.</summary>
    (double X, double Y) Origin(int n)
    {
        var density = Density;
        return (Math.Round((places[n].X - Left) * density) / density, Math.Round((places[n].Y - Top + ClosingShift(n)) * density) / density);
    }

    /// <summary>Draws what is there of a page, and makes missing tiles for as long as there is time in this frame. False when some are still missing.</summary>
    bool DrawPage(Gtk.Snapshot on, int n, Stopwatch clock)
    {
        var page = Pages[n];
        if (!sheets.TryGetValue(page, out var sheet))
            sheets[page] = sheet = new();
        ReadInk(page);
        var (x, y) = Origin(n);
        var (density, paper) = (Density, page.Leaf.Paper);
        var scale = Zoom * density;
        if (sheet.Scale != scale)
        {
            if (sheet.Tiles.Values.Any(t => t.Texture is not null))
            {
                sheet.Old.ForEach(t => t.Dispose());
                sheet.Old.Clear();
                sheet.Old.AddRange(sheet.Tiles.Values);
            }
            sheet.Tiles.Clear();
            sheet.Scale = scale;
        }
        // NOTE: over an infinite page there is more of its paper, up to the edge of the view.
        var above = paper.Endless ? TopRoom : 0;
        var isSeen = y - above < ViewHeight && y + places[n].H > 0;
        if (isSeen)
        {
            if (paper.Kind != PaperKind.Real || paper.Endless)
            {
                if (!paper.Endless)
                    on.AppendColor(Rgba(Theme.Now.Line), Rect(x + Shadow, y + Shadow, places[n].W, places[n].H));
                on.AppendColor(Rgba($"#{paper.Colour:x6}"), Rect(x, y - above, places[n].W, places[n].H + above));
            }
            foreach (var old in sheet.Old)
                on.AppendTexture(old.Texture!, Rect(x + old.Part.X0 * Zoom, y + old.Part.Y0 * Zoom, old.Part.Width * Zoom, old.Part.Height * Zoom));
        }
        var (pixelsWide, pixelsHigh) = ((int)Math.Ceiling(places[n].W * density), (int)Math.Ceiling(places[n].H * density));
        var side = TilePixels / density;
        var around = isSeen ? side / 2 : ViewHeight / 2;
        var (firstX, lastX) = (Math.Max(0, (int)(-x / side)), Math.Min((pixelsWide - 1) / TilePixels, (int)((ViewWidth - x) / side)));
        var (firstY, lastY) = (
            Math.Max(paper.Endless ? -1 : 0, (int)Math.Floor((-y - around) / side)),
            Math.Min((pixelsHigh - 1) / TilePixels, (int)((ViewHeight + around - y) / side))
        );
        var marking = stroke is { Kind: PenKind.Marker } && strokeOn == page;
        if (marking)
            on.PushBlend(paper.IsDark ? Gsk.BlendMode.Default : Gsk.BlendMode.Multiply);
        var complete = true;
        for (var ty = firstY; ty <= lastY; ty++)
        for (var tx = firstX; tx <= lastX; tx++)
        {
            var known = sheet.Tiles.TryGetValue((tx, ty), out var tile);
            var (wide, high) = (Math.Min(TilePixels, pixelsWide - tx * TilePixels), Math.Min(TilePixels, pixelsHigh - ty * TilePixels));
            // NOTE: the last tiles of an infinite page get larger when the view does, without any change to the page.
            if (!known || tile!.Stale || (tile.Surface.Width, tile.Surface.Height) != (wide, high))
            {
                // NOTE: a tile that has changed is always made at once, or an edit would be seen to arrive in pieces.
                if (!known && clock.Elapsed.TotalMilliseconds > TileBudgetMs)
                {
                    complete = false;
                    continue;
                }
                tile?.Dispose();
                sheet.Tiles[(tx, ty)] = tile = Make(page, tx, ty, wide, high, scale);
            }
            on.AppendTexture(tile.Texture!, Rect(x + tx * side, y + ty * side, tile.Surface.Width / density, tile.Surface.Height / density));
        }
        if (complete && sheet.Old.Count > 0)
        {
            sheet.Old.ForEach(t => t.Dispose());
            sheet.Old.Clear();
        }
        if (marking)
        {
            on.Pop();
            DrawStroke(on, n);
            on.Pop();
        }
        foreach (var key in sheet.Tiles.Keys.Where(k => k.Y < firstY - 2 || k.Y > lastY + 2 || k.X < firstX - 2 || k.X > lastX + 2).ToList())
        {
            sheet.Tiles[key].Dispose();
            sheet.Tiles.Remove(key);
        }
        if (isSeen && page.Problem is { } problem)
            DrawProblem(on, problem, x, y, n);
        return complete;
    }

    Tile Make(Page page, int tx, int ty, int width, int height, double scale)
    {
        var surface = Brushes.Surface(width, height);
        using (var on = new Cairo.Context(surface))
        {
            on.Translate(-tx * TilePixels, -ty * TilePixels);
            on.Scale(scale, scale);
            PageArt.Draw(on, page, page.Leaf, without);
        }
        var (x, y) = (tx * TilePixels / scale, ty * TilePixels / scale);
        return new Tile(surface, new(x, y, x + width / scale, y + height / scale)) { Texture = ToTexture(surface) };
    }

    public static Gdk.Texture ToTexture(Cairo.ImageSurface surface)
    {
        surface.Flush();
        using var bytes = GLib.Bytes.New(surface.GetData());
        return Gdk.MemoryTexture.New(surface.Width, surface.Height, Gdk.MemoryFormat.B8g8r8a8Premultiplied, bytes, (nuint)surface.Stride);
    }

    void Forget(Page page)
    {
        if (!sheets.Remove(page, out var sheet))
            return;
        foreach (var tile in sheet.Tiles.Values.Concat(sheet.Old))
            tile.Dispose();
    }

    /// <summary>Marks the tiles over some areas of a page as out of date. Null means all of them.</summary>
    void Damage(Page page, IEnumerable<Area>? areas)
    {
        if (!sheets.TryGetValue(page, out var sheet))
            return;
        var all = areas?.ToList();
        foreach (var tile in sheet.Tiles.Values)
            tile.Stale |= all is null || all.Any(a => a.Grow(2).Meets(tile.Part));
        Redraw();
    }

    /// <summary>Adds a stroke to the tiles as they are, which is much quicker than drawing them anew.</summary>
    void AddToTiles(Page page, Stroke ink)
    {
        if (ink.Kind == PenKind.Marker)
        {
            Damage(page, [ink.Bounds]);
            return;
        }
        if (!sheets.TryGetValue(page, out var sheet))
            return;
        foreach (var tile in sheet.Tiles.Values.Where(t => !t.Stale && t.Part.Meets(ink.Bounds)))
        {
            using (var on = new Cairo.Context(tile.Surface))
            {
                on.Scale(sheet.Scale, sheet.Scale);
                on.Translate(-tile.Part.X0, -tile.Part.Y0);
                InkArt.Draw(on, ink, page.Leaf.Paper.Colour);
            }
            tile.Texture?.Dispose();
            tile.Texture = ToTexture(tile.Surface);
        }
        Redraw();
    }

    void ReadInk(Page page)
    {
        if (page.HasInk || !reading.Add(page))
            return;
        Parts.Go(
            async () =>
            {
                await page.LoadAsync();
                reading.Remove(page);
                Damage(page, null);
            },
            Tell
        );
    }

    void DrawProblem(Gtk.Snapshot on, string problem, double x, double y, int n) => Paint(on, new(x, y, x + places[n].W, y + 90), c =>
        {
            c.Translate(x + 24, y + 30);
            new Setting(Passage.Of(problem, new("plain", 15, 0xb4532f)), places[n].W - 48, true, Paper.White).Draw(c);
        });

    /// <summary>The empty sheet with a plus below the last page.</summary>
    void DrawAdd(Gtk.Snapshot on)
    {
        const double Dash = 8,
            Arm = 11;
        var at = AddPlace().Moved(0, ClosingShift(places.Length));
        if (at.Y0 > ViewHeight || crumple is not null)
            return;
        var isOver = pointer is var (px, py) && at.Holds(px, py);
        Paint(on, at.Grow(3), c =>
        {
            c.Colour(Hex(isOver ? Theme.Now.Bar : Theme.Now.Mid), isOver ? 1 : 0.55);
            c.LineWidth = 2;
            c.SetDash([Dash, Dash], 0);
            c.Box(at.Grow(-1));
            c.Stroke();
            c.SetDash([], 0);
            var (x, y) = (Math.Round(at.Middle.X), Math.Round(at.Middle.Y));
            c.Rectangle(x - Arm, y - 1, 2 * Arm, 2);
            c.Rectangle(x - 1, y - Arm, 2, 2 * Arm);
            c.Fill();
        });
    }

    static uint Hex(string colour) => Convert.ToUInt32(colour[1..], 16);

    /// <summary>What lies over the pages: the stroke in hand, what is picked, the text being typed, found words and the eraser.</summary>
    void DrawOver(Gtk.Snapshot on)
    {
        foreach (var n in OnScreen())
        {
            DrawTitleHint(on, n);
            DrawHits(on, n);
        }
        if (stroke is not null && strokeOn is not null && stroke.Kind != PenKind.Marker)
            DrawStroke(on, Pages.ToList().IndexOf(strokeOn));
        DrawPointedAt(on);
        DrawTyping(on);
        DrawPicked(on);
        DrawHand(on);
    }

    void DrawStroke(Gtk.Snapshot on, int n)
    {
        if (n < 0 || stroke is not { } ink)
            return;
        var (x, y) = Origin(n);
        var bounds = ink.Bounds.Scaled(Zoom, 0, 0).Moved(x, y);
        Paint(on, bounds.Grow(2), c =>
        {
            c.Translate(x, y);
            c.Scale(Zoom, Zoom);
            InkArt.Draw(c, ink, Pages[n].Leaf.Paper.Colour);
        });
    }

    /// <summary>Colours the places on a page where words were found.</summary>
    public void ShowHits(string words)
    {
        hits = words == "" ? [] : [.. Pages.Select(p => (p.Id, words))];
        Redraw();
    }

    void DrawHits(Gtk.Snapshot on, int n)
    {
        if (hits.FirstOrDefault(h => h.Page == Pages[n].Id).Words is not { } words)
            return;
        var (x, y) = Origin(n);
        foreach (var place in PlacesOf(Pages[n], words))
            on.AppendColor(Rgba("#f2b03d", 0.42f), Rect(place.Scaled(Zoom, 0, 0).Moved(x, y)));
    }

    static IEnumerable<Area> PlacesOf(Page page, string words)
    {
        foreach (var item in page.Leaf.Items)
            switch (item)
            {
                case TextItem text:
                    foreach (var area in PageArt.Set(text, page.Leaf.Paper).Find(words))
                        yield return area.Moved(text.Place.X0, text.Place.Y0);
                    break;
                case TableItem table:
                    var grid = PageArt.Set(table, page.Leaf.Paper);
                    for (var r = 0; r < table.Rows.Length; r++)
                    for (var c = 0; c < table.Columns.Length; c++)
                        foreach (var area in grid.Cell(r, c).Find(words))
                            yield return area.Moved(table.Place.X0 + grid.Place(r, c).X0 + Grid.PadX, table.Place.Y0 + grid.Place(r, c).Y0 + Grid.PadY);
                    break;
            }
    }

    /// <summary>Goes to a page and to the first place of some words on it.</summary>
    public void Reveal(Page page, string words)
    {
        GoTo(page);
        if (words != "" && PlacesOf(page, words).Cast<Area?>().FirstOrDefault() is { } place)
            Reveal(Pages.ToList().IndexOf(page), place);
    }
}
