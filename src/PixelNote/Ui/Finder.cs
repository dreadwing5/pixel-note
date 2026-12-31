using PixelNote.Notes;

namespace PixelNote.Ui;

/// <summary>A field to find words in all notebooks, and the pages they are on.</summary>
sealed class Finder
{
    const uint WaitMs = 180;
    const int MostHits = 300;

    readonly Gtk.Entry entry = Gtk.Entry.New();
    readonly Gtk.Label said = Parts.Wrapped("", "quiet", "small");
    readonly Listing<Hit> list;
    readonly Func<Notebook?> first;
    readonly Action<Hit, string> open;
    readonly Action look;

    IReadOnlyList<Hit> hits = [];
    CancellationTokenSource running = new();
    int at = -1;

    public Gtk.Box Widget { get; }
    public string Words => entry.GetText().Trim();

    /// <summary>The words changed.</summary>
    public event Action? Changed;

    /// <param name="first">The notebook whose pages come first.</param>
    public Finder(Func<Notebook?> first, Action<Hit, string> open)
    {
        (this.first, this.open) = (first, open);
        list = new(hit => (Draw(hit), true), hit => Choose(hits.ToList().IndexOf(hit)));
        entry.PlaceholderText = "Find in your notes";
        entry.SetIconFromIconName(Gtk.EntryIconPosition.Primary, "pixel-find-symbolic");
        entry.OnNotify += (_, change) =>
        {
            if (change.Pspec.GetName() == "text")
                Typed();
        };
        entry.OnActivate += (_, _) => Step(1);
        look = Parts.Calm(WaitMs, () => Parts.Go(Look, Say));
        list.Widget.Visible = false;
        Widget = Parts.Down(8, entry, said, list.Widget);
        Say("");
    }

    /// <summary>Puts a button at the end of the field, in the middle of its height.</summary>
    public void PutBeside(Gtk.Widget button)
    {
        (entry.Hexpand, entry.Valign) = (true, Gtk.Align.Center);
        Widget.Remove(entry);
        Widget.Prepend(Parts.Across(8, entry, button));
    }

    public void Focus()
    {
        entry.GrabFocus();
        entry.SelectRegion(0, -1);
    }

    public void Clear() => entry.SetText("");

    /// <summary>Goes to the next page that was found, or the one before.</summary>
    public void Step(int by)
    {
        if (hits.Count > 0)
            Choose((Math.Max(at, by < 0 ? 0 : -1) + by + hits.Count) % hits.Count);
    }

    void Choose(int which)
    {
        at = which;
        open(hits[at], Words);
    }

    void Say(string words)
    {
        said.SetText(words);
        said.Visible = words != "";
    }

    void Typed()
    {
        list.Widget.Visible = Words != "";
        Changed?.Invoke();
        look();
    }

    /// <summary>Looks again, because the notes have changed.</summary>
    public void Refresh()
    {
        if (Words != "")
            look();
    }

    async Task Look()
    {
        running.Cancel();
        var mine = running = new();
        var (words, open) = (Words, first());
        var sections = Library.Notebooks.OrderByDescending(n => n == open).SelectMany(n => n.Sections).ToList();
        var found = await Task.Run(() => Search.In(sections, words, mine.Token).Take(MostHits).ToList(), mine.Token);
        if (mine.IsCancellationRequested)
            return;
        (hits, at) = (found, -1);
        list.Set(found);
        Say(
            words == "" ? ""
            : found.Count == 0 ? "Nothing found. Only typed words can be found for now, not handwriting."
            : found.Count == 1 ? "1 page"
            : $"{found.Count} pages"
        );
    }

    static Gtk.Widget Draw(Hit hit)
    {
        var leaf = hit.Page.Leaf;
        var name = Parts.Words(leaf.Name is { Length: > 0 } called ? called : $"Page {hit.Number}");
        var where = Parts.Words($"{hit.Section.Notebook.Name} / {hit.Section.Name}", "quiet", "small");
        name.Ellipsize = where.Ellipsize = Pango.EllipsizeMode.End;
        var line = Parts.Wrapped("", "small");
        static string Safe(string text) => GLib.Functions.MarkupEscapeText(text, -1);
        line.SetMarkup($"{Safe(hit.Before)}<b>{Safe(hit.Found)}</b>{Safe(hit.After)}");
        (line.Lines, line.Ellipsize) = (2, Pango.EllipsizeMode.End);
        var row = Parts.Down(1, name, line, where);
        row.AddCssClass("item");
        return row;
    }
}
