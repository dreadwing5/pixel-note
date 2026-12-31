using PixelNote.Notes;

namespace PixelNote.Ui;

/// <summary>Questions the window asks before it goes on.</summary>
static class Dialogs
{
    public const string Cancel = "cancel";

    /// <summary>Asks and returns the id of the answer, or "cancel".</summary>
    public static Task<string> Choose(Gtk.Widget over, string heading, string body, Gtk.Widget? inside, string main, params (string Id, string Label)[] answers)
    {
        var done = new TaskCompletionSource<string>();
        var dialog = Adw.AlertDialog.New(heading, body);
        dialog.AddResponse(Cancel, "Cancel");
        foreach (var (id, label) in answers)
            dialog.AddResponse(id, label);
        dialog.SetResponseAppearance(main, Adw.ResponseAppearance.Suggested);
        (dialog.CloseResponse, dialog.DefaultResponse, dialog.ExtraChild) = (Cancel, main, inside);
        dialog.OnResponse += (_, answer) => done.TrySetResult(answer.Response);
        dialog.Kept().Present(over);
        inside?.GrabFocus();
        return done.Task;
    }

    public static async Task<string?> Name(Gtk.Widget over, string heading, string now, string hint = "", bool mayBeEmpty = false)
    {
        var entry = Gtk.Entry.New();
        entry.SetText(now);
        (entry.ActivatesDefault, entry.PlaceholderText) = (true, hint);
        return await Choose(over, heading, "", entry, "ok", ("ok", "Rename")) == "ok" && entry.GetText().Trim() is var name && (mayBeEmpty || name != "")
            ? name
            : null;
    }

    /// <summary>A field for a name with the colours of covers below it.</summary>
    public static async Task<(string Name, uint Colour)?> NameAndColour(Gtk.Widget over, string heading, string now, string hint, uint colour, string main)
    {
        var entry = Gtk.Entry.New();
        entry.SetText(now);
        (entry.ActivatesDefault, entry.PlaceholderText) = (true, hint);
        var squares = Parts.Across(0);
        squares.Halign = Gtk.Align.Center;
        void Show()
        {
            squares.Empty();
            foreach (var (one, name) in Palette.Covers)
                squares.Append(Palette.Square(one, name, one == colour, () =>
                    {
                        colour = one;
                        Show();
                    }));
        }
        Show();
        var inside = Parts.Down(14, entry, squares);
        var asked = Choose(over, heading, "", inside, "ok", ("ok", main));
        entry.GrabFocus();
        return await asked == "ok" ? (entry.GetText().Trim() is { Length: > 0 } typed ? typed : hint, colour) : null;
    }

    /// <summary>Asks for a picture to open. Null when the window was closed.</summary>
    public static async Task<string?> PickPicture(Gtk.Window over)
    {
        var filter = Gtk.FileFilter.New();
        filter.Name = "Pictures";
        filter.AddPixbufFormats();
        var dialog = Gtk.FileDialog.New();
        (dialog.Title, dialog.DefaultFilter) = ("Add a picture", filter);
        return await Answer(() => dialog.OpenAsync(over));
    }

    public static async Task<string?> PickTarget(Gtk.Window over, string name)
    {
        var dialog = Gtk.FileDialog.New();
        (dialog.Title, dialog.InitialName) = ("Export", string.Concat(name.Select(c => c == '/' ? ' ' : c)));
        return await Answer(() => dialog.SaveAsync(over));
    }

    public static async Task<string?> PickFolder(Gtk.Window over, string title, string? now)
    {
        var dialog = Gtk.FileDialog.New();
        dialog.Title = title;
        if (now is not null)
            dialog.InitialFolder = Gio.FileHelper.NewForPath(now);
        return await Answer(() => dialog.SelectFolderAsync(over));
    }

    static async Task<string?> Answer(Func<Task<Gio.File?>> ask)
    {
        try
        {
            return (await ask())?.GetPath();
        }
        // NOTE: GTK reports a closed file window as an error.
        catch (GLib.GException)
        {
            return null;
        }
    }

