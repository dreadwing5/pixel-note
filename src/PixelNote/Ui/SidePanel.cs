using PixelNote.Data;
using PixelNote.Draw;
using PixelNote.Notes;

namespace PixelNote.Ui;

/// <summary>What the panel can ask of the window, apart from what the bars ask.</summary>
interface INotebookCommands
{
    void Open(Section section, string page = "", string words = "");
    void AddSection();
    void ChangeSection(Section section);
    void ThrowSection(Section section);
    void ExportSection(Section section);
    void RenamePage(Page page);
    void DeletePage(Page page);
    void MovePage(Page page);
}

/// <summary>The sections of the open notebook, and the pages of the open section as small pictures.</summary>
sealed class SidePanel
{
    public const int Wide = 276;

    /// <summary>What a dragged section begins with, so that it is not taken for a page.</summary>
    const string SectionMark = "section:";
    const int ThumbWide = 100,
        ThumbTallest = 150,
        ThumbRoom = 12,
        TallestSections = 260;

    /// <summary>A page on the panel, with a small picture of it in the grid, and what the page was when that was drawn.</summary>
    sealed class Thumb(Page page, Gtk.Widget row, Gtk.Picture? picture, Gtk.Label name, Gtk.Image mark)
    {
        public Page Page => page;
        public Gtk.Widget Row => row;
        public Gtk.Picture? Picture => picture;
        public Gtk.Label Name => name;
        public Gtk.Image Mark => mark;
        public Leaf? Drawn { get; set; }
    }

    readonly Canvas canvas;
    readonly INotebookCommands window;
    readonly Gtk.Label title = Parts.Words("", "title");
    readonly Gtk.Box sections = Parts.Down(0);
    readonly Gtk.Button marked,
        shape;
    readonly Gtk.Box all;
    readonly Gtk.Label none = Parts.Wrapped("No page has a bookmark. Ctrl+D adds one.", "quiet", "small");
    readonly Dictionary<Page, Thumb> thumbs = [];
    readonly List<Page> wanted = [];
    readonly Action refresh;

    Listing<Page> pages;
    Page? here;
    bool onlyMarked;
    (Section? Section, int Pages) listed;

    public Gtk.Widget Widget { get; }

    public SidePanel(Canvas canvas, INotebookCommands window)
    {
        (this.canvas, this.window) = (canvas, window);
        title.Ellipsize = Pango.EllipsizeMode.End;
        pages = List();
        marked = Parts.Icon("bookmark", "Only pages with a bookmark", ToggleMarked);
        shape = Parts.Icon("bullets", "", ToggleShape);
        ShowShape();
        refresh = Parts.Calm(400, RefreshPages);

        var tall = Parts.Scrolled(sections, TallestSections);
        (tall.Vexpand, tall.MarginStart, tall.MarginEnd) = (false, 4, 8);
        var head = Head("Pages", shape, marked, Parts.Icon("addpage", "New page (Ctrl+N)", () => canvas.AddPage(canvas.Current + 1)));
        head.MarginTop = 10;
        (none.MarginStart, none.MarginEnd) = (16, 12);
        (title.MarginStart, title.MarginEnd) = (16, 12);
        title.MarginBottom = 6;
        all = Parts.Down(0, title, Head("Sections", Parts.Icon("plus", "New section", window.AddSection)), tall, head, none, pages.Widget);
        // NOTE: as wide as two small pictures need, so that the panel stays the same when the pages become a list.
        all.SetSizeRequest(2 * (ThumbWide + ThumbRoom), -1);
        Widget = all;
        canvas.Moved += ShowHere;
        canvas.PagesChanged += Refresh;
        canvas.Edited += _ => refresh();
    }

    static Gtk.Box Head(string words, params Gtk.Widget[] buttons)
    {
        var name = Parts.Words(words, "quiet", "small");
        name.Hexpand = true;
        var head = Parts.Across(0, [name, .. buttons]);
        head.AddCssClass("head");
        return head;
    }

    void Go(Page page)
    {
        canvas.GoTo(page);
        canvas.Focus();
    }

    Listing<Page> List() => new(page => (Draw(page), true), page => Go(page), grid: !Store.Settings.PagesAsList);

    void ShowShape()
    {
        var isList = Store.Settings.PagesAsList;
        ((Gtk.Image)shape.Child!).SetFromIconName(isList ? "pixel-grid-symbolic" : "pixel-bullets-symbolic");
        shape.TooltipText = isList ? "Show as a grid" : "Show as a list";
    }

    /// <summary>Changes between small pictures of the pages and only their names.</summary>
    void ToggleShape()
    {
        Store.Settings.PagesAsList = !Store.Settings.PagesAsList;
        Store.SaveSettings();
        ShowShape();
        all.Remove(pages.Widget);
        thumbs.Clear();
        wanted.Clear();
        pages = List();
        all.Append(pages.Widget);
        here = null;
        Refresh();
    }

