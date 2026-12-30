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
    const int ThumbWide = 100,
        ThumbTallest = 150,
        TallestSections = 260;

    /// <summary>A small picture of a page on the panel, and what the page was when it was drawn.</summary>
    sealed class Thumb(Page page, Gtk.Widget row, Gtk.Picture picture, Gtk.Label name, Gtk.Image mark)
    {
        public Page Page => page;
        public Gtk.Widget Row => row;
        public Gtk.Picture Picture => picture;
        public Gtk.Label Name => name;
        public Gtk.Image Mark => mark;
        public Leaf? Drawn { get; set; }
    }

    readonly Canvas canvas;
    readonly INotebookCommands window;
    readonly Gtk.Label title = Parts.Words("", "title");
    readonly Gtk.Box sections = Parts.Down(0);
    readonly Gtk.Button marked;
    readonly Gtk.Label none = Parts.Wrapped("No page has a bookmark. Ctrl+D adds one.", "quiet", "small");
    readonly Listing<Page> pages;
    readonly Dictionary<Page, Thumb> thumbs = [];
    readonly List<Page> wanted = [];
    readonly Action refresh;

    Page? here;
    bool onlyMarked;
    (Section? Section, int Pages) listed;

    public Gtk.Widget Widget { get; }

    public SidePanel(Canvas canvas, INotebookCommands window)
    {
        (this.canvas, this.window) = (canvas, window);
        title.Ellipsize = Pango.EllipsizeMode.End;
        pages = new(page => (Draw(page), true), page => Go(page), grid: true);
        marked = Parts.Icon("bookmark", "Only pages with a bookmark", ToggleMarked);
        refresh = Parts.Calm(400, RefreshPages);

        var tall = Parts.Scrolled(sections, TallestSections);
        (tall.Vexpand, tall.MarginStart, tall.MarginEnd) = (false, 4, 8);
        var head = Head("Pages", marked, Parts.Icon("addpage", "New page (Ctrl+N)", () => canvas.AddPage(canvas.Current + 1)));
        head.MarginTop = 10;
        (none.MarginStart, none.MarginEnd) = (16, 12);
        (title.MarginStart, title.MarginEnd) = (16, 12);
        title.MarginBottom = 6;
        Widget = Parts.Down(0, title, Head("Sections", Parts.Icon("plus", "New section", window.AddSection)), tall, head, none, pages.Widget);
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

        var all = section.Notebook.Sections;
        var at = all.ToList().IndexOf(section);
        void Move(int to)
        {
            section.Notebook.Move(section, to);
            Refresh();
        }
        var lines = new List<Gtk.Widget>
        {
            Parts.Line("rename", "Name and colour", "", () => window.ChangeSection(section)),
            Parts.Line("export", "Export", "", () => window.ExportSection(section)),
        };
        if (at > 0)
            lines.Add(Parts.Line("up", "Move up", "", () => Move(at - 1)));
        if (at < all.Count - 1)
            lines.Add(Parts.Line("down", "Move down", "", () => Move(at + 1)));
        if (all.Count > 1)
            lines.Add(Parts.Line("bin", "Throw away", "", () => window.ThrowSection(section)));
        var row = Parts.Across(0, open, Parts.MenuIcon("more", "More", Parts.Menu([.. lines])));
        row.AddCssClass("small-icons");

        var drop = Gtk.DropTarget.New(GObject.Type.String, Gdk.DragAction.Move);
        drop.OnDrop += (_, dropped) =>
        {
            if (Dragged(dropped.Value) is not { } page || page.Section == section)
                return false;
            // NOTE: later, because this row is replaced while its own drop is still being handled.
            Parts.Later(0, () => canvas.MovePage(page, section, section.Count));
            return true;
        };
        row.AddController(drop.Kept());
        return row;
    }

    Page? Dragged(GObject.Value value) => value.GetString() is { } id ? canvas.Section?.Pages.FirstOrDefault(p => p.Id == id) : null;

    Gtk.Widget Draw(Page page)
    {
        var picture = Gtk.Picture.New();
        (picture.CanShrink, picture.ContentFit) = (true, Gtk.ContentFit.Fill);
        picture.AddCssClass("thumb");
        picture.Halign = Gtk.Align.Center;
        var name = Parts.Words("", "small");
        (name.Ellipsize, name.Hexpand, name.WidthChars, name.MaxWidthChars) = (Pango.EllipsizeMode.End, true, 6, 6);
        var mark = Parts.Picture("bookmark");
        mark.AddCssClass("accent");
        var section = page.Section;
        var at = section.IndexOf(page);
        var menu = Parts.Menu(
            Parts.Line("rename", "Name", "", () => window.RenamePage(page)),
            Parts.Line("bookmark", page.Leaf.Marked ? "Remove the bookmark" : "Bookmark", "", () => canvas.Mark(page)),
            Parts.Line("duplicate", "Duplicate", "", () => canvas.DuplicatePage(page)),
            Parts.Line("up", "Move up", "", () => canvas.MovePage(page, section, Math.Max(0, section.IndexOf(page) - 1))),
            Parts.Line("down", "Move down", "", () => canvas.MovePage(page, section, section.IndexOf(page) + 2)),
            Parts.Line("section", "Move to another section", "", () => window.MovePage(page)),
            Parts.Line("bin", "Throw away", "", () => window.DeletePage(page))
        );
        var under = Parts.Across(2, mark, name, Parts.MenuIcon("more", "More", menu));
        under.AddCssClass("small-icons");
        var row = Parts.Down(4, picture, under);
        row.TooltipText = page.Leaf.Name is { Length: > 0 } called ? called : $"Page {at + 1}";
        thumbs[page] = new(page, row, picture, name, mark);
        Show(thumbs[page]);
        row.Look("here", page == here);

        var drag = Gtk.DragSource.New();
        drag.Actions = Gdk.DragAction.Move;
        drag.OnPrepare += (_, _) => Gdk.ContentProvider.NewForValue(new GObject.Value(page.Id));
        drag.OnDragBegin += (_, _) =>
        {
            if (picture.GetPaintable() is { } seen)
                drag.SetIcon(seen, ThumbWide / 2, ThumbWide / 2);
        };
        row.AddController(drag.Kept());
        var drop = Gtk.DropTarget.New(GObject.Type.String, Gdk.DragAction.Move);
        // NOTE: a page let go on the left half of another goes before it, and on the right half after it.
        bool IsAfter(double x) => x > row.GetWidth() / 2.0;
        void Point(double? x)
        {
            row.Look("before", x is { } left && !IsAfter(left));
            row.Look("after", x is { } right && IsAfter(right));
        }
        drop.OnMotion += (_, to) =>
        {
            Point(to.X);
            return Gdk.DragAction.Move;
        };
        drop.OnLeave += (_, _) => Point(null);
        drop.OnDrop += (_, dropped) =>
        {
            Point(null);
            if (Dragged(dropped.Value) is not { } moved || moved == page)
                return false;
            var to = section.IndexOf(page) + (IsAfter(dropped.X) ? 1 : 0);
            Parts.Later(0, () => canvas.MovePage(moved, section, to));
            return true;
        };
        row.AddController(drop.Kept());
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
            thumb.Picture.SetPaintable(Canvas.ToTexture(small));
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
