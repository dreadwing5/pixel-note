using PixelNote.Draw;
using PixelNote.Notes;

namespace PixelNote.Ui;

/// <summary>This part picks up what is on a page: with a click or a loop around it, to move, resize, copy or delete it.</summary>
public sealed partial class Canvas
{
    enum Handle
    {
        TopLeft,
        TopRight,
        BottomLeft,
        BottomRight,
        Width,
    }

    const double HandleSize = 9,
        HandleReach = 11,
        SmallestScale = 0.05;

    /// <summary>What is picked on a page.</summary>
    public sealed record Picked(Page Page, Item[] Items, Stroke[] Ink)
    {
        public Area Bounds { get; } = Area.Around([.. Items.Select(i => i.Place), .. Ink.Select(s => s.Bounds)]) ?? default;
    }

    /// <summary>Where what is picked goes while it is dragged: by how much it moves, and how much larger it gets seen from a corner.</summary>
    sealed record Drop(double X, double Y, double Scale, double FromX, double FromY, double? Width = null)
    {
        public Area Of(Area a) => Width is { } wide ? a with { X1 = a.X0 + wide } : a.Scaled(Scale, FromX, FromY).Moved(X, Y);
    }

    readonly List<(double X, double Y)> loopPoints = [];
    IReadOnlyList<(double X, double Y)> loop = [];
    Picked? picked;
    Drop? drop;
    Handle? handle;
    (Cairo.ImageSurface Surface, Gdk.Texture Texture, Area Part)? carried;
    (TableItem Table, int Column)? edge;

    /// <summary>With the text tool a click on a text types in it and a drag moves it, so which one it is shows only at the end.</summary>
    (Item Item, double X, double Y)? typeAt;

    public Picked? Pick => picked;

    public event Action? PickChanged;

    void SetPick(Picked? to)
    {
        if (to is { Items: [], Ink: [] })
            to = null;
        if (picked is null && to is null)
            return;
        picked = to;
        PickChanged?.Invoke();
        PlaceFloats();
        Redraw();
    }

    public void Unpick() => SetPick(null);

    int PickedPage => picked is null ? -1 : Pages.ToList().IndexOf(picked.Page);

    bool IsPicked(int n, double x, double y) => picked is not null && Pages.ElementAtOrDefault(n) == picked.Page && picked.Bounds.Holds(x, y, HitReach / Zoom);

    Item? ItemAt(int n, double x, double y) => Pages.ElementAtOrDefault(n)?.Leaf.Items.LastOrDefault(i => i.Place.Holds(x, y, HitReach / Zoom));

    Stroke? StrokeAt(int n, double x, double y) => Pages.ElementAtOrDefault(n)?.Leaf.Ink.LastOrDefault(s => s.Touches(x, y, HitReach / Zoom));

    /// <summary>Picks the topmost thing at a place, or nothing.</summary>
    bool PickAt(int n, double x, double y)
    {
        if (Pages.ElementAtOrDefault(n) is not { CanChange: true } page)
            return false;
        SetPick(
            StrokeAt(n, x, y) is { } ink ? new(page, [], [ink])
            : ItemAt(n, x, y) is { } item ? new(page, [item], [])
            : null
        );
        return picked is not null;
    }

    void PressToPick(int n, double x, double y, double viewX, double viewY)
    {
        if (HandleAt(viewX, viewY) is { } grabbed)
        {
            (doing, handle) = (Doing.Resizing, grabbed);
            Lift();
            return;
        }
        var item = ItemAt(n, x, y);
        if (item is TextItem text && TickAt(text, x, y) is { } line)
        {
            Tick(n, text, line);
            return;
        }
        if (clicks.Count == 2 && item is TextItem or TableItem)
        {
            StartTyping(n, item, x, y);
            return;
        }
        if (IsPicked(n, x, y) || PickAt(n, x, y))
        {
            doing = Doing.Moving;
            Parts.Later(EdgeScrollMs, ScrollAtEdge);
            return;
        }
        (doing, dragFrom) = (Doing.Looping, (n, x, y));
        loopPoints.Clear();
        loopPoints.Add((x, y));
        loop = loopPoints;
        Parts.Later(EdgeScrollMs, ScrollAtEdge);
    }

    /// <summary>Takes what is picked off the page into a picture of its own, which can be dragged without drawing the page anew.</summary>
    void Lift()
    {
        if (picked is not { } pick || carried is not null)
            return;
        var part = pick.Bounds.Grow(3);
        var scale = Zoom * Density;
        var surface = Brushes.Surface((int)Math.Ceiling(part.Width * scale), (int)Math.Ceiling(part.Height * scale));
        using (var on = new Cairo.Context(surface))
        {
            on.Scale(scale, scale);
            on.Translate(-part.X0, -part.Y0);
            foreach (var item in pick.Items)
                PageArt.Draw(on, pick.Page, item, pick.Page.Leaf.Paper);
            foreach (var ink in pick.Ink)
                InkArt.Draw(on, ink, pick.Page.Leaf.Paper.Colour);
        }
        carried = (surface, ToTexture(surface), part);
        SetWithout();
    }