    void ToggleMarked()
    {
        onlyMarked = !onlyMarked;
        Refresh();
    }

    /// <summary>Shows the sections and pages anew, after some were added, renamed or removed.</summary>
    public void Refresh()
    {
        if (canvas.Section is not { } open)
            return;
        // NOTE: another section, or a page just added, would otherwise seem to be missing.
        if (listed.Section != open || listed.Pages < open.Pages.Count)
            onlyMarked = false;
        listed = (open, open.Pages.Count);
        marked.Look("on", onlyMarked);
        title.SetText(open.Notebook.Name);
        title.TooltipText = open.Notebook.Name;
        sections.Empty();
        foreach (var section in open.Notebook.Sections)
            sections.Append(Draw(section, section == open));
        var shown = open.Pages.Where(p => !onlyMarked || p.Leaf.Marked).ToList();
        none.Visible = onlyMarked && shown.Count == 0;
        pages.Set(shown);
        RefreshPages();
        ShowHere();
    }

    Gtk.Widget Draw(Section section, bool on)
    {
        var name = Parts.Words(section.Name);
        (name.Hexpand, name.Ellipsize) = (true, Pango.EllipsizeMode.End);
        var open = Gtk.Button.New();
        open.SetChild(Parts.Across(10, Palette.Dot(section.Colour), name, Parts.Words($"{section.Count}", "quiet", "small")));
        open.AddCssClass("line");
        open.Look("here", on);
        (open.Hexpand, open.TooltipText) = (true, section.Name);
        open.OnClicked += (_, _) => window.Open(section);
        open.Kept();

        var row = Parts.Across(0, open);
        row.RightClick(
            () => Widget,
            () =>
                [
                    Parts.Line("settings", "Properties", "", () => window.ChangeSection(section)),
                    Parts.Line("export", "Export", "", () => window.ExportSection(section)),
                    // NOTE: a notebook always has a section to write in.
                    .. section.Notebook.Sections.Count > 1 ? [Parts.Line("bin", "Delete", "", () => window.ThrowSection(section))] : Array.Empty<Gtk.Widget>(),
                ]
        );
        row.AddController(Drag(SectionMark + section.Id));
        AcceptDrops(
            row,
            (dropped, isAfter) =>
            {
                if (Dragged(dropped) is { } page && page.Section != section)
                    return () => canvas.MovePage(page, section, section.Count);
                if (section.Notebook.Sections.FirstOrDefault(s => SectionMark + s.Id == dropped) is not { } moved || moved == section)
                    return null;
                return () =>
                {
                    var order = section.Notebook.Sections.ToList();
                    var (from, to) = (order.IndexOf(moved), order.IndexOf(section) + (isAfter ? 1 : 0));
                    section.Notebook.Move(moved, from < to ? to - 1 : to);
                    Refresh();
                };
            },
            upright: true
        );
        return row;
    }

    Page? Dragged(string id) => canvas.Section?.Pages.FirstOrDefault(p => p.Id == id);

    static Gtk.DragSource Drag(string what, Func<Gdk.Paintable?>? picture = null)
    {
        var drag = Gtk.DragSource.New();
        drag.Actions = Gdk.DragAction.Move;
        drag.OnPrepare += (_, _) => Gdk.ContentProvider.NewForValue(new GObject.Value(what));
        drag.OnDragBegin += (_, _) =>
        {
            if (picture?.Invoke() is { } seen)
                drag.SetIcon(seen, ThumbWide / 2, ThumbWide / 2);
        };
        return drag.Kept();
    }

    /// <summary>Lets pages and sections be dropped on a row, and shows on which side of it they would go.</summary>
    /// <param name="act">Says what a drop does, or null if it does nothing.</param>
    /// <param name="upright">Whether the rows lie below each other.</param>
    static void AcceptDrops(Gtk.Widget row, Func<string, bool, Action?> act, bool upright)
    {
        var (before, after) = upright ? ("above", "below") : ("before", "after");
        var drop = Gtk.DropTarget.New(GObject.Type.String, Gdk.DragAction.Move);
        bool IsAfter(double x, double y) => upright ? y > row.GetHeight() / 2.0 : x > row.GetWidth() / 2.0;
        void Point(bool? isAfter)
        {
            row.Look(before, isAfter == false);
            row.Look(after, isAfter == true);
        }
        drop.OnMotion += (_, to) =>
        {
            Point(IsAfter(to.X, to.Y));
            return Gdk.DragAction.Move;
        };
        drop.OnLeave += (_, _) => Point(null);
        drop.OnDrop += (_, dropped) =>
        {
            Point(null);
            if (dropped.Value.GetString() is not { } what || act(what, IsAfter(dropped.X, dropped.Y)) is not { } move)
                return false;
            // NOTE: later, because this row is replaced while its own drop is still being handled.
            Parts.Later(0, move);
            return true;
        };
        row.AddController(drop.Kept());
    }

