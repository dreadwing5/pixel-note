using PixelNote.Data;
using PixelNote.Draw;
using PixelNote.Notes;
using PixelNote.Ui.Pixel;

namespace PixelNote.Ui;

/// <summary>What the shelf can ask of the window.</summary>
interface IShelfCommands
{
    void Open(Notebook notebook);
    void NewNotebook();
    void ChangeNotebook(Notebook notebook);
    void ExportNotebook(Notebook notebook);
    void ThrowNotebook(Notebook notebook);
    void ShowBin();
}

/// <summary>The home of the app: the cat's rooftop or room, and under it the field to find words and the notebooks.</summary>
sealed class ShelfView
{
    const int Column = 804,
        CoverWide = 132,
        CoverHigh = 176,
        BannerScale = 4,
        TallestHits = 520;

    readonly Gtk.FlowBox shelf = Gtk.FlowBox.New();
    readonly Gtk.Window window;
    readonly IShelfCommands commands;
    readonly CatMind mind = new();
    Scene scene = Scene.For(Theme.Now);
    int frame;

    public Gtk.Widget Widget { get; }

    public ShelfView(Gtk.Window window, IShelfCommands commands, Finder finder)
    {
        (this.window, this.commands) = (window, commands);
        (shelf.SelectionMode, shelf.ColumnSpacing, shelf.RowSpacing, shelf.MinChildrenPerLine, shelf.MaxChildrenPerLine) = (
            Gtk.SelectionMode.None,
            28,
            28,
            2,
            5
        );
        (shelf.Halign, shelf.MarginTop) = (Gtk.Align.Start, 28);
        shelf.AddCssClass("shelf");

        finder.Widget.Hexpand = true;
        var bin = Parts.Icon("bin", "Bin", commands.ShowBin);
        bin.Valign = Gtk.Align.Start;
        var find = Parts.Across(8, finder.Widget, bin);
        find.MarginTop = 24;
        // NOTE: the list of found pages scrolls by itself, inside a column that scrolls as well, so it needs a height.
        finder.Changed += () =>
        {
            shelf.Visible = finder.Words == "";
            finder.Widget.SetSizeRequest(-1, finder.Words == "" ? -1 : TallestHits);
        };
        var column = Parts.Down(0, Banner(), find, shelf);
        (column.MarginTop, column.MarginBottom, column.MarginStart, column.MarginEnd) = (8, 32, 32, 32);
        var clamp = Adw.Clamp.New();
        (clamp.MaximumSize, clamp.TighteningThreshold, clamp.Child) = (Column + 64, Column + 64, column);
        var scroller = Parts.Scrolled(clamp);
        scroller.AddCssClass("list");
        Widget = scroller;
        Theme.Changed += () => scene = Scene.For(Theme.Now);
        Refresh();
    }

    Gtk.Widget Banner()
    {
        var motion = new Motion(BannerScale, () =>
        {
            mind.Step();
            return scene.Draw(frame++, mind.Pose(false));
        });
        var picture = motion.Widget;
        picture.AddCssClass("banner");
        picture.Overflow = Gtk.Overflow.Hidden;
        (picture.ContentFit, picture.TooltipText) = (Gtk.ContentFit.Contain, "Pet the cat");
        picture.SetSizeRequest(-1, Scene.Height * BannerScale);
        var click = Gtk.GestureClick.New();
        click.OnPressed += (_, at) =>
        {
            var (x, y) = (at.X * Scene.Width / picture.GetWidth(), at.Y * Scene.Height / picture.GetHeight());
            if (x >= Scene.CatX && x < Scene.CatX + Cat.Width && y >= scene.CatY && y < scene.CatY + Cat.Height)
                mind.Pet();
        };
        picture.AddController(click);
        return picture;
    }

    /// <summary>Gives the keyboard to the notebook that was used last.</summary>
    public void Focus() => shelf.ChildFocus(Gtk.DirectionType.TabForward);

    static DateTime LastOpened(Notebook notebook) => Store.Settings.Places.GetValueOrDefault(notebook.Id)?.Opened ?? notebook.Created;

