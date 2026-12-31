using PixelNote.Draw;
using PixelNote.Notes;

namespace PixelNote.Ui;

/// <summary>This part changes pages, remembers the steps to undo them, and copies and pastes.</summary>
public sealed partial class Canvas
{
    /// <summary>Something that can be undone. Pages are named and not held, because one that comes back from the bin is read anew.</summary>
    sealed record Step(Action Undo, Action Redo);

    const int MostSteps = 300;

    /// <summary>What was copied last in this app: a text with its looks, or parts of a page.</summary>
    static Passage? heldText;
    static Picked? heldThings;

    readonly List<Step> done = [],
        undone = [];

    public bool CanUndo => typing is null ? done.Count > 0 : typing.Typist.CanUndo;
    public bool CanRedo => typing is null ? undone.Count > 0 : typing.Typist.CanRedo;

    /// <summary>Nothing done so far can be undone any more, for example because the bin was emptied.</summary>
    public void ForgetEdits()
    {
        done.Clear();
        undone.Clear();
    }

    void Push(Step step)
    {
        if (done.Count == MostSteps)
            done.RemoveAt(0);
        done.Add(step);
        undone.Clear();
    }

    Page? Named(string id) => Pages.FirstOrDefault(p => p.Id == id);

    /// <summary>Changes a page as one step that can be undone.</summary>
    void Do(Page page, Leaf to)
    {
        if (!page.CanChange)
            return;
        var old = page.Leaf;
        page.Change(Heading.Keep(old, to));
        Remember(page, old);
    }

    /// <summary>Makes a step out of what a page was and what it is now.</summary>
    /// <param name="isShown">Whether the tiles have the change already.</param>
    void Remember(Page page, Leaf old, bool isShown = false)
    {
        if (ReferenceEquals(old, page.Leaf))
            return;
        if (isShown)
            Resized(page);
        Remember([(page, old)], isShown);
    }

    void Remember((Page Page, Leaf Old)[] changes, bool isShown = false)
    {
        var steps = changes.Select(c => (c.Page.Id, c.Old, Now: c.Page.Leaf)).ToArray();
        Push(new(() => Go(back: true), () => Go(back: false)));
        foreach (var (page, old) in changes)
        {
            if (!isShown)
                Refresh(page, old);
            Edited?.Invoke(page);
        }

        void Go(bool back)
        {
            Unpick();
            foreach (var (id, was, now) in steps)
            {
                if (Named(id) is not { } page)
                    continue;
                var shown = page.Leaf;
                page.Change(back ? was : now);
                Refresh(page, shown);
                Edited?.Invoke(page);
                if (page.Leaf.ChangedFrom(shown) is { } areas && Area.Around(areas) is { } part)
                    Reveal(Pages.ToList().IndexOf(page), part);
            }
        }
    }

    /// <summary>Shows what is different on a page.</summary>
    void Refresh(Page page, Leaf old)
    {
        Damage(page, page.Leaf.ChangedFrom(old));
        Resized(page);
    }

    /// <summary>Places the pages again when one of them has another size now, as an infinite page does while it fills.</summary>
    void Resized(Page page)
    {
        var n = Pages.ToList().IndexOf(page);
        if (n < 0 || n >= places.Length)
            return;
        if (places.Length != Pages.Count)
            return;
        // NOTE: an infinite page begins in the corner of the view, and one with a size never does.
        if (RunOf(Current) != run || IsInfinite(Current) != (places[Current].X == 0))
        {
            Turn(Current);
            return;
        }
        if (n < run.First || n > run.Last)
            return;
        var (width, height) = Room(n);
        if (Math.Abs(places[n].W - width * Zoom) > 0.01 || Math.Abs(places[n].H - height * Zoom) > 0.01)
            PlacePages();
    }

    public void Undo()
    {
        if (typing is not null)
        {
            typing.Typist.Undo();
            Typed();
        }
        else
            Replay(done, undone, step => step.Undo);
    }

