using PixelNote.Data;
using PixelNote.Draw;
using PixelNote.Notes;

namespace PixelNote.Ui;

/// <summary>The colours, sizes and kinds of the tool in hand, with undo and redo. It goes away when it is not used and comes back with a click on the tool. While text is typed it stays.</summary>
sealed class ToolStrip
{
    const double ThickestSample = 12;
    const uint StayMs = 4000;

    static readonly (PenKind Kind, string Icon, string Tip)[] Pens =
    [
        (PenKind.Fountain, "fountain", "Fountain pen: thicker when it is pressed"),
        (PenKind.Ball, "ball", "Ball pen: always the same"),
        (PenKind.Pencil, "pencil", "Pencil"),
    ];
    static readonly (ShapeKind Kind, string Icon, string Tip)[] Shapes =
    [
        (ShapeKind.Line, "line", "Line"),
        (ShapeKind.Arrow, "arrow", "Arrow"),
        (ShapeKind.Square, "square", "Rectangle (Shift: square)"),
        (ShapeKind.Round, "round", "Ellipse (Shift: circle)"),
        (ShapeKind.Triangle, "triangle", "Triangle"),
    ];
    static readonly (LineKind Kind, string Name)[] Kinds =
    [
        (LineKind.Title, "Title"),
        (LineKind.Heading, "Heading"),
        (LineKind.Subheading, "Subheading"),
        (LineKind.Text, "Text"),
    ];
    static readonly (Side Side, string Icon, string Name)[] Sides =
    [
        (Side.Left, "left", "Left"),
        (Side.Centre, "centre", "Centre"),
        (Side.Right, "right", "Right"),
    ];

    readonly Canvas canvas;
    readonly Gtk.Window window;
    readonly Gtk.Box options = Parts.Across(0);
    readonly Gtk.Button undo,
        redo;

    object? drawn;
    uint leaving;
    bool pointedAt;

    public Gtk.Widget Widget { get; }

    public ToolStrip(Canvas canvas, Gtk.Window window)
    {
        (this.canvas, this.window) = (canvas, window);
        undo = Parts.Icon("undo", "Undo (Ctrl+Z)", canvas.Undo);
        redo = Parts.Icon("redo", "Redo (Ctrl+Y)", canvas.Redo);
        var strip = Parts.Across(0, options, undo, redo);
        // NOTE: in a narrow window the strip scrolls sideways instead of being cut off.
        var scroller = Gtk.ScrolledWindow.New();
        (scroller.HscrollbarPolicy, scroller.VscrollbarPolicy, scroller.PropagateNaturalWidth) = (Gtk.PolicyType.External, Gtk.PolicyType.Never, true);
        scroller.SetChild(strip);
        scroller.AddCssClass("float");
        scroller.AddCssClass("strip");
        scroller.Halign = Gtk.Align.Center;
        Widget = scroller;
        var motion = Gtk.EventControllerMotion.New();
        motion.OnEnter += (_, _) => Point(true);
        motion.OnLeave += (_, _) => Point(false);
        Widget.AddController(motion);
        canvas.ToolChanged += () =>
        {
            Widget.Visible = true;
            Refresh();
        };
        canvas.TypingChanged += Refresh;
        canvas.PickChanged += Refresh;
        canvas.Edited += _ => RefreshUndo();
        canvas.PagesChanged += RefreshUndo;
        Refresh();
    }

    void Point(bool on)
    {
        pointedAt = on;
        Stay();
    }

    /// <summary>Starts the time after which it goes away, if the user wants that.</summary>
    void Stay()
    {
        if (leaving != 0)
            GLib.Functions.SourceRemove(leaving);
        leaving = 0;
        if (!Widget.Visible || pointedAt || canvas.IsTyping || !Store.Settings.HideTools)
            return;
        leaving = Parts.Later(StayMs, () =>
        {
            leaving = 0;
            Widget.Visible = false;
        });
    }