    void PutDown()
    {
        if (carried is not var (surface, texture, _))
            return;
        carried = null;
        texture.Dispose();
        surface.Dispose();
        SetWithout();
    }

    /// <summary>Tells the page what to leave out, because it is drawn over it for now.</summary>
    void SetWithout()
    {
        var old = without;
        var items = new HashSet<string>();
        var ink = new HashSet<Stroke>();
        if (carried is not null && picked is not null)
        {
            items.UnionWith(picked.Items.Select(i => i.Id));
            ink.UnionWith(picked.Ink);
        }
        if (typing is not null)
            items.Add(typing.Item.Id);
        without = items.Count + ink.Count == 0 && titled is null ? PageArt.Without.Nothing : new(items, ink, titled);
        foreach (var page in sheets.Keys)
        {
            var changed = page
                .Leaf.Items.Where(i => old.Items.Contains(i.Id) != items.Contains(i.Id))
                .Select(i => i.Place)
                .Concat(page.Leaf.Ink.Where(s => old.Ink.Contains(s) != ink.Contains(s)).Select(s => s.Bounds))
                .Concat(old.Title == page != (titled == page) ? [Heading.Place(page.Leaf.Paper)] : [])
                .ToList();
            if (changed.Count > 0)
                Damage(page, changed);
        }
    }

    void DragPicked(double x, double y)
    {
        switch (doing)
        {
            case Doing.Looping:
                foreach (var (bx, by, _, _) in pen.Between)
                    loopPoints.Add(On(dragFrom.Page, bx, by));
                loopPoints.Add(On(dragFrom.Page, x, y));
                break;
            case Doing.Column when edge is var (table, column) && picked is not null:
                const double Narrowest = 24;
                var left = table.Place.X0 + table.Columns[..column].Sum();
                var most = Room(PickedPage).Width - table.Place.X0 - table.Columns.Sum() + table.Columns[column];
                var width = Math.Clamp(On(PickedPage, x, y).X - left, Narrowest, Math.Max(Narrowest, most));
                var sized = PageArt.Fit(table with { Columns = [.. table.Columns.Select((c, i) => i == column ? width : c)] }, picked.Page.Leaf.Paper);
                var old = picked.Page.Leaf;
                picked.Page.Change(old.Put(sized));
                Refresh(picked.Page, old);
                break;
            case Doing.Moving when picked is not null && (carried is not null || !IsStill(x, y)):
                Lift();
                drop = new((x - pressed.X) / Zoom + (Left - scrolledFrom.X) / Zoom, (y - pressed.Y) / Zoom + (Top - scrolledFrom.Y) / Zoom, 1, 0, 0);
                break;
            case Doing.Resizing when picked is { } pick && handle is { } corner:
                drop = Resized(pick.Bounds, corner, On(PickedPage, x, y));
                break;
        }
    }

    static Drop Resized(Area from, Handle corner, (double X, double Y) to)
    {
        if (corner == Handle.Width)
            return new(0, 0, 1, 0, 0, Math.Max(40, to.X - from.X0));
        var (fixedX, fixedY) = (
            corner is Handle.TopLeft or Handle.BottomLeft ? from.X1 : from.X0,
            corner is Handle.TopLeft or Handle.TopRight ? from.Y1 : from.Y0
        );
        var (wide, tall) = (Math.Abs(to.X - fixedX) / Math.Max(1, from.Width), Math.Abs(to.Y - fixedY) / Math.Max(1, from.Height));
        return new(0, 0, Math.Max(SmallestScale, Math.Max(wide, tall)), fixedX, fixedY);
    }

    void DropPicked(Doing done, double x, double y)
    {
        var (to, n) = (drop, PickedPage);
        drop = null;
        switch (done)
        {
            case Doing.Looping:
                var round = loopPoints.ToArray();
                loop = [];
                // NOTE: a loop may well end where it began, so its size tells it from a click and not the way from one end to the other.
                if (
                    round.Length < 4
                    || Area.Around(round.Select(p => new Area(p.X, p.Y, p.X, p.Y))) is not { } size
                    || Math.Max(size.Width, size.Height) * Zoom < ClickSlack
                )
                    Unpick();
                else
                    PickInside(Pages[dragFrom.Page], round);
                break;
            case Doing.Column when picked is not null && before is { } old:
                (edge, before) = (null, null);
                var page = picked.Page;
                Unpick();
                Remember(page, old);
                break;
            case Doing.Moving or Doing.Resizing when picked is { } pick:
                if (to is null)
                {
                    PutDown();
                    if (typeAt is var (item, ax, ay))
                    {
                        Unpick();
                        StartTyping(n, item, ax, ay);
                    }
                    break;
                }
                if (done == Doing.Moving)
                    MoveTo(pick, to, FromView(x, y).Page);
                else
                    Resize(pick, to);
                PutDown();
                if (Tool == Tool.Text)
                    Unpick();
                break;
        }
    }

