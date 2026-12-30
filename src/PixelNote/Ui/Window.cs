using PixelNote.Data;
using PixelNote.Draw;
using PixelNote.Notes;
using PixelNote.Ui.Pixel;

namespace PixelNote.Ui;

/// <summary>The window of the app. It shows the shelf or one notebook, and carries out what the bars, panels and keys ask for.</summary>
public sealed class Window : ICommands, INotebookCommands, IShelfCommands
{
    const int NarrowBelow = 1120,
        LeastWide = 860,
        LeastTall = 520;
    const uint SaveAfterMs = 1500;
    const string Pages = "pages",
        Find = "find";

    static readonly string[] PictureEndings = [".png", ".jpg", ".jpeg", ".webp", ".gif", ".bmp", ".svg", ".tif", ".tiff", ".avif", ".heic"];

    readonly Adw.ApplicationWindow frame;
    readonly Adw.ToastOverlay toasts = Adw.ToastOverlay.New();
    readonly Adw.OverlaySplitView split = Adw.OverlaySplitView.New();
    readonly Gtk.Stack stage = Gtk.Stack.New(),
        panels = Gtk.Stack.New();
    readonly Gtk.Box rail = Parts.Down(6);
    readonly Gtk.Button home,
        pages,
        search,
        theme;
    readonly Canvas canvas = new();
    readonly TopBar bar;
    readonly SidePanel side;
    readonly ShelfView shelf;
    readonly Finder finder,
        shelfFinder;
    readonly Keys keys;

    uint saving;
    bool leaving,
        saveFailed,
        stumbled,
        full;

    public Window(Adw.Application app)
    {
        frame = Adw.ApplicationWindow.New(app);
        frame.AddCssClass("pixel");
        frame.Title = App.Name;
        frame.SetSizeRequest(LeastWide, LeastTall);
        frame.SetDefaultSize(Store.Settings.Width, Store.Settings.Height);
        if (Store.Settings.Maximized)
            frame.Maximize();

        bar = new(canvas, this);
        side = new(canvas, this);
        finder = new(() => canvas.Section?.Notebook, OpenHit);
        shelfFinder = new(() => null, OpenHit);
        shelf = new(frame, this, shelfFinder);
        var strip = new ToolStrip(canvas, frame);
        _ = new PickStrip(canvas, frame, this);

        home = Parts.Icon("shelf", "Notebooks", GoHome);
        pages = Parts.Icon("pages", "Sections and pages (F9)", () => TogglePanel(Pages));
        search = Parts.Icon("find", "Find (Ctrl+F)", () => TogglePanel(Find));
        theme = Parts.Icon("sun", "Light or dark", Theme.Switch);
        LayOut(strip);
        Listen();
        keys = new(frame, Where, Shortcuts());
        ShowTheme();
        if (Library.Notebooks.FirstOrDefault(n => n.Id == Store.Settings.LastNotebook) is { } last)
            Open(last);
        else
            ShowShelf();
    }

    void LayOut(ToolStrip strip)
    {
        rail.AddCssClass("rail");
        rail.Append(home);
        rail.Append(pages);
        rail.Append(search);
        var settings = Parts.Icon("settings", "Settings (Ctrl+,)", ShowSettings);
        (settings.Vexpand, settings.Valign) = (true, Gtk.Align.End);
        rail.Append(settings);
        rail.Append(theme);

        (strip.Widget.Halign, strip.Widget.Valign, strip.Widget.MarginTop) = (Gtk.Align.Center, Gtk.Align.Start, 10);
        var desk = Gtk.Overlay.New();
        desk.SetChild(canvas.Widget);
        desk.AddOverlay(strip.Widget);
        desk.Vexpand = true;
        desk.AddCssClass("desk");
        stage.AddNamed(shelf.Widget, "shelf");
        stage.AddNamed(desk, "book");

        panels.AddNamed(side.Widget, Pages);
        panels.AddNamed(finder.Widget, Find);
        finder.Widget.AddCssClass("finder");
        panels.AddCssClass("panel");
        (split.Sidebar, split.Content) = (panels, Parts.Down(0, bar.Widget, stage));
        (split.MinSidebarWidth, split.MaxSidebarWidth, split.ShowSidebar) = (SidePanel.Wide, SidePanel.Wide, Store.Settings.Sidebar);
        split.Hexpand = true;

        var ground = Gtk.Overlay.New();
        var front = Parts.Across(0, rail, split);
        ground.SetChild(Backdrop.New());
        ground.AddOverlay(front);
        ground.SetMeasureOverlay(front, true);
        toasts.SetChild(ground);
        frame.SetContent(toasts);

        // NOTE: in a narrow window the panel lies over the page instead of beside it, so it needs a background of its own.
        var narrow = Adw.Breakpoint.New(Adw.BreakpointCondition.Parse($"max-width: {NarrowBelow}px"));
        narrow.OnApply += (_, _) => SetNarrow(true);
        narrow.OnUnapply += (_, _) => SetNarrow(false);
        frame.AddBreakpoint(narrow);
    }

