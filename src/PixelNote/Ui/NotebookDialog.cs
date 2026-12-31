using PixelNote.Data;
using PixelNote.Notes;

namespace PixelNote.Ui;

/// <summary>Asks for the name, colour and paper of a new notebook.</summary>
static class NotebookDialog
{
    const int Wide = 690,
        Room = 24;

    public static void Show(Gtk.Window over, Action<string, uint, Paper> create)
    {
        const string Usual = "Notebook";
        var colour = Palette.Covers[Library.Notebooks.Count % Palette.Covers.Length].Colour;
        var entry = Gtk.Entry.New();
        entry.PlaceholderText = Usual;
        var squares = Parts.Across(0);
        void ShowColours()
        {
            squares.Empty();
            foreach (var (one, name) in Palette.Covers)
                squares.Append(Palette.Square(one, name, one == colour, () =>
                    {
                        colour = one;
                        ShowColours();
                    }));
        }
        ShowColours();
        var paper = new PaperChooser(Store.Settings.Paper, "Size of the pages", paper => paper);
        var done = Gtk.Button.NewWithLabel("Create");
        done.AddCssClass("suggested-action");
        done.Halign = Gtk.Align.End;
        var inside = Parts.Down(16, entry, squares, Parts.Words("Paper", "section"), paper.Widget, done);
        (inside.MarginStart, inside.MarginEnd, inside.MarginTop, inside.MarginBottom) = (Room, Room, 8, Room);
        var dialog = Dialogs.Sheet("New notebook", inside, Wide);
        void Create()
        {
            dialog.Close();
            Store.Settings.Paper = paper.Paper;
            create(entry.GetText().Trim() is { Length: > 0 } name ? name : Usual, colour, paper.Paper);
        }
        done.OnClicked += (_, _) => Create();
        entry.OnActivate += (_, _) => Create();
        done.Kept();
        entry.Kept();
        dialog.Present(over);
        entry.GrabFocus();
    }
}

/// <summary>Lets the user choose a section of any notebook.</summary>
static class SectionDialog
{
    const int Wide = 420,
        Tallest = 460,
        Room = 24;

    public static void Show(Gtk.Window over, string title, Section now, Action<Section> choose)
    {
        var list = Parts.Down(0);
        (list.MarginStart, list.MarginEnd, list.MarginBottom) = (Room, Room, Room);
        var dialog = Dialogs.Sheet(title, Parts.Scrolled(list, Tallest), Wide);
        foreach (var notebook in Library.Notebooks.OrderByDescending(n => n == now.Notebook))
        {
            var heading = Parts.Words(notebook.Name, "section");
            (heading.MarginTop, heading.MarginBottom, heading.Ellipsize) = (12, 4, Pango.EllipsizeMode.End);
            list.Append(heading);
            foreach (var section in notebook.Sections.Where(s => s != now))
            {
                var name = Parts.Words(section.Name);
                name.Ellipsize = Pango.EllipsizeMode.End;
                var line = Gtk.Button.New();
                line.SetChild(Parts.Across(10, Palette.Dot(section.Colour), name));
                line.AddCssClass("line");
                line.OnClicked += (_, _) =>
                {
                    dialog.Close();
                    choose(section);
                };
                list.Append(line.Kept());
            }
        }
        dialog.Present(over);
    }
}