    public void Redo()
    {
        if (typing is not null)
        {
            typing.Typist.Redo();
            Typed();
        }
        else
            Replay(undone, done, step => step.Redo);
    }

    void Replay(List<Step> from, List<Step> to, Func<Step, Action> way)
    {
        if (from.Count == 0 || IsBusy)
            return;
        var step = from[^1];
        from.RemoveAt(from.Count - 1);
        way(step)();
        to.Add(step);
        PagesChanged?.Invoke();
        Redraw();
    }

    // ---- Pages ----

    /// <summary>Adds an empty page with the same paper as the one before it.</summary>
    public void AddPage(int at)
    {
        if (section is not { } open)
            return;
        FinishTyping();
        Unpick();
        var paper = Pages[Math.Clamp(at - 1, 0, Pages.Count - 1)].Leaf.Paper;
        Added(open.Add(at, new Leaf { Paper = paper }.Fitted()));
        // NOTE: whoever is typing goes on typing, and a page begins with its title.
        if (Tool == Tool.Text)
            StartTitle(Current);
    }

    public void DuplicatePage(Page page)
    {
        FinishTyping();
        Added(page.Section.Duplicate(page));
    }

    void Added(Page page)
    {
        var id = page.Id;
        BinFile? thrown = null;
        Push(
            new(
                () =>
                {
                    if (Named(id) is { } gone)
                        thrown = Bin.Throw(gone);
                    Rearrange();
                },
                () =>
                {
                    if (thrown is not null)
                        Restore(thrown);
                }
            )
        );
        Rearrange();
        GoTo(page);
        PagesChanged?.Invoke();
    }

    /// <summary>Puts a thrown away page back and goes there.</summary>
    void Restore(BinFile thrown)
    {
        if (Bin.Restore(thrown).Page is not { } page || page.Section != section)
            return;
        Rearrange();
        GoTo(page);
    }

    /// <summary>Places the pages after some were added, removed or moved.</summary>
    public void Rearrange()
    {
        if (section is null)
            return;
        Unpick();
        var stay = reader;
        StayAtReader();
        PlacePages();
        Scrolled();
        if (stay is not null && stay != CurrentPage && Pages.Contains(stay))
            GoTo(stay);
        Moved?.Invoke();
        PagesChanged?.Invoke();
    }

    /// <summary>Finds the number the page in view has now, or that of the one in its place.</summary>
    void StayAtReader() =>
        current = reader is not null && Pages.ToList().IndexOf(reader) is >= 0 and var n ? n : Math.Clamp(Current, 0, Math.Max(0, Pages.Count - 1));

    /// <summary>Crumples a page up and throws it into the bin, from where undo brings it back.</summary>
    public void DeletePage(Page page)
    {
        FinishTyping();
        Unpick();
        var n = Pages.ToList().IndexOf(page);
        if (section is not { } open || n < 0 || n >= places.Length)
            return;
        page.Load();
        StartCrumple(n);
        var paper = page.Leaf.Paper;
        Forget(page);
        var thrown = Bin.Throw(page);
        var id = page.Id;
        // NOTE: a section always has a page to write on.
        var instead = open.Pages.Count == 0 ? open.Add(0, new Leaf { Paper = paper }.Fitted()).Id : null;
        Push(
            new(
                () =>
                {
                    if (instead is not null && Named(instead) is { Leaf.IsEmpty: true } empty)
                        Bin.Throw(empty);
                    Restore(thrown);
                },
                () =>
                {
                    if (Named(id) is not { } again)
                        return;
                    StartCrumple(Pages.ToList().IndexOf(again));
                    thrown = Bin.Throw(again);
                    if (open.Pages.Count == 0)
                        instead = open.Add(0, new Leaf { Paper = paper }.Fitted()).Id;
                    CloseUp();
                }
            )
        );
        CloseUp();
        PagesChanged?.Invoke();
    }

