using PixelNote.Notes;

namespace PixelNote.Ui;

/// <summary>What the bars and menus can ask of the window.</summary>
interface ICommands
{
    void AddPicture();
    void AddTable(int rows, int columns);
    void AddPage();
    void ShowPaper();
    void MarkPage();
    void DuplicatePage();
    void DeletePage();
    void Export();
    void Print();
    void Find();
    void FullScreen();
    void ShowKeys();
}

/// <summary>The bar over the page: where you are, the tools, and what can be added. It is also what moves the window.</summary>
sealed class TopBar
{
    static readonly (Tool Tool, string Icon, string Tip)[] Tools =
    [
        (Tool.Select, "lasso", "Select and move (S)"),
        (Tool.Pan, "pan", "Move the page (H)"),
        (Tool.Pen, "draw", "Write and draw (D)"),
        (Tool.Marker, "highlight", "Highlight (M)"),
        (Tool.Shape, "shapes", "Shapes (G)"),
        (Tool.Text, "text", "Type (T)"),
        (Tool.Erase, "erase", "Erase (E)"),
    ];

    const int TitleChars = 18;

    readonly Canvas canvas;
    readonly Gtk.Label title = Parts.Words("", "serif"),
        number = Parts.Words("", "quiet", "small"),
        scale = Parts.Words("", "quiet", "small");
    readonly Gtk.Button rename = Gtk.Button.New();
    readonly Gtk.Entry entry = Gtk.Entry.New();
    readonly Gtk.Box place,
        tools = Parts.Across(2),
        end;
    readonly Gtk.Button mark;
    readonly Dictionary<Tool, Gtk.Button> buttons = [];
    readonly Gtk.WindowHandle handle = Gtk.WindowHandle.New();

    /// <summary>The page that is being renamed in the bar.</summary>
    Page? named;

    public Gtk.Widget Widget => handle;
    public bool IsRenaming => named is not null;

    public TopBar(Canvas canvas, ICommands window)
    {
        this.canvas = canvas;
        (title.Ellipsize, title.MaxWidthChars) = (Pango.EllipsizeMode.End, TitleChars);
        rename.SetChild(title);
        rename.AddCssClass("title-button");
        (rename.Valign, rename.FocusOnClick) = (Gtk.Align.Center, false);
        rename.OnClicked += (_, _) => Rename();
        (entry.Valign, entry.Visible, entry.MaxWidthChars, entry.WidthChars) = (Gtk.Align.Center, false, TitleChars, TitleChars);
        entry.OnActivate += (_, _) => EndRename(keep: true);
        var focus = Gtk.EventControllerFocus.New();
        focus.OnLeave += (_, _) => EndRename(keep: true);
        entry.AddController(focus);
        place = Parts.Across(6, rename, entry, number);
        place.MarginStart = 8;
        foreach (var (tool, icon, tip) in Tools)
            tools.Append(buttons[tool] = Parts.Icon(icon, tip, () => canvas.Use(tool)));

        (scale.Hexpand, scale.Halign) = (true, Gtk.Align.Center);
        var zoom = Parts.Across(
            0,
            Parts.Icon("minus", "Zoom out (Ctrl+-)", () => canvas.ZoomBy(-1)),
            scale,
            Parts.Icon("plus", "Zoom in (Ctrl++)", () => canvas.ZoomBy(1))
        );
        mark = Parts.Line("bookmark", "Bookmark", "Ctrl+D", window.MarkPage);
        var menu = Parts.Menu(
            zoom,
            Parts.Line("fit", "Fit width", "Ctrl+0", canvas.FitWidth),
            mark,
            Parts.Line("duplicate", "Duplicate", "", window.DuplicatePage),
            Parts.Line("bin", "Delete", "Ctrl+Backspace", window.DeletePage),
            Parts.Line("export", "Export", "Ctrl+E", window.Export),
            Parts.Line("print", "Print", "Ctrl+P", window.Print),
            Parts.Line("full", "Full screen", "F11", window.FullScreen),
            Parts.Line("keys", "Keyboard shortcuts", "F1", window.ShowKeys)
        );
        end = Parts.Across(
            2,
            Parts.Icon("picture", "Add a picture (Ctrl+Shift+I)", window.AddPicture),
            Parts.MenuIcon("table", "Add a table", TableMenu(window.AddTable)),
            Parts.Icon("paper", "Paper: size, colour and lines", window.ShowPaper),
            Parts.MenuIcon("more", "More", menu)
        );

        var bar = Gtk.CenterBox.New();
        bar.AddCssClass("bar");
        bar.StartWidget = Parts.Across(0, Gtk.WindowControls.New(Gtk.PackType.Start), place);
        bar.CenterWidget = tools;
        bar.EndWidget = Parts.Across(4, end, Gtk.WindowControls.New(Gtk.PackType.End));
        handle.SetChild(bar);

        canvas.Moved += ShowPage;
        canvas.PagesChanged += ShowPage;
        canvas.Zoomed += () => scale.SetText($"{Math.Round(canvas.Zoom * 72 / 96 * 100)}%");
        canvas.ToolChanged += ShowTool;
        ShowTool();
    }