    void Refresh()
    {
        var now = Store.Settings;
        RefreshUndo();
        var isText = canvas.IsTyping || canvas.Tool == Tool.Select && canvas.Pick is { Ink: [], Items: [TextItem] };
        if (canvas.Tool is Tool.Select or Tool.Pan && !isText)
        {
            Widget.Visible = pointedAt = false;
            return;
        }
        // NOTE: drawn anew only when it would look different, as this runs with every letter.
        object wanted = canvas.Tool switch
        {
            Tool.Pen => (now.Pen, now.Of(now.Pen).Colour, now.Of(now.Pen).Width, now.PenCursor),
            Tool.Marker => (now.Of(PenKind.Marker).Colour, now.Of(PenKind.Marker).Width, now.StraightMarker, now.PenCursor),
            Tool.Shape => (now.Shape, now.ShapeColour, now.ShapeWidth, now.PenCursor),
            Tool.Erase => (now.EraseWhole, now.EraserSize),
            _ => (canvas.LookNow, canvas.KindNow, canvas.SideNow, canvas.IsTyping, canvas.IsInTable),
        };
        if (isText)
            Widget.Visible = true;
        if (!wanted.Equals(drawn))
        {
            drawn = wanted;
            options.Empty();
            Fill(now);
        }
        Stay();
    }

    void Fill(Settings now)
    {
        switch (canvas.IsTyping || canvas.Tool == Tool.Select ? Tool.Text : canvas.Tool)
        {
            case Tool.Pen:
                foreach (var (kind, icon, tip) in Pens)
                    options.Append(Option(icon, tip, kind == now.Pen, () => now.Pen = kind));
                Line();
                var pen = now.Of(now.Pen);
                Colours(Palette.Inks, pen.Colour, colour => pen.Colour = colour);
                Line();
                Widths(Palette.PenWidths, pen.Width, width => pen.Width = width);
                Line();
                Cursor(now);
                break;
            case Tool.Marker:
                var marker = now.Of(PenKind.Marker);
                Colours(Palette.Markers, marker.Colour, colour => marker.Colour = colour);
                Line();
                Widths(Palette.MarkerWidths, marker.Width, width => marker.Width = width);
                Line();
                options.Append(Option("straight", "Straight lines", now.StraightMarker, () => now.StraightMarker = !now.StraightMarker));
                Cursor(now);
                break;
            case Tool.Shape:
                foreach (var (kind, icon, tip) in Shapes)
                    options.Append(Option(icon, tip, kind == now.Shape, () => now.Shape = kind));
                Line();
                Colours(Palette.Inks, now.ShapeColour, colour => now.ShapeColour = colour);
                Line();
                Widths(Palette.PenWidths, now.ShapeWidth, width => now.ShapeWidth = width);
                Line();
                Cursor(now);
                break;
            case Tool.Erase:
                options.Append(Option("whole", "Whole strokes", now.EraseWhole, () => now.EraseWhole = true));
                options.Append(Option("part", "Only what it touches", !now.EraseWhole, () => now.EraseWhole = false));
                Line();
                Widths(Palette.EraserSizes, now.EraserSize, size => now.EraserSize = size);
                break;
            case Tool.Text:
                FillText();
                break;
        }
        Line();
    }

    /// <summary>Lets the mouse stay an arrow while it draws.</summary>
    void Cursor(Settings now)
    {
        var isArrow = now.PenCursor == PenCursor.Arrow;
        options.Append(Option("select", "Arrow instead of a crosshair", isArrow, () => now.PenCursor = isArrow ? PenCursor.Cross : PenCursor.Arrow));
    }

    void Line()
    {
        var line = Gtk.Separator.New(Gtk.Orientation.Vertical);
        line.AddCssClass("between");
        options.Append(line);
    }

    void RefreshUndo() => (undo.Sensitive, redo.Sensitive) = (canvas.CanUndo, canvas.CanRedo);

    void Set(Action choose)
    {
        choose();
        Store.SaveSettings();
        Refresh();
        canvas.Focus();
    }