    public void MovePage(Page page, Section to, int at)
    {
        FinishTyping();
        Unpick();
        var from = page.Section;
        if (to != from && from.Pages.Count == 1)
            from.Add(0, new Leaf { Paper = page.Leaf.Paper }.Fitted());
        if (to == from && from.IndexOf(page) < at)
            at--;
        Forget(page);
        from.Move(page, to, at);
        ForgetEdits();
        Rearrange();
        if (to == section)
            GoTo(page);
    }

    public void SetPaper(Page page, Paper paper)
    {
        FinishTyping();
        Unpick();
        page.Load();
        Do(page, Papered(page, paper));
    }

    /// <summary>The page on another paper. Text is set anew, as it stands on the lines of the paper.</summary>
    static Leaf Papered(Page page, Paper paper) => page.Leaf with { Paper = paper, Items = [.. page.Leaf.Items.Select(i => PageArt.Fit(i, paper))] };

    /// <summary>Gives every page of the section the same paper, as one step.</summary>
    public void SetPaperOfAll(Paper paper)
    {
        FinishTyping();
        Unpick();
        ChangePapers(_ => paper);
    }

    /// <summary>Gives every page of the section the size of a paper. Each keeps its own colour and lines.</summary>
    public void SetSizeOfAll(Paper size)
    {
        FinishTyping();
        Unpick();
        ChangePapers(p => p.Sized(size));
    }

    void ChangePapers(Func<Paper, Paper> change)
    {
        var changes = new List<(Page, Leaf)>();
        var full = 0;
        foreach (var page in Pages)
        {
            var paper = change(page.Leaf.Paper);
            // NOTE: the size of an infinite page is only that of what is on it.
            if (paper == page.Leaf.Paper || paper.Endless && paper.Sized(page.Leaf.Paper) == page.Leaf.Paper)
                continue;
            page.Load();
            if (!page.CanChange)
                continue;
            var next = Papered(page, paper);
            if (page.Leaf.Paper.Endless && !paper.Endless && !IsWithin(next))
            {
                full++;
                next = Papered(page, paper.Sized(page.Leaf.Paper));
            }
            changes.Add((page, page.Leaf));
            page.Change(next);
        }
        if (changes.Count > 0)
            Remember([.. changes]);
        PagesChanged?.Invoke();
        if (full > 0)
            Tell(
                full == 1
                    ? "One page has too much on it for this size and stays infinite."
                    : $"{full} pages have too much on them for this size and stay infinite."
            );
    }

    static bool IsWithin(Leaf leaf) => leaf.Reach() is var (right, bottom) && right <= leaf.Paper.Width + 1 && bottom <= leaf.Paper.Height + 1;

    public void SetTitle(Page page, string title)
    {
        page.Load();
        Do(page, page.Leaf with { Title = title, Headed = title != "" && Heading.Of(page.Leaf).IsOpen });
        PagesChanged?.Invoke();
    }

    public void Mark(Page page)
    {
        page.Load();
        Do(page, page.Leaf with { Marked = !page.Leaf.Marked });
        PagesChanged?.Invoke();
    }

    // ---- Copying ----

    public void Copy(bool cut = false)
    {
        var clipboard = ground.GetClipboard();
        if (typing is { } open)
        {
            if (!open.Typist.HasSelection)
                return;
            (heldText, heldThings) = (open.Typist.Selected, null);
            clipboard.SetText(heldText.ToPlain());
            if (cut)
            {
                open.Typist.Erase(-1);
                Typed();
            }
            return;
        }
        if (picked is not { } pick)
            return;
        (heldText, heldThings) = (null, pick);
        if (pick is { Ink: [], Items: [TextItem text] })
            clipboard.SetText(text.Text.ToPlain());
        else
            clipboard.SetTexture(PictureOf(pick));
        if (cut)
            DeletePicked();
    }