    void PickInside(Page page, (double X, double Y)[] round)
    {
        var ink = page.Leaf.Ink.Where(s => s.IsInside(round)).ToArray();
        var items = page
            .Leaf.Items.Where(i =>
            {
                var (x, y) = i.Place.Middle;
                return Loop.Holds(round, x, y);
            })
            .ToArray();
        SetPick(new(page, items, ink));
    }

    /// <summary>What is picked never leaves its page completely, or it could not be picked up again.</summary>
    static (double X, double Y) Kept(Area a, double dx, double dy, (double Width, double Height) room)
    {
        const double Least = 24;
        return (
            Math.Clamp(dx, Least - a.X1, Math.Max(Least - a.X1, room.Width - Least - a.X0)),
            Math.Clamp(dy, -a.Y0, Math.Max(-a.Y0, room.Height - Least - a.Y0))
        );
    }

    void MoveTo(Picked pick, Drop to, int n)
    {
        var from = PickedPage;
        var target = Pages[n].CanChange ? Pages[n] : pick.Page;
        if (target == pick.Page)
        {
            var (dx, dy) = Kept(pick.Bounds, to.X, to.Y, Room(from));
            Swap(pick, i => PageArt.Fit(i.Moved(dx, dy), target.Leaf.Paper), s => s.Moved(dx, dy));
            return;
        }
        // NOTE: measured on the canvas, because the two pages may have different sizes and places.
        var (x, y) = (to.X + (places[from].X - places[n].X) / Zoom, to.Y + (places[from].Y - places[n].Y) / Zoom);
        (x, y) = Kept(pick.Bounds, x, y, Room(n));
        var items = pick.Items.Select(i => PageArt.Fit(target.Adopt(i, pick.Page).Moved(x, y), target.Leaf.Paper)).ToArray();
        var ink = pick.Ink.Select(s => s.Moved(x, y)).ToArray();
        var (oldFrom, oldTo) = (pick.Page.Leaf, target.Leaf);
        pick.Page.Change(oldFrom.Without(pick.Items.Select(i => i.Id).ToHashSet(), pick.Ink.ToHashSet()));
        target.Change(oldTo with { Items = [.. oldTo.Items, .. items], Ink = [.. oldTo.Ink, .. ink] });
        Remember([(pick.Page, oldFrom), (target, oldTo)]);
        SetPick(new(target, items, ink));
    }

    void Resize(Picked pick, Drop to)
    {
        var paper = pick.Page.Leaf.Paper;
        if (to.Width is { } width)
            Swap(pick, i => PageArt.Fit(Wider(i, width), paper), s => s);
        else
            Swap(pick, i => PageArt.Fit(i.Scaled(to.Scale, to.FromX, to.FromY), paper), s => s.Scaled(to.Scale, to.FromX, to.FromY));
    }

    static Item Wider(Item item, double width) =>
        item switch
        {
            TextItem text => text with { HasWidth = true, Place = text.Place with { X1 = text.Place.X0 + width } },
            TableItem table => table with { Columns = [.. table.Columns.Select(c => c * width / table.Columns.Sum())] },
            _ => item,
        };

    /// <summary>Puts changed copies in the place of what is picked, and picks those.</summary>
    void Swap(Picked pick, Func<Item, Item> item, Func<Stroke, Stroke> ink)
    {
        var items = pick.Items.ToDictionary(i => i.Id, item);
        var strokes = pick.Ink.ToDictionary(s => s, ink);
        var leaf = pick.Page.Leaf;
        Do(
            pick.Page,
            leaf with
            {
                Items = items.Count == 0 ? leaf.Items : [.. leaf.Items.Select(i => items.GetValueOrDefault(i.Id, i))],
                Ink = strokes.Count == 0 ? leaf.Ink : [.. leaf.Ink.Select(s => strokes.GetValueOrDefault(s, s))],
            }
        );
        SetPick(new(pick.Page, [.. items.Values], [.. strokes.Values]));
    }

    IEnumerable<(Handle Handle, double X, double Y)> Handles()
    {
        if (picked is not { } pick || PickedPage is var n && (n < 0 || n >= places.Length))
            yield break;
        var at = ToView(n, pick.Bounds).Grow(HitReach);
        yield return (Handle.TopLeft, at.X0, at.Y0);
        yield return (Handle.TopRight, at.X1, at.Y0);
        yield return (Handle.BottomLeft, at.X0, at.Y1);
        yield return (Handle.BottomRight, at.X1, at.Y1);
        if (pick is { Items: [TextItem or TableItem], Ink: [] })
            yield return (Handle.Width, at.X1, at.Middle.Y);
    }