    void SetNarrow(bool on)
    {
        split.Collapsed = on;
        panels.Look("solid", on);
        split.ShowSidebar = !on && Store.Settings.Sidebar && canvas.Section is not null;
        ShowTabs();
    }

    void Listen()
    {
        Theme.Changed += ShowTheme;
        canvas.Problem += Say;
        canvas.Edited += _ => Edited();
        canvas.PagesChanged += finder.Refresh;
        finder.Changed += () => canvas.ShowHits(finder.Words);
        // NOTE: called on the thread that writes, so it is handed over to the window's.
        Writer.Failed += problem => GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_DEFAULT, () =>
            {
                if (!saveFailed)
                    Say($"Your notes could not be saved. {problem}");
                saveFailed = true;
                return false;
            });
        split.OnNotify += (_, change) =>
        {
            if (change.Pspec.GetName() == "show-sidebar")
                ShowTabs();
        };
        frame.OnCloseRequest += (_, _) =>
        {
            Parts.Go(CloseWindow, Say);
            return true;
        };
        var drop = Gtk.DropTarget.New(Gio.FileHelper.GetGType(), Gdk.DragAction.Copy);
        drop.OnDrop += (_, dropped) =>
        {
            if (canvas.Section is null || (dropped.Value.GetObject() as Gio.File)?.GetPath() is not { } path)
                return false;
            AddPicture(path);
            return true;
        };
        frame.AddController(drop);
    }

    public void Present() => frame.Present();

    void Say(string words) => toasts.AddToast(ToastOf(words));

    // NOTE: a toast reads its words as markup, and a name or an error can hold a "&" or a "<".
    static Adw.Toast ToastOf(string words) => Adw.Toast.New(GLib.Functions.MarkupEscapeText(words, -1));

    /// <summary>Says something until the given action is called. Without words it says nothing.</summary>
    Action SayWhile(string words)
    {
        if (words == "")
            return () => { };
        var toast = ToastOf(words);
        toast.Timeout = 0;
        toasts.AddToast(toast);
        return toast.Dismiss;
    }

    /// <summary>Says something with a button to take it back or to look at it.</summary>
    Adw.Toast Say(string words, string button, Action act)
    {
        var toast = ToastOf(words);
        toast.ButtonLabel = button;
        toast.OnButtonClicked += (_, _) => act();
        toasts.AddToast(toast.Kept());
        return toast;
    }

    /// <summary>Something in the app failed. What was written so far is put on the disk.</summary>
    public void Stumble()
    {
        if (!stumbled)
            Say("Something went wrong in Pixel Note. Your notes are saved.");
        stumbled = true;
        canvas.Section?.Save();
    }

    Reach Where() =>
        frame.GetFocus() is Gtk.Text or Gtk.TextView ? Reach.Always
        : canvas.IsTyping ? Reach.Typing
        : canvas.HasFocus ? Reach.Page
        : Reach.Window;

    // ---- Notebooks and sections ----

    /// <summary>Opens a notebook where it was left.</summary>
    public void Open(Notebook notebook)
    {
        var place = Store.Settings.Places.GetValueOrDefault(notebook.Id);
        if (notebook.Sections.Count == 0)
            notebook.Add("Notes", notebook.Colour, Store.Settings.Paper);
        var section = notebook.Sections.FirstOrDefault(s => s.Id == place?.Section) ?? notebook.Sections[0];
        Open(section, place?.Page ?? "", "", place?.Zoom ?? 0);
    }

    public void Open(Section section, string page = "", string words = "") =>
        Open(section, page, words, canvas.Section?.Notebook == section.Notebook && !canvas.IsFitted ? canvas.Zoom : 0);

    void Open(Section section, string page, string words, double zoom)
    {
        if (canvas.Section != section)
        {
            KeepPlace();
            var isNew = canvas.Section?.Notebook != section.Notebook;
            canvas.Show(section, page, zoom);
            if (isNew)
                ShowBook();
            side.Refresh();
            KeepPlace();
        }
        canvas.ShowHits(words != "" ? words : finder.Words);
        if (page != "" && section.Pages.FirstOrDefault(p => p.Id == page) is { } wanted && words != "")
            // NOTE: later, because a view that is shown for the first time does not know its size yet.
            Parts.Later(60, () => canvas.Reveal(wanted, words));
        canvas.Focus();
    }

    void OpenHit(Hit hit, string words)
    {
        if (canvas.Section is null)
            finder.Clear();
        Open(hit.Section, hit.Page.Id, words);
    }

    void ShowBook()
    {
        SetStage(book: true);
        canvas.Use(canvas.Tool);
        Store.Settings.LastNotebook = canvas.Section!.Notebook.Id;
        Store.SaveSettings();
        frame.Title = $"{canvas.Section.Notebook.Name} – {App.Name}";
    }

    void ShowShelf()
    {
        canvas.Clear();
        SetStage(book: false);
        shelf.Refresh();
        frame.Title = App.Name;
    }

    void SetStage(bool book)
    {
        rail.Look("home", !book);
        pages.Visible = search.Visible = book;
        home.Look("on", !book);
        stage.VisibleChildName = book ? "book" : "shelf";
        if (full)
            FullScreen();
        bar.Use(book);
        split.ShowSidebar = book && Store.Settings.Sidebar && !split.Collapsed;
        ShowTabs();
    }

    void GoHome()
    {
        if (canvas.Section is null)
            return;
        KeepPlace();
        Store.Settings.LastNotebook = "";
        ShowShelf();
        shelf.Focus();
        Store.SaveSettings();
    }

    /// <summary>Remembers where the user is in this notebook.</summary>
    void KeepPlace()
    {
        if (canvas.Section is not { } open)
            return;
        Store.Settings.Places[open.Notebook.Id] = new()
        {
            Section = open.Id,
            Page = canvas.CurrentPage?.Id ?? "",
            Zoom = canvas.IsFitted ? 0 : canvas.Zoom,
            Opened = DateTime.UtcNow,
        };
        Store.SaveSettings();
    }

    public void NewNotebook() => NotebookDialog.Show(frame, (name, colour, paper) => Try(() => Open(Library.Add(name, colour, paper))));

    public void ChangeNotebook(Notebook notebook) =>
        Parts.Go(
            async () =>
            {
                if (await Dialogs.NameAndColour(frame, "Name and colour", notebook.Name, notebook.Name, notebook.Colour, "Keep") is not var (name, colour))
                    return;
                notebook.Rename(name, colour);
                shelf.Refresh();
            },
            Say
        );

    public void ThrowNotebook(Notebook notebook) =>
        Try(() =>
        {
            var thrown = Bin.Throw(notebook);
            shelf.Refresh();
            Say($"“{notebook.Name}” is in the bin", "Undo", () => Restore(thrown));
        });

    public void AddSection() =>
        Parts.Go(
            async () =>
            {
                if (canvas.Section?.Notebook is not { } notebook)
                    return;
                var colour = Palette.Covers[notebook.Sections.Count % Palette.Covers.Length].Colour;
                if (await Dialogs.NameAndColour(frame, "New section", "", $"Section {notebook.Sections.Count + 1}", colour, "Create") is var (name, chosen))
                    Open(notebook.Add(name, chosen, canvas.CurrentPage?.Leaf.Paper ?? Store.Settings.Paper));
            },
            Say
        );

    public void ChangeSection(Section section) =>
        Parts.Go(
            async () =>
            {
                if (await Dialogs.NameAndColour(frame, "Name and colour", section.Name, section.Name, section.Colour, "Keep") is not var (name, colour))
                    return;
                canvas.FinishTyping();
                section.Rename(name, colour);
                side.Refresh();
                bar.ShowPage();
            },
            Say
        );

    public void ThrowSection(Section section) =>
        Try(() =>
        {
            var all = section.Notebook.Sections;
            if (section == canvas.Section)
                Open(all[section == all[0] ? 1 : all.ToList().IndexOf(section) - 1]);
            var thrown = Bin.Throw(section);
            side.Refresh();
            Say($"“{section.Name}” is in the bin", "Undo", () => Restore(thrown));
        });

    public void ShowBin() =>
        Dialogs.ShowBin(
            frame,
            thrown => Restore(thrown, go: false),
            () =>
            {
                canvas.ForgetEdits();
                bar.ShowPage();
            }
        );

    /// <summary>Puts something back from the bin, and shows it where the user is not on the shelf.</summary>
    void Restore(BinFile thrown, bool go = true) =>
        Try(() =>
        {
            if (!Bin.Has(thrown))
                return;
            var (section, page) = Bin.Restore(thrown);
            canvas.ForgetEdits();
            if (canvas.Section is null)
                shelf.Refresh();
            else if (section == canvas.Section)
                canvas.Rearrange();
            else if (go)
                Open(section, page?.Id ?? "");
            side.Refresh();
        });

    /// <summary>Does something with files, and says what went wrong instead of stopping the app.</summary>
    void Try(Action work)
    {
        try
        {
            work();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Say(e.Message);
        }
    }

    // ---- Pages ----

    public void AddPage() => canvas.AddPage(canvas.Current + 1);

    public void DuplicatePage() => OnPage(canvas.DuplicatePage);

    public void MarkPage() => OnPage(canvas.Mark);

    public void RenamePage() => OnPage(RenamePage);

    public void DeletePage() => OnPage(DeletePage);

    void OnPage(Action<Page> act)
    {
        if (canvas.CurrentPage is { } page)
            Try(() => act(page));
    }

    public void RenamePage(Page page) =>
        Parts.Go(
            async () =>
            {
                if (await Dialogs.Name(frame, "Name this page", page.Leaf.Title, page.Leaf.Name, mayBeEmpty: true) is { } name)
                    canvas.SetTitle(page, name);
            },
            Say
        );

    public void DeletePage(Page page)
    {
        canvas.DeletePage(page);
        var toast = Say("The page is in the bin", "Undo", canvas.Undo);
        // NOTE: undo takes back whatever was done last, so the offer ends with the next thing that is done.
        void Leave()
        {
            canvas.PagesChanged -= Leave;
            canvas.Edited -= Changed;
            toast.Dismiss();
        }
        void Changed(Page _) => Leave();
        canvas.PagesChanged += Leave;
        canvas.Edited += Changed;
    }

    public void MovePage(Page page) => SectionDialog.Show(frame, "Move the page to", page.Section, to => Try(() => canvas.MovePage(page, to, to.Count)));

    public void ShowPaper() => PaperDialog.Show(frame, canvas, Say);

    public void AddTable(int rows, int columns) => canvas.AddTable(rows, columns);

    public void AddPicture() =>
        Parts.Go(
            async () =>
            {
                if (canvas.Section is not null && await Dialogs.PickPicture(frame) is { } path)
                    AddPicture(path);
            },
            Say
        );

    void AddPicture(string path)
    {
        if (PictureEndings.Contains(Path.GetExtension(path).ToLowerInvariant()))
            Try(() => canvas.AddPicture(File.ReadAllBytes(path), Path.GetExtension(path).ToLowerInvariant()));
        else
            Say("Only pictures can be added for now");
    }

    // ---- Saving, exporting and printing ----

    void Edited()
    {
        if (saving != 0)
            GLib.Functions.SourceRemove(saving);
        saving = Parts.Later(SaveAfterMs, () =>
        {
            saving = 0;
            // NOTE: said once for each time that saving is tried, and tried again with the next edit.
            saveFailed = false;
            canvas.Section?.Save();
        });
    }

    async Task CloseWindow()
    {
        if (leaving)
            return;
        leaving = true;
        canvas.FinishTyping();
        KeepPlace();
        while (true)
        {
            foreach (var section in Library.Notebooks.SelectMany(n => n.Sections))
                section.Save();
            await Task.Run(Writer.Finish);
            if (Library.Notebooks.SelectMany(n => n.Sections).All(s => s.IsSaved))
                break;
            switch (
                await Dialogs.Choose(
                    frame,
                    "Some notes are not saved",
                    "They could not be written. The disk may be full, or the folder is not there.",
                    null,
                    "again",
                    ("drop", "Close without saving"),
                    ("again", "Try again")
                )
            )
            {
                case "drop":
                    break;
                case "again":
                    continue;
                default:
                    leaving = false;
                    return;
            }
            break;
        }
        var settings = Store.Settings;
        settings.Maximized = frame.IsMaximized();
        if (!settings.Maximized && !full)
            (settings.Width, settings.Height) = (frame.GetWidth(), frame.GetHeight());
        Store.SaveSettings();
        frame.Destroy();
    }

    public void Export()
    {
        if (canvas.Section is not { } section || canvas.CurrentPage is not { } page)
            return;
        canvas.FinishTyping();
        var name = page.Leaf.Name is { Length: > 0 } called ? called : $"{section.Name} {canvas.Current + 1}";
        Export([
            ("This page", name, () => [page]),
            ("This section", section.Name, () => section.Pages),
            ("The whole notebook", section.Notebook.Name, () => [.. section.Notebook.Sections.SelectMany(s => s.Pages)]),
        ]);
    }

    public void ExportSection(Section section) => Export([("This section", section.Name, () => section.Pages)]);

    public void ExportNotebook(Notebook notebook) => Export([("The whole notebook", notebook.Name, () => [.. notebook.Sections.SelectMany(s => s.Pages)])]);

    void Export((string, string, Func<IReadOnlyList<Page>>)[] choices) =>
        Parts.Go(
            () =>
                ExportDialog.Show(frame, choices, SayWhile, (file, words) =>
                    Say(words, "Open", () => Gtk.FileLauncher.New(Gio.FileHelper.NewForPath(file)).LaunchAsync(frame))
                ),
            Say
        );

    public void Print() =>
        Parts.Go(
            async () =>
            {
                if (canvas.Section is not { } section)
                    return;
                canvas.FinishTyping();
                var pages = section.Snapshot();
                var ready = SayWhile(pages.Length > Draw.Export.Quick ? $"Preparing {pages.Length} pages…" : "");
                var folder = Directory.CreateTempSubdirectory("pixel-note-");
                try
                {
                    var copy = Path.Combine(folder.FullName, "notes.pdf");
                    await Draw.Export.Pdf(pages, copy);
                    ready();
                    await Printing.Print(frame, copy);
                }
                finally
                {
                    ready();
                    folder.Delete(true);
                }
            },
            Say
        );

    // ---- The window itself ----

    void ICommands.Find() => ShowPanel(Find);

    public void ShowKeys() => keys.ShowList();

    void ShowSettings() =>
        SettingsDialog.Show(frame, folder =>
            Try(() =>
            {
                KeepPlace();
                ShowShelf();
                Writer.Finish();
                Library.Open(folder);
                Store.Settings.Folder = folder;
                Store.Settings.LastNotebook = "";
                Store.SaveSettings();
                shelf.Refresh();
            })
        );

    public void FullScreen()
    {
        if (canvas.Section is null && !full)
            return;
        var on = full = !full;
        if (on)
            frame.Fullscreen();
        else
            frame.Unfullscreen();
        rail.Visible = bar.Widget.Visible = !on;
        split.ShowSidebar = !on && Store.Settings.Sidebar && !split.Collapsed && canvas.Section is not null;
        if (on)
            Say("Press Esc to leave full screen");
    }

    void TogglePanel(string panel)
    {
        if (split.ShowSidebar && panels.VisibleChildName == panel)
            HidePanel();
        else
            ShowPanel(panel);
    }

    void ShowPanel(string panel)
    {
        if (canvas.Section is null)
        {
            shelfFinder.Focus();
            return;
        }
        panels.VisibleChildName = panel;
        SetPanel(true);
        if (panel == Find)
            finder.Focus();
        else
            finder.Clear();
    }

    void HidePanel()
    {
        finder.Clear();
        SetPanel(false);
        canvas.Focus();
    }

    void SetPanel(bool on)
    {
        split.ShowSidebar = on;
        if (!split.Collapsed)
            Store.Settings.Sidebar = on;
        ShowTabs();
    }

    void ShowTabs()
    {
        foreach (var (panel, button) in new[] { (Pages, pages), (Find, search) })
        {
            var isLast = panels.VisibleChildName == panel;
            button.Look("on", split.ShowSidebar && isLast);
            // NOTE: a closed panel leaves a mark on its button, so the user knows what comes back with it.
            button.Look("closed", !split.ShowSidebar && isLast);
        }
    }

    void ShowTheme() => theme.SetChild(Parts.Picture(Theme.Now.Dark ? "moon" : "sun"));

    void Escape()
    {
        if (canvas.IsTyping)
            canvas.FinishTyping();
        else if (canvas.Section is null)
            shelfFinder.Clear();
        else if (canvas.Pick is not null)
            canvas.Unpick();
        else if (split.ShowSidebar && panels.VisibleChildName == Find)
            ShowPanel(Pages);
        else if (full)
            FullScreen();
        else
            canvas.Use(Tool.Select);
        if (canvas.Section is not null)
            canvas.Focus();
    }

    void Step(double dx, double dy, Action otherwise)
    {
        if (canvas.Pick is not null)
            canvas.Nudge(dx, dy);
        else
            otherwise();
    }

    Shortcut[] Shortcuts()
    {
        const double Small = 1,
            Large = 10,
            Scroll = 0.12,
            Screen = 0.9;
        // NOTE: on the shelf there is no page, so nothing about pages may happen there.
        Action InBook(Action act) =>
            () =>
            {
                if (canvas.Section is not null)
                    Try(act);
            };
        Action Use(Tool tool) => InBook(() => canvas.Use(tool));
        Action Restyle(Func<Look, Look> change) => InBook(() => canvas.Restyle(change));
        return
        [
            new("Tools", "Write and draw", ["d", "p"], Use(Tool.Pen)),
            new("Tools", "Highlight", ["m"], Use(Tool.Marker)),
            new("Tools", "Erase", ["e"], Use(Tool.Erase)),
            new("Tools", "Shapes", ["g"], Use(Tool.Shape)),
            new("Tools", "Type", ["t"], Use(Tool.Text)),
            new("Tools", "Select and move", ["s"], Use(Tool.Select)),
            new("Tools", "Move the page", ["h"], Use(Tool.Pan)),
            new("Editing", "Undo", ["<Control>z"], InBook(canvas.Undo), Reach.Typing),
            new("Editing", "Redo", ["<Control>y", "<Control><Shift>z"], InBook(canvas.Redo), Reach.Typing),
            new("Editing", "Cut", ["<Control>x"], InBook(() => canvas.Copy(cut: true)), Reach.Typing),
            new("Editing", "Copy", ["<Control>c"], InBook(() => canvas.Copy()), Reach.Typing),
            new("Editing", "Paste", ["<Control>v"], InBook(canvas.Paste), Reach.Typing),
            new("Editing", "Duplicate what is selected", ["<Control><Shift>d"], InBook(canvas.DuplicatePicked)),
            new("Editing", "Select all", ["<Control>a"], InBook(canvas.PickAll)),
            new("Editing", "Delete", ["Delete", "BackSpace"], InBook(canvas.DeletePicked), Reach.Page),
            new("Typing", "Go on typing on this page", ["Return", "KP_Enter"], InBook(canvas.TypeOn), Reach.Page),
            new("Typing", "Bold", ["<Control>b"], Restyle(l => l with { Bold = !canvas.LookNow.Bold }), Reach.Typing),
            new("Typing", "Italic", ["<Control>i"], Restyle(l => l with { Italic = !canvas.LookNow.Italic }), Reach.Typing),
            new("Typing", "Underline", ["<Control>u"], Restyle(l => l with { Under = !canvas.LookNow.Under }), Reach.Typing),
            new("Typing", "Title", ["<Control><Alt>1"], () => canvas.OnLines(t => t.SetKind(LineKind.Title)), Reach.Typing),
            new("Typing", "Heading", ["<Control><Alt>2"], () => canvas.OnLines(t => t.SetKind(LineKind.Heading)), Reach.Typing),
            new("Typing", "Subheading", ["<Control><Alt>3"], () => canvas.OnLines(t => t.SetKind(LineKind.Subheading)), Reach.Typing),
            new("Typing", "Ordinary text", ["<Control><Alt>0"], () => canvas.OnLines(t => t.SetKind(LineKind.Text)), Reach.Typing),
            new("Pages", "New page", ["<Control>n"], InBook(AddPage), Reach.Typing),
            new("Pages", "Throw the page away", ["<Control>BackSpace"], InBook(DeletePage)),
            new("Pages", "Bookmark", ["<Control>d"], InBook(MarkPage), Reach.Typing),
            new("Pages", "Name this page", ["F2"], InBook(RenamePage), Reach.Typing),
            new("Pages", "Add a picture", ["<Control><Shift>i"], InBook(AddPicture), Reach.Typing),
            new("Pages", "Next page", ["Right", "Page_Down"], () => Step(Small, 0, () => canvas.GoTo(canvas.Current + 1)), Reach.Page),
            new("Pages", "Previous page", ["Left", "Page_Up"], () => Step(-Small, 0, () => canvas.GoTo(canvas.Current - 1)), Reach.Page),
            new("Pages", "Scroll on", ["Down", "space"], () => Step(0, Small, () => canvas.ScrollBy(Scroll)), Reach.Page),
            new("Pages", "Scroll back", ["Up"], () => Step(0, -Small, () => canvas.ScrollBy(-Scroll)), Reach.Page),
            new("Pages", "One screen down", ["<Shift>Down"], () => Step(0, Large, () => canvas.ScrollBy(Screen)), Reach.Page),
            new("Pages", "One screen up", ["<Shift>Up", "<Shift>space"], () => Step(0, -Large, () => canvas.ScrollBy(-Screen)), Reach.Page),
            new("Pages", "First page", ["Home"], () => canvas.GoTo(0), Reach.Page),
            new("Pages", "Last page", ["End"], () => canvas.GoTo(int.MaxValue), Reach.Page),
            new("View", "Find", ["<Control>f"], () => ShowPanel(Find), Reach.Always),
            new("View", "Next place", ["F3"], () => finder.Step(1), Reach.Always),
            new("View", "Previous place", ["<Shift>F3"], () => finder.Step(-1), Reach.Always),
            new("View", "Zoom in", ["<Control>plus", "<Control>equal", "<Control>KP_Add"], InBook(() => canvas.ZoomBy(1)), Reach.Always),
            new("View", "Zoom out", ["<Control>minus", "<Control>KP_Subtract"], InBook(() => canvas.ZoomBy(-1)), Reach.Always),
            new("View", "Fit width", ["<Control>0"], InBook(canvas.FitWidth), Reach.Always),
            new("View", "Sections and pages", ["F9"], InBook(() => TogglePanel(Pages)), Reach.Always),
            new("View", "Full screen", ["F11"], FullScreen, Reach.Always),
            new("App", "New notebook", ["<Control><Shift>n"], NewNotebook, Reach.Always),
            new("App", "Notebooks", ["<Alt>Home"], GoHome, Reach.Always),
            new("App", "Export", ["<Control>e"], Export, Reach.Always),
            new("App", "Print this section", ["<Control>p"], Print, Reach.Always),
            new("App", "Settings", ["<Control>comma"], ShowSettings, Reach.Always),
            new("App", "Close", ["<Control>w"], frame.Close, Reach.Always),
            new("App", "Keyboard shortcuts", ["F1"], ShowKeys, Reach.Always),
            new("App", "Stop typing, or put the tool away", ["Escape"], Escape, Reach.Always),
        ];
    }
}