    Gtk.Widget Draw(Page page)
    {
        var isList = Store.Settings.PagesAsList;
        var name = Parts.Words("", isList ? "plain" : "small");
        (name.Ellipsize, name.Hexpand, name.WidthChars, name.MaxWidthChars) = (Pango.EllipsizeMode.End, true, 6, 6);
        var mark = Parts.Picture("bookmark");
        mark.AddCssClass("accent");
        Gtk.Picture? picture = null;
        Gtk.Box row;
        if (isList)
        {
            row = Parts.Across(6, name, mark);
            row.AddCssClass("page-line");
        }
        else
        {
            picture = Gtk.Picture.New();
            (picture.CanShrink, picture.ContentFit) = (true, Gtk.ContentFit.Fill);
            picture.AddCssClass("thumb");
            picture.Halign = Gtk.Align.Center;
            var under = Parts.Across(2, mark, name);
            under.AddCssClass("page-name");
            row = Parts.Down(4, picture, under);
        }
        var section = page.Section;
        row.TooltipText = page.Leaf.Name is { Length: > 0 } called ? called : $"Page {section.IndexOf(page) + 1}";
        thumbs[page] = new(page, row, picture, name, mark);
        Show(thumbs[page]);
        row.Look("here", page == here);
        row.RightClick(
            () => Widget,
            () =>
                [
                    Parts.Line("rename", "Rename", "", () => window.RenamePage(page)),
                    Parts.Line("bookmark", page.Leaf.Marked ? "Remove the bookmark" : "Bookmark", "", () => canvas.Mark(page)),
                    Parts.Line("duplicate", "Duplicate", "", () => canvas.DuplicatePage(page)),
                    Parts.Line("section", "Move", "", () => window.MovePage(page)),
                    Parts.Line("bin", "Delete", "", () => window.DeletePage(page)),
                ]
        );
        row.AddController(Drag(page.Id, () => picture?.GetPaintable()));
        AcceptDrops(
            row,
            (dropped, isAfter) =>
                Dragged(dropped) is { } moved && moved != page ? () => canvas.MovePage(moved, section, section.IndexOf(page) + (isAfter ? 1 : 0)) : null,
            upright: isList
        );
        return row;
    }

    void RefreshPages()
    {
        if (canvas.Section is not { } open)
            return;
        foreach (var gone in thumbs.Keys.Where(p => p.Section != open || !open.Pages.Contains(p)).ToList())
            thumbs.Remove(gone);
        foreach (var thumb in thumbs.Values)
            Show(thumb);
    }

    /// <summary>Brings the words under a picture up to date, and asks for a new picture if the page has changed.</summary>
    void Show(Thumb thumb)
    {
        var (leaf, number) = (thumb.Page.Leaf, thumb.Page.Section.IndexOf(thumb.Page) + 1);
        thumb.Name.SetText(leaf.Name == "" ? $"{number}" : $"{number}  {leaf.Name}");
        thumb.Mark.Visible = leaf.Marked;
        if (thumb.Picture is null)
            return;
        var tall = Math.Min(ThumbTallest, ThumbWide * leaf.Paper.Height / leaf.Paper.Width);
        thumb.Picture.SetSizeRequest(ThumbWide, (int)tall);
        if (ReferenceEquals(thumb.Drawn, leaf) || !thumb.Row.IsAncestor(Widget) && thumb.Drawn is not null || wanted.Contains(thumb.Page))
            return;
        wanted.Add(thumb.Page);
        if (wanted.Count == 1)
            Parts.Go(DrawWanted, _ => { });
    }

    /// <summary>Draws the asked for pictures one by one, so that the window stays quick.</summary>
    async Task DrawWanted()
    {
        const int BetweenMs = 6;
        while (wanted.Count > 0)
        {
            await Task.Delay(BetweenMs);
            var page = wanted[0];
            await page.LoadAsync();
            if (canvas.IsBusy)
                continue;
            wanted.RemoveAt(0);
            if (!thumbs.TryGetValue(page, out var thumb) || page.Section != canvas.Section)
                continue;
            using var small = PageArt.Small(page, ThumbWide, Widget.GetScaleFactor(), ThumbTallest);
            thumb.Picture?.SetPaintable(Canvas.ToTexture(small));
            thumb.Drawn = page.Leaf;
        }
    }

    void ShowHere()
    {
        var now = canvas.CurrentPage;
        if (now == here)
            return;
        if (here is not null && thumbs.TryGetValue(here, out var old))
            old.Row.RemoveCssClass("here");
        here = now;
        if (now is null)
            return;
        if (thumbs.TryGetValue(now, out var thumb))
            thumb.Row.AddCssClass("here");
        if (!onlyMarked && canvas.Section!.IndexOf(now) is >= 0 and var at)
            pages.Show(at);
    }
}