    /// <summary>What is picked as a picture on its paper, for other programs.</summary>
    static Gdk.Texture PictureOf(Picked pick)
    {
        const double Scale = 2.5,
            Edge = 8;
        var part = pick.Bounds.Grow(Edge);
        using var surface = Brushes.Surface((int)Math.Ceiling(part.Width * Scale), (int)Math.Ceiling(part.Height * Scale));
        using (var on = new Cairo.Context(surface))
        {
            on.Colour(pick.Page.Leaf.Paper.Colour);
            on.Paint();
            on.Scale(Scale, Scale);
            on.Translate(-part.X0, -part.Y0);
            foreach (var item in pick.Items)
                PageArt.Draw(on, pick.Page, item, pick.Page.Leaf.Paper);
            foreach (var ink in pick.Ink)
                InkArt.Draw(on, ink, pick.Page.Leaf.Paper.Colour);
        }
        return ToTexture(surface);
    }

    public void Paste() => Parts.Go(PasteNow, Tell);

    async Task PasteNow()
    {
        var clipboard = ground.GetClipboard();
        // NOTE: as long as nothing was copied elsewhere, what is pasted is what was copied here, with looks and strokes.
        var isOurs = clipboard.IsLocal();
        if (isOurs && heldThings is { } things)
        {
            FinishTyping();
            Add(things);
            return;
        }
        var holds = Clipboards.Look(clipboard);
        if (holds.Files && (await Clipboards.ReadFiles(clipboard)).Where(Pictures.IsNamed).ToList() is { Count: > 0 } files)
        {
            foreach (var file in files)
                AddPicture(await File.ReadAllBytesAsync(file), Path.GetExtension(file).ToLowerInvariant());
            return;
        }
        // NOTE: some programs give a picture of their text as well. Whoever is typing wants the words then.
        if (holds.Picture && !(holds.Text && typing is not null))
        {
            if (await Clipboards.ReadTexture(clipboard) is { } texture)
                AddPicture(Clipboards.Png(texture), ".png");
            else
                Tell("The picture could not be read.");
            return;
        }
        if (!holds.Text)
            return;
        var open = typing;
        var text =
            isOurs && heldText is not null ? heldText
            : await clipboard.ReadTextAsync() is { Length: > 0 } plain ? Passage.Of(plain, open?.Typist.Look ?? Choices.Look)
            : null;
        if (text is null || typing != open)
            return;
        if (open is not null)
        {
            open.Typist.Insert(text);
            Typed();
            return;
        }
        if (CurrentPage is not { CanChange: true } page)
            return;
        var (x, y) = Aim(200, 40);
        AddItem(page, new TextItem { Text = text, Place = new(x, y, x, y) });
    }

    /// <summary>Where on the current page something new goes, so that it is in view: under the pointer, or in the middle.</summary>
    (double X, double Y) Aim(double width, double height)
    {
        var n = Current;
        var room = Room(n);
        var at = ToView(n, new Area(0, 0, room.Width, room.Height));
        var middle = (X: (Math.Max(0, at.X0) + Math.Min(ViewWidth, at.X1)) / 2, Y: (Math.Max(0, at.Y0) + Math.Min(ViewHeight, at.Y1)) / 2);
        if (pointer is { } p && at.Holds(p.X, p.Y))
            middle = p;
        var (x, y) = On(n, middle.X, middle.Y);
        return (Math.Clamp(x - width / 2, 0, Math.Max(0, room.Width - width)), Math.Clamp(y - height / 2, 0, Math.Max(0, room.Height - height)));
    }

    void AddItem(Page page, Item item)
    {
        var fitted = PageArt.Fit(item, page.Leaf.Paper);
        Do(page, page.Leaf.Put(fitted));
        Use(Tool.Select);
        SetPick(new(page, [fitted], []));
    }