    /// <summary>A field of squares: the one that is clicked says how large the table gets.</summary>
    static Gtk.Popover TableMenu(Action<int, int> add)
    {
        const int Most = 8,
            Side = 24;
        var menu = Gtk.Popover.New();
        menu.HasArrow = false;
        menu.AddCssClass("menu");
        var words = Parts.Words("Choose a size", "quiet", "small");
        words.Halign = Gtk.Align.Center;
        var squares = Gtk.Grid.New();
        var all = new Gtk.Button[Most, Most];
        void Light(int rows, int columns)
        {
            for (var r = 0; r < Most; r++)
            for (var c = 0; c < Most; c++)
                all[r, c].Look("on", r < rows && c < columns);
            words.SetText(rows == 0 ? "Choose a size" : $"{rows} rows, {columns} columns");
        }
        for (var r = 0; r < Most; r++)
        for (var c = 0; c < Most; c++)
        {
            var (rows, columns) = (r + 1, c + 1);
            var square = all[r, c] = Gtk.Button.New();
            square.AddCssClass("cell");
            square.SetSizeRequest(Side, Side);
            square.TooltipText = $"{rows} rows, {columns} columns";
            var motion = Gtk.EventControllerMotion.New();
            motion.OnEnter += (_, _) => Light(rows, columns);
            square.AddController(motion);
            square.OnClicked += (_, _) =>
            {
                menu.Popdown();
                add(rows, columns);
            };
            squares.Attach(square, c, r, 1, 1);
        }
        menu.OnShow += (_, _) => Light(0, 0);
        menu.SetChild(Parts.Down(6, squares, words));
        return menu;
    }

    /// <summary>Shows the bar for a notebook, or only the window's buttons for the shelf.</summary>
    public void Use(bool notebook)
    {
        place.Visible = tools.Visible = end.Visible = notebook;
        handle.GetFirstChild()!.Look("clear", !notebook);
        ShowPage();
    }

    public void ShowPage()
    {
        if (canvas.Section is not { } section || canvas.CurrentPage is not { } page)
            return;
        if (named is not null && named != page)
            EndRename(keep: true);
        title.SetText(page.Leaf.Name is { Length: > 0 } name ? name : "Untitled");
        title.Look("quiet", page.Leaf.Name == "");
        rename.TooltipText = "Rename (F2)";
        number.TooltipText = $"{section.Notebook.Name} / {section.Name}";
        number.SetText($"{canvas.Current + 1} / {section.Pages.Count}");
        mark.Say("bookmark", page.Leaf.Marked ? "Remove the bookmark" : "Bookmark");
    }

    /// <summary>Lets the user change the title of the page right where it stands.</summary>
    public void Rename()
    {
        if (canvas.CurrentPage is not { CanChange: true } page || IsRenaming)
            return;
        canvas.FinishTyping();
        named = page;
        entry.SetText(page.Leaf.Title);
        entry.PlaceholderText = page.Leaf.Name is { Length: > 0 } name ? name : "Untitled";
        (rename.Visible, entry.Visible) = (false, true);
        entry.GrabFocus();
        entry.SelectRegion(0, -1);
    }

    public void EndRename(bool keep)
    {
        if (named is not { } page)
            return;
        // NOTE: let go of first, because hiding the field takes the keyboard from it, which ends up here again.
        named = null;
        var name = entry.GetText().Trim();
        (rename.Visible, entry.Visible) = (true, false);
        if (keep && name != page.Leaf.Title)
            canvas.SetTitle(page, name);
        if (canvas.Section is not null)
            canvas.Focus();
    }

    void ShowTool()
    {
        foreach (var (tool, button) in buttons)
            button.Look("on", tool == canvas.Tool);
    }
}