    /// <summary>Shows the notebooks as they are now, the one used last first.</summary>
    public void Refresh()
    {
        shelf.RemoveAll();
        foreach (var notebook in Library.Notebooks.OrderByDescending(LastOpened))
            shelf.Append(Draw(notebook));
        var more = Gtk.Button.New();
        more.SetChild(Parts.Picture("plus"));
        more.AddCssClass("add");
        (more.TooltipText, more.Valign, more.Halign) = ("New notebook (Ctrl+Shift+N)", Gtk.Align.Start, Gtk.Align.Start);
        more.OnClicked += (_, _) => commands.NewNotebook();
        shelf.Append(more.Kept());
        for (var child = shelf.GetFirstChild(); child is not null; child = child.GetNextSibling())
            child.Focusable = false;
    }

    Gtk.Widget Draw(Notebook notebook)
    {
        var name = Parts.Wrapped(notebook.Name, "plate");
        (name.Lines, name.Ellipsize, name.Justify, name.Xalign) = (4, Pango.EllipsizeMode.End, Gtk.Justification.Center, 0.5f);
        (name.Halign, name.Valign, name.MarginTop, name.MarginStart, name.MarginEnd) = (Gtk.Align.Fill, Gtk.Align.Start, 30, 30, 14);
        var front = Gtk.Overlay.New();
        front.SetChild(Cover(notebook.Colour));
        front.AddOverlay(name);
        var cover = Gtk.Button.New();
        cover.SetChild(front);
        cover.AddCssClass("cover");
        (cover.TooltipText, cover.Halign) = ($"Open {notebook.Name}", Gtk.Align.Start);
        cover.OnClicked += (_, _) => commands.Open(notebook);
        cover.Kept();

        var status = Parts.Wrapped(When.Say(LastOpened(notebook)), "quiet", "small");
        (status.Hexpand, status.MarginStart, status.MarginTop) = (true, 4, 4);
        var folder = Parts.Line("folder", "Show in folder", "", () =>
            Gtk.FileLauncher.New(Gio.FileHelper.NewForPath(notebook.Folder)).OpenContainingFolderAsync(window)
        );
        var menu = Parts.MenuIcon(
            "more",
            "More",
            Parts.Menu(
                Parts.Line("rename", "Name and colour", "", () => commands.ChangeNotebook(notebook)),
                Parts.Line("export", "Export", "", () => commands.ExportNotebook(notebook)),
                folder,
                Parts.Line("bin", "Throw away", "", () => commands.ThrowNotebook(notebook))
            )
        );
        menu.Valign = Gtk.Align.Start;
        var line = Parts.Across(0, status, menu);
        line.MarginTop = 8;
        var card = Parts.Down(0, cover, line);
        card.SetSizeRequest(CoverWide + 8, -1);
        card.Valign = Gtk.Align.Start;
        return card;
    }

    /// <summary>The front of an exercise book in pixels: a darker spine with stitches, and a lighter edge.</summary>
    static Gtk.DrawingArea Cover(uint colour)
    {
        const int Pixel = 4,
            Spine = 4;
        var area = Gtk.DrawingArea.New();
        (area.ContentWidth, area.ContentHeight) = (CoverWide, CoverHigh);
        area.SetDrawFunc(
            (_, on, width, height) =>
            {
                void Block(uint tone, int x, int y, int wide, int high)
                {
                    on.Colour(tone);
                    on.Rectangle(x * Pixel, y * Pixel, wide * Pixel, high * Pixel);
                    on.Fill();
                }
                on.Antialias = Cairo.Antialias.None;
                var (wide, high) = (width / Pixel, height / Pixel);
                Block(colour, 0, 0, wide, high);
                Block(Tone.Mix(colour, 0xffffff, 0.18), Spine, 0, wide - Spine, 1);
                Block(Tone.Mix(colour, 0x000000, 0.18), Spine, high - 1, wide - Spine, 1);
                Block(Tone.Mix(colour, 0x000000, 0.28), 0, 0, Spine, high);
                for (var y = 3; y < high - 2; y += 4)
                    Block(Tone.Mix(colour, 0xffffff, 0.45), Spine / 2, y, 1, 2);
            }
        );
        return area;
    }
}