    /// <summary>Puts copies on the current page: where they were, or beside that if they are already there.</summary>
    void Add(Picked things)
    {
        const double Beside = 16;
        if (CurrentPage is not { CanChange: true } page)
            return;
        var paper = page.Leaf.Paper;
        var (dx, dy) = (0.0, 0.0);
        while (
            page.Leaf.Ink.Any(s => things.Ink.Any(t => t.Bounds.Moved(dx, dy) == s.Bounds))
            || page.Leaf.Items.Any(i => things.Items.Any(t => Near(t.Place.Moved(dx, dy), i.Place)))
        )
            (dx, dy) = (dx + Beside, dy + Beside);
        if (ToView(Current, things.Bounds.Moved(dx, dy)) is var at && (at.Y1 < 0 || at.Y0 > ViewHeight || at.X1 < 0 || at.X0 > ViewWidth))
        {
            var (x, y) = Aim(things.Bounds.Width, things.Bounds.Height);
            (dx, dy) = (x - things.Bounds.X0, y - things.Bounds.Y0);
        }
        (dx, dy) = Kept(things.Bounds, dx, dy, Room(Current));
        var items = things.Items.Select(i => PageArt.Fit(page.Adopt(i, things.Page).Moved(dx, dy), paper)).ToArray();
        var ink = things.Ink.Select(s => s.Moved(dx, dy)).ToArray();
        Do(page, page.Leaf with { Items = [.. page.Leaf.Items, .. items], Ink = [.. page.Leaf.Ink, .. ink] });
        if (Tool != Tool.Select)
            Use(Tool.Select);
        SetPick(new(page, items, ink));

        static bool Near(Area a, Area b) => Math.Abs(a.X0 - b.X0) < 1 && Math.Abs(a.Y0 - b.Y0) < 1;
    }

    public void DuplicatePicked()
    {
        if (picked is { } pick)
            Add(pick);
    }

    // ---- Adding ----

    /// <summary>Puts a picture in view, at most half as large as the page.</summary>
    public void AddPicture(byte[] content, string ending)
    {
        const double MostWide = 0.6,
            MostHigh = 0.5,
            PointsPerPixel = 0.75;
        if (CurrentPage is not { CanChange: true } page)
            return;
        FinishTyping();
        var picture = new PictureItem { File = page.AddFile(content, ending) };
        if (Pictures.SizeOf(page.FileOf(picture)) is not var (width, height))
        {
            File.Delete(page.FileOf(picture));
            Tell("This picture could not be read.");
            return;
        }
        var paper = page.Leaf.Paper;
        var scale = Math.Min(PointsPerPixel, Math.Min(paper.UsualWidth * MostWide / width, Math.Min(paper.Height, 842) * MostHigh / height));
        var (x, y) = Aim(width * scale, height * scale);
        AddItem(page, picture with { Place = new(x, y, x + width * scale, y + height * scale) });
    }

    /// <summary>Puts a table in view and lets the user type in its first cell.</summary>
    public void AddTable(int rows, int columns)
    {
        const double Edge = 48,
            RowHeight = 28;
        if (CurrentPage is not { CanChange: true } page)
            return;
        FinishTyping();
        var width = page.Leaf.Paper.UsualWidth - 2 * Edge;
        var (x, y) = Aim(width, rows * RowHeight);
        // NOTE: on a sheet a table goes from edge to edge. An infinite page may be looked at anywhere.
        x = page.Leaf.Paper.Endless ? Math.Max(Edge, x) : Edge;
        var table = (TableItem)PageArt.Fit(TableItem.New(rows, columns, width, Choices.Look) with { Place = new(x, y, x, y) }, page.Leaf.Paper);
        Do(page, page.Leaf.Put(table));
        Use(Tool.Text);
        StartTyping(Current, table, table.Place.X0 + 1, table.Place.Y0 + 1);
    }

    // ---- Throwing a page away ----

    const double CloseDelayMs = 80,
        CloseMs = 480;

