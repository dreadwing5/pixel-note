using PixelNote.Data;
using PixelNote.Draw;
using PixelNote.Notes;

namespace PixelNote.Ui;

/// <summary>Writes pages as one PDF or as pictures.</summary>
static class ExportDialog
{
    const string AsPdf = "pdf",
        AsPictures = "png";

    const string InOnePiece = "One long page";

    /// <summary>The size infinite pages are cut into, or null when they stay in one piece.</summary>
    public static (double Width, double Height)? Sheet =>
        Paper.Sizes.FirstOrDefault(s => s.Name == Store.Settings.SheetSize) is { Name: not null } size ? (size.Width, size.Height) : null;

    /// <summary>Lets the user choose the size of the paper for infinite pages. It is kept for the next time and for the printer.</summary>
    static Gtk.Widget SheetChoice()
    {
        var holder = Parts.Across(12, Parts.Words("Paper for a PDF", "quiet"));
        Gtk.Widget? button = null;
        void Fill()
        {
            if (button is not null)
                holder.Remove(button);
            button = Parts.Choice(
                Store.Settings.SheetSize,
                "Size of the sheets for infinite pages",
                Parts.Menu([
                    .. Paper
                        .Sizes.Select(s => s.Name)
                        .Append(InOnePiece)
                        .Select(name => Parts.Tick(name, name == Store.Settings.SheetSize, () =>
                            {
                                Store.Settings.SheetSize = name;
                                Store.SaveSettings();
                                Parts.Later(0, Fill);
                            })),
                ])
            );
            holder.Append(button);
        }
        Fill();
        holder.MarginTop = 8;
        return holder;
    }

    /// <param name="choices">What can be exported: how it is offered, what the file is called and the pages.</param>
    /// <param name="busy">Shows that it takes a while, unless there are no words for it, and gives what ends that.</param>
    public static async Task Show(
        Gtk.Window over,
        (string Words, string Name, Func<IReadOnlyList<Page>> Pages)[] choices,
        Func<string, Action> busy,
        Action<string, string> done
    )
    {
        var chosen = choices[0];
        var inside = Parts.Down(6);
        Gtk.CheckButton? first = null;
        foreach (var choice in choices)
        {
            var button = Gtk.CheckButton.NewWithLabel(choice.Words);
            button.SetGroup(first);
            first ??= button;
            button.Active = choice == chosen;
            button.OnToggled += (_, _) =>
            {
                if (button.Active)
                    chosen = choice;
            };
            inside.Append(button.Kept());
        }
        // NOTE: only infinite pages need a size to be cut into, the others have their own.
        var needsSize = choices.Any(c => c.Pages().Any(p => p.Leaf.Paper.Endless));
        if (needsSize)
            inside.Append(SheetChoice());
        var answer = await Dialogs.Choose(over, "Export", "", choices.Length > 1 || needsSize ? inside : null, AsPdf, (AsPictures, "Pictures"), (AsPdf, "PDF"));
        if (answer == Dialogs.Cancel)
            return;
        // NOTE: a list of its own, because pages can be added or moved while this runs.
        List<Page> pages = [.. chosen.Pages()];
        if (answer == AsPdf)
        {
            if (await Dialogs.PickTarget(over, $"{chosen.Name}.pdf") is { } file)
                await Save(file, $"Saved as {Path.GetFileName(file)}", () => Export.Pdf(pages, file, Sheet));
        }
        else if (pages.Count == 1)
        {
            if (await Dialogs.PickTarget(over, $"{chosen.Name}.png") is { } file)
                await Save(file, $"Saved as {Path.GetFileName(file)}", () => Export.Pictures(pages, _ => file));
        }
        else if (await Dialogs.PickFolder(over, "Where the pictures go", null) is { } parent)
        {
            var folder = Path.Combine(parent, Files.FolderFor(parent, chosen.Name));
            Directory.CreateDirectory(folder);
            var digits = $"{pages.Count}".Length;
            await Save(folder, $"{pages.Count} pictures saved in {Path.GetFileName(folder)}", () =>
                Export.Pictures(pages, n => Path.Combine(folder, $"{(n + 1).ToString().PadLeft(digits, '0')}.png"))
            );
        }

        async Task Save(string target, string words, Func<Task> write)
        {
            var end = busy(pages.Count > Export.Quick ? $"Exporting {pages.Count} pages…" : "");
            try
            {
                await write();
            }
            finally
            {
                end();
            }
            var unread = pages.Count(p => p.Problem is not null);
            done(target, unread == 0 ? words : $"{words}, but {unread} could not be read");
        }
    }
}