    /// <summary>A window with a title, for things that count at once and need no answer.</summary>
    public static Adw.Dialog Sheet(string title, Gtk.Widget inside, int wide)
    {
        var bar = Adw.HeaderBar.New();
        bar.TitleWidget = Parts.Words(title, "strong");
        var view = Adw.ToolbarView.New();
        view.AddTopBar(bar);
        view.Content = inside;
        var dialog = Adw.Dialog.New();
        (dialog.ContentWidth, dialog.Child, dialog.Title) = (wide, view, title);
        // NOTE: a choice may replace the very button that was pressed. The keyboard would then belong to nobody, and Escape would not close the window.
        inside.Focusable = true;
        void Watch(GObject.Object from, GObject.Object.NotifySignalArgs change)
        {
            if (change.Pspec.GetName() == "focus-widget" && ((Gtk.Window)from).FocusWidget is null)
                Parts.Later(0, () => inside.GrabFocus());
        }
        Gtk.Window? window = null;
        dialog.OnMap += (_, _) =>
        {
            window = dialog.GetRoot() as Gtk.Window;
            if (window is not null)
                window.OnNotify += Watch;
        };
        dialog.OnClosed += (_, _) =>
        {
            if (window is not null)
                window.OnNotify -= Watch;
        };
        return dialog.Kept();
    }

    /// <summary>Shows what was thrown away, to put it back or to empty the bin.</summary>
    public static void ShowBin(Gtk.Window over, Action<BinFile> restore, Action emptied)
    {
        const int Wide = 480,
            Tallest = 420,
            Room = 24;
        var list = Parts.Down(6);
        var empty = Gtk.Button.NewWithLabel("Empty the trash");
        var all = Parts.Down(14, list, empty);
        (all.MarginStart, all.MarginEnd, all.MarginTop, all.MarginBottom) = (Room, Room, 8, Room);
        empty.Halign = Gtk.Align.Start;
        var dialog = Sheet("Trash", Parts.Scrolled(all, Tallest), Wide);
        void Fill()
        {
            list.Empty();
            var thrown = Bin.All;
            empty.Visible = thrown.Count > 0;
            if (thrown.Count == 0)
                list.Append(Parts.Words("Nothing in here.", "quiet"));
            foreach (var one in thrown)
            {
                var name = Parts.Words(one.Name);
                name.Ellipsize = Pango.EllipsizeMode.End;
                var from = one.Kind switch
                {
                    BinKind.Page => $"Page from {one.NotebookName} / {one.SectionName}",
                    BinKind.Section => $"Section from {one.NotebookName}",
                    _ => "Notebook",
                };
                var hint = Parts.Words($"{from}, {When.Say(one.Thrown)}", "quiet", "small");
                hint.Ellipsize = Pango.EllipsizeMode.End;
                var words = Parts.Down(0, name, hint);
                words.Hexpand = true;
                list.Append(Parts.Across(8, words, Parts.Icon("undo", "Put it back", () =>
                        {
                            restore(one);
                            Fill();
                        })));
            }
        }
        empty.OnClicked += (_, _) =>
            Parts.Go(
                async () =>
                {
                    if (await Choose(over, "Empty the trash?", "What is in it cannot be brought back.", null, "empty", ("empty", "Empty the trash")) != "empty")
                        return;
                    Bin.Empty();
                    emptied();
                    Fill();
                },
                _ => { }
            );
        empty.Kept();
        Fill();
        dialog.Present(over);
    }
}

/// <summary>Says when something was, as a person would.</summary>
static class When
{
    public static string Say(DateTime utc)
    {
        var (then, now) = (utc.ToLocalTime(), DateTime.Now);
        return (now.Date - then.Date).Days switch
        {
            0 when now - then < TimeSpan.FromMinutes(1) => "just now",
            0 => $"today {then:HH:mm}",
            1 => "yesterday",
            < 7 => $"{then:dddd}",
            _ => then.Year == now.Year ? $"{then:d MMMM}" : $"{then:d MMMM yyyy}",
        };
    }
}