    Handle? HandleAt(double x, double y)
    {
        if (Tool != Tool.Select)
            return null;
        foreach (var (kind, hx, hy) in Handles().Reverse())
            if (Math.Abs(hx - x) <= HandleReach && Math.Abs(hy - y) <= HandleReach)
                return kind;
        return null;
    }

    void DrawPicked(Gtk.Snapshot on)
    {
        if (loop.Count > 1)
        {
            var (ox, oy) = Origin(dragFrom.Page);
            var line = loop.Select(p => (X: ox + p.X * Zoom, Y: oy + p.Y * Zoom)).ToList();
            Paint(on, Area.Around(line.Select(p => new Area(p.X, p.Y, p.X, p.Y)))!.Value.Grow(3), c =>
            {
                foreach (var (x, y) in line)
                    c.LineTo(x, y);
                c.ClosePath();
                c.Colour(Hex(Theme.Now.Bar), 0.08);
                c.FillPreserve();
                c.Colour(Hex(Theme.Now.Bar));
                c.LineWidth = 1.5;
                c.SetDash([6, 4], 0);
                c.Stroke();
            });
        }
        if (picked is not { } pick || PickedPage is var n && (n < 0 || n >= places.Length) || doing == Doing.Column)
            return;
        var (px, py) = Origin(n);
        Area Seen(Area a) => (drop?.Of(a) ?? a).Scaled(Zoom, 0, 0).Moved(px, py);
        if (carried is var (_, texture, part))
        {
            // NOTE: while only the width changes the letters keep their size, so the picture is cut off and not squeezed.
            if (drop?.Width is not null)
            {
                on.PushClip(Rect(Seen(pick.Bounds)));
                on.AppendTexture(texture, Rect(part.Scaled(Zoom, 0, 0).Moved(px, py)));
                on.Pop();
            }
            else
                on.AppendTexture(texture, Rect(Seen(part)));
        }
        // NOTE: with the text tool a click types and a drag moves, and neither needs a frame that comes and goes.
        if (Tool != Tool.Text || doing == Doing.Nothing)
            Frame(on, Seen(pick.Bounds).Grow(HitReach), dashed: false);
        if (doing != Doing.Nothing || Tool != Tool.Select)
            return;
        foreach (var (_, x, y) in Handles())
        {
            on.AppendColor(Rgba(Theme.Now.Bar), Rect(x - HandleSize / 2, y - HandleSize / 2, HandleSize, HandleSize));
            on.AppendColor(Rgba(Theme.Now.Page), Rect(x - HandleSize / 2 + 2, y - HandleSize / 2 + 2, HandleSize - 4, HandleSize - 4));
        }
    }

    public void DeletePicked()
    {
        if (picked is not { } pick)
            return;
        Unpick();
        Do(pick.Page, pick.Page.Leaf.Without(pick.Items.Select(i => i.Id).ToHashSet(), pick.Ink.ToHashSet()));
    }

    public void Recolour(uint colour)
    {
        if (picked is { } pick)
            Swap(
                pick,
                i => i is TextItem text ? text with { Text = text.Text.Restyle(new(0, 0), text.Text.End, l => l with { Colour = colour }) } : i,
                s => s.Coloured(colour)
            );
    }

    /// <summary>Moves the picked text, tables and pictures over or under all others.</summary>
    public void Order(bool front)
    {
        if (picked is not { Items.Length: > 0 } pick)
            return;
        var ids = pick.Items.Select(i => i.Id).ToHashSet();
        var others = pick.Page.Leaf.Items.Where(i => !ids.Contains(i.Id));
        Do(pick.Page, pick.Page.Leaf with { Items = front ? [.. others, .. pick.Items] : [.. pick.Items, .. others] });
    }

    public void PickAll()
    {
        if (CurrentPage is not { CanChange: true } page)
            return;
        if (Tool != Tool.Select)
            Use(Tool.Select);
        SetPick(new(page, page.Leaf.Items, page.Leaf.Ink));
    }

    /// <summary>Moves what is picked by a few points, with the arrow keys.</summary>
    public void Nudge(double dx, double dy)
    {
        if (picked is not { } pick)
            return;
        var paper = pick.Page.Leaf.Paper;
        // NOTE: text stands on the lines of the paper, so it goes up and down by whole lines.
        if (dy != 0 && paper.FirstRule is not null && pick.Items.Any(i => i is TextItem))
            dy = Math.CopySign(paper.Spacing, dy);
        (dx, dy) = Kept(pick.Bounds, dx, dy, Room(PickedPage));
        Swap(pick, i => i.Moved(dx, dy), s => s.Moved(dx, dy));
    }
}