    void Colours((uint Colour, string Name)[] all, uint chosen, Action<uint> choose)
    {
        foreach (var (colour, name) in all.Any(c => c.Colour == chosen) ? all : [.. all, (chosen, "Your own")])
            options.Append(Palette.Square(colour, name, colour == chosen, () => Set(() => choose(colour))));
        options.Append(Parts.Icon("colours", "Another colour", () => Parts.Go(() => PickOther(chosen, choose), _ => { })));
    }

    async Task PickOther(uint now, Action<uint> choose)
    {
        if (await Palette.Pick(window, now) is { } colour)
            Set(() => choose(colour));
    }

    Gtk.Button Option(string icon, string tip, bool on, Action choose)
    {
        var button = Parts.Icon(icon, tip, () => Set(choose));
        button.Look("on", on);
        return button;
    }

    void Widths(double[] all, double chosen, Action<double> choose)
    {
        for (var n = 0; n < all.Length; n++)
        {
            var width = all[n];
            var sample = Parts.Across(0);
            (sample.Halign, sample.Valign) = (Gtk.Align.Center, Gtk.Align.Center);
            sample.SetSizeRequest(-1, (int)(2 + (ThickestSample - 2) * n / (all.Length - 1)));
            var button = Option(
                "select",
                n == 0 ? "Thin"
                    : n == all.Length - 1 ? "Thick"
                    : "Medium",
                width == chosen,
                () => choose(width)
            );
            button.SetChild(sample);
            button.AddCssClass("stroke");
            options.Append(button);
        }
    }

    void FillText()
    {
        var (look, kind, side) = (canvas.LookNow, canvas.KindNow, canvas.SideNow);
        if (canvas.IsTyping)
            options.Append(
                Parts.Choice(
                    Kinds.FirstOrDefault(k => k.Kind == kind).Name ?? "Text",
                    "Heading or text",
                    Parts.Menu([.. Kinds.Select(k => Parts.Tick(k.Name, k.Kind == kind, () => canvas.OnLines(t => t.SetKind(k.Kind))))])
                )
            );
        options.Append(Parts.Choice(Fonts.Name(look.Font), "Font", FontMenu.New(look.Font, font => canvas.Restyle(l => l with { Font = font }))));
        options.Append(
            Parts.Choice(
                $"{look.Size:0.#}",
                "Size",
                Parts.Menu([.. Palette.TextSizes.Select(size => Parts.Tick($"{size}", size == look.Size, () => canvas.Restyle(l => l with { Size = size })))])
            )
        );
        Line();
        options.Append(Style("bold", "Bold (Ctrl+B)", look.Bold, l => l with { Bold = !look.Bold }));
        options.Append(Style("italic", "Italic (Ctrl+I)", look.Italic, l => l with { Italic = !look.Italic }));
        options.Append(Style("underline", "Underline (Ctrl+U)", look.Under, l => l with { Under = !look.Under }));
        options.Append(Style("strike", "Strike through", look.Strike, l => l with { Strike = !look.Strike }));
        options.Append(ColourMenu(look.Colour));
        if (!canvas.IsTyping)
            return;
        Line();
        foreach (
            var (list, icon, tip) in new[]
            {
                (LineKind.Bullet, "bullets", "List"),
                (LineKind.Number, "numbers", "Numbered list"),
                (LineKind.Todo, "todo", "To-do list"),
            }
        )
        {
            var button = Parts.Icon(icon, tip, () => canvas.OnLines(t => t.SetKind(list)));
            button.Look("on", kind == list);
            options.Append(button);
        }
        options.Append(
            Parts.MenuIcon(
                Sides.First(s => s.Side == side).Icon,
                "Left, centre or right",
                Parts.Menu([.. Sides.Select(s => Parts.Line(s.Icon, s.Name, "", () => canvas.OnLines(t => t.SetSide(s.Side))))])
            )
        );
        if (!canvas.IsInTable)
            return;
        options.Append(
            Parts.MenuIcon(
                "table",
                "Rows and columns",
                Parts.Menu(
                    Parts.Line("row", "Add a row below", "Tab", canvas.AddRow),
                    Parts.Line("column", "Add a column", "", canvas.AddColumn),
                    Parts.Line("remove", "Remove this row", "", canvas.DropRow),
                    Parts.Line("remove", "Remove this column", "", canvas.DropColumn)
                )
            )
        );
    }

