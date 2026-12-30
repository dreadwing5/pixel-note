using PixelNote.Notes;

namespace PixelNote.Ui;

/// <summary>What can be done with whatever is picked, right beside it, and the menu of a right click.</summary>
sealed class PickStrip
{
    readonly Canvas canvas;
    readonly Gtk.Window window;
    readonly ICommands commands;
    readonly Gtk.Box strip = Parts.Across(0);

    public PickStrip(Canvas canvas, Gtk.Window window, ICommands commands)
    {
        (this.canvas, this.window, this.commands) = (canvas, window, commands);
        strip.AddCssClass("float");
        strip.AddCssClass("strip");
        canvas.PickChanged += Fill;
        canvas.MenuAsked += ShowMenu;
        canvas.FloatBesidePick(strip);
    }

    static uint? ColourOf(Canvas.Picked pick) =>
        pick.Ink.FirstOrDefault()?.Colour ?? pick.Items.OfType<TextItem>().FirstOrDefault()?.Text.Lines[0].LookAt(0).Colour;

    void Fill()
    {
        // NOTE: kept while a pick is only replaced by its moved or recoloured self, so an open menu stays.
        if (canvas.Pick is not { } pick)
            return;
        strip.Empty();
        // NOTE: a text alone has its colour in the strip above the page already.
        if (pick is not { Ink: [], Items: [TextItem] } && ColourOf(pick) is { } colour)
        {
            var button = Parts.MenuIcon("colours", "Colour", Colours());
            button.SetChild(Palette.Dot(colour));
            strip.Append(button);
        }
        strip.Append(Parts.Icon("duplicate", "Duplicate (Ctrl+Shift+D)", canvas.DuplicatePicked));
        strip.Append(Parts.Icon("copy", "Copy (Ctrl+C)", () => canvas.Copy()));
        if (pick.Items.Length > 0)
        {
            strip.Append(Parts.Icon("front", "Bring to the front", () => canvas.Order(front: true)));
            strip.Append(Parts.Icon("back", "Send to the back", () => canvas.Order(front: false)));
        }
        strip.Append(Parts.Icon("bin", "Delete (Del)", canvas.DeletePicked));
    }

    Gtk.Popover Colours()
    {
        var menu = Gtk.Popover.New();
        menu.HasArrow = false;
        menu.AddCssClass("menu");
        menu.AddCssClass("strip");
        var squares = Parts.Across(0);
        foreach (var (colour, name) in Palette.Inks)
            squares.Append(Palette.Square(colour, name, false, () =>
                {
                    menu.Popdown();
                    canvas.Recolour(colour);
                }));
        squares.Append(Parts.Icon("colours", "Another colour", () =>
            {
                menu.Popdown();
                Parts.Go(
                    async () =>
                    {
                        if (await Palette.Pick(window, Palette.Inks[0].Colour) is { } colour)
                            canvas.Recolour(colour);
                    },
                    _ => { }
                );
            }));
        menu.SetChild(squares);
        return menu;
    }

    void ShowMenu(double x, double y)
    {
        var lines = new List<Gtk.Widget>();
        if (canvas.Pick is not null || canvas.IsTyping)
        {
            lines.Add(Parts.Line("cut", "Cut", "Ctrl+X", () => canvas.Copy(cut: true)));
            lines.Add(Parts.Line("copy", "Copy", "Ctrl+C", () => canvas.Copy()));
        }
        lines.Add(Parts.Line("paste", "Paste", "Ctrl+V", canvas.Paste));
        if (canvas.Pick is { } pick)
        {
            lines.Add(Parts.Line("duplicate", "Duplicate", "Ctrl+Shift+D", canvas.DuplicatePicked));
            if (pick.Items.Length > 0)
            {
                lines.Add(Parts.Line("front", "Bring to the front", "", () => canvas.Order(front: true)));
                lines.Add(Parts.Line("back", "Send to the back", "", () => canvas.Order(front: false)));
            }
            lines.Add(Parts.Line("bin", "Delete", "Del", canvas.DeletePicked));
        }
        else if (canvas.IsInTable)
        {
            lines.Add(Parts.Line("row", "Add a row below", "", canvas.AddRow));
            lines.Add(Parts.Line("column", "Add a column", "", canvas.AddColumn));
            lines.Add(Parts.Line("unrow", "Remove this row", "", canvas.DropRow));
            lines.Add(Parts.Line("remove", "Remove this column", "", canvas.DropColumn));
        }
        else if (!canvas.IsTyping)
        {
            lines.Add(Parts.Line("picture", "Add a picture", "Ctrl+Shift+I", commands.AddPicture));
            lines.Add(Parts.Line("addpage", "New page", "Ctrl+N", commands.AddPage));
            lines.Add(Parts.Line("paper", "Paper", "", commands.ShowPaper));
            lines.Add(Parts.Line("bin", "Throw this page away", "Ctrl+Backspace", commands.DeletePage));
        }
        var menu = Parts.Menu([.. lines]);
        menu.SetParent(canvas.Widget);
        menu.Halign = Gtk.Align.Start;
        menu.SetPointingTo(
            new()
            {
                X = (int)x,
                Y = (int)y,
                Width = 1,
                Height = 1,
            }
        );
        // NOTE: a little later, because the line that was chosen does its work after the menu has closed.
        menu.OnClosed += (_, _) => Parts.Later(0, menu.Unparent);
        menu.Kept().Popup();
    }
}