    (Crumple Paper, long Began)? crumple;

    /// <summary>The pages after a gap move up over it. From is the first of them.</summary>
    (int From, double Gap, long Began, double Top, double TopAfter)? closing;

    double ClosingGap => closing?.Gap ?? 0;

    bool IsLively => Gtk.Settings.GetDefault()!.GtkEnableAnimations;

    void StartCrumple(int n)
    {
        closing = null;
        if (n < run.First || n > run.Last || !IsLively || gauge.GetWidth() == 0)
            return;
        var page = Pages[n];
        if (IsInfinite(n))
        {
            page.Load();
            var all = new Area(0, 0, ViewWidth, ViewHeight);
            crumple = (new Crumple(all, all, ViewWidth / 2, page.Leaf.Paper.Colour, InView(page)), Environment.TickCount64);
            return;
        }
        var (x, y) = Origin(n);
        var sheet = new Area(x, y, x + places[n].W, y + places[n].H);
        var view = new Area(0, 0, ViewWidth, ViewHeight);
        closing = (n, places[n].H + Gap, Environment.TickCount64, Top, 0);
        if (!sheet.Meets(view))
            return;
        var seen = new Area(Math.Max(0, sheet.X0), Math.Max(0, sheet.Y0), Math.Min(view.X1, sheet.X1), Math.Min(view.Y1, sheet.Y1));
        page.Load();
        var room = Math.Max(0, ViewWidth - seen.Middle.X);
        crumple = (new Crumple(sheet, seen, room, page.Leaf.Paper.Colour, PageArt.Small(page, places[n].W, 1)), Environment.TickCount64);
    }

    /// <summary>What can be seen of an infinite page, as a picture.</summary>
    Cairo.ImageSurface InView(Page page)
    {
        var surface = Brushes.Surface((int)Math.Ceiling(ViewWidth), (int)Math.Ceiling(ViewHeight));
        using var on = new Cairo.Context(surface);
        on.Translate(-Left, TopRoom - Top);
        on.Scale(Zoom, Zoom);
        PageArt.Draw(on, page, page.Leaf, PageArt.Without.Nothing);
        return surface;
    }

    /// <summary>Places the pages that are left, and lets them move up from where they were.</summary>
    void CloseUp()
    {
        Unpick();
        var isGone = reader is null || !Pages.Contains(reader);
        StayAtReader();
        PlacePages();
        if (isGone && IsInfinite(Current))
            ScrollTo(0, 0);
        if (closing is { } gap)
            closing = gap with { TopAfter = Top };
        Scrolled();
        Moved?.Invoke();
    }

    void StepClosing()
    {
        if (closing is { } gap && Environment.TickCount64 - gap.Began >= CloseDelayMs + CloseMs)
            closing = null;
        if (crumple is var (_, began) && Environment.TickCount64 - began >= Crumple.TotalMs)
            crumple = null;
        if (closing is not null || crumple is not null)
            Redraw();
    }

    /// <summary>How far below its place a page still is, while a gap closes.</summary>
    double ClosingShift(int n)
    {
        if (closing is not { } gap)
            return 0;
        var left = 1 - Eased(Math.Clamp((Environment.TickCount64 - gap.Began - CloseDelayMs) / CloseMs, 0, 1));
        // NOTE: after the last page is gone the view cannot scroll as far down, so all of it moves instead of jumping.
        return ((n >= gap.From ? gap.Gap : 0) - (gap.Top - gap.TopAfter)) * left;
    }

    static double Eased(double share) => share < 0.5 ? 4 * share * share * share : 1 - Math.Pow(-2 * share + 2, 3) / 2;

    void DrawCrumple(Gtk.Snapshot on)
    {
        if (crumple is var (paper, began))
            Paint(on, new(0, 0, ViewWidth, ViewHeight), c => paper.Draw(c, Environment.TickCount64 - began));
    }
}