    Gtk.Button Style(string icon, string tip, bool on, Func<Look, Look> change)
    {
        var button = Parts.Icon(icon, tip, () => canvas.Restyle(change));
        button.Look("on", on);
        return button;
    }

    Gtk.MenuButton ColourMenu(uint now)
    {
        var menu = Gtk.Popover.New();
        menu.HasArrow = false;
        menu.AddCssClass("menu");
        menu.AddCssClass("strip");
        var squares = Parts.Across(0);
        foreach (var (colour, name) in Palette.Inks)
            squares.Append(Palette.Square(colour, name, colour == now, () =>
                {
                    menu.Popdown();
                    canvas.Restyle(l => l with { Colour = colour });
                }));
        squares.Append(Parts.Icon("colours", "Another colour", () =>
            {
                menu.Popdown();
                Parts.Go(() => PickOther(now, colour => canvas.Restyle(l => l with { Colour = colour })), _ => { });
            }));
        menu.SetChild(squares);
        var button = Parts.MenuIcon("select", "Colour", menu);
        button.SetChild(Palette.Dot(now));
        button.AddCssClass("colour");
        return button;
    }
}

/// <summary>The fonts: ours first, then all others on this PC, with a field to find one.</summary>
static class FontMenu
{
    const int Wide = 260,
        Tall = 380;

    static string[]? families;

    public static Gtk.Popover New(string now, Action<string> choose)
    {
        var menu = Gtk.Popover.New();
        menu.HasArrow = false;
        menu.AddCssClass("menu");
        // NOTE: filled when it opens, because asking for every font takes a moment.
        menu.OnShow += (_, _) => Fill(menu, now, choose);
        return menu.Kept();
    }

    static void Fill(Gtk.Popover menu, string now, Action<string> choose)
    {
        var others = families ??= [
            .. Families(menu.GetPangoContext().GetFontMap()!).Except(Fonts.Own.Select(f => f.Family)).Order(StringComparer.OrdinalIgnoreCase),
        ];
        var field = Gtk.Entry.New();
        field.PlaceholderText = "Find a font";
        var list = Parts.Down(0);
        void Show(string wanted)
        {
            const int Most = 60;
            list.Empty();
            foreach (var (id, name) in Fonts.Find(others, wanted).Take(Most))
            {
                var line = Parts.Tick(name, id == now, () =>
                {
                    menu.Popdown();
                    choose(id);
                });
                var looks = Pango.AttrList.New();
                looks.Insert(Pango.Functions.AttrFamilyNew(Fonts.Family(id)));
                ((Gtk.Label)line.Child!.GetFirstChild()!.GetNextSibling()!).SetAttributes(looks);
                list.Append(line);
            }
        }
        Show("");
        field.OnNotify += (_, change) =>
        {
            if (change.Pspec.GetName() == "text")
                Show(field.GetText());
        };
        field.OnActivate += (_, _) => (list.GetFirstChild() as Gtk.Button)?.Activate();
        field.Kept();
        field.MarginBottom = 4;
        var scroller = Parts.Scrolled(list);
        scroller.SetSizeRequest(Wide, Tall);
        menu.SetChild(Parts.Down(0, field, scroller));
        field.GrabFocus();
    }

    static IEnumerable<string> Families(Pango.FontMap map)
    {
        for (uint i = 0; i < map.GetNItems(); i++)
            if (map.GetObject(i) is Pango.FontFamily family)
                yield return family.GetName();
    }
}
