namespace PixelNote.Notes;

public enum BinKind
{
    Page,
    Section,
    Notebook,
}

/// <summary>bin.json: what was thrown away and where it came from.</summary>
public sealed record BinFile(
    string Id,
    BinKind Kind,
    string Name,
    DateTime Thrown,
    string FolderName,
    int Index,
    string NotebookId,
    string NotebookName,
    string SectionId,
    string SectionName
);

/// <summary>Where deleted pages, sections and notebooks go. Nothing leaves it until the user empties it.</summary>
public static class Bin
{
    const string FileName = "bin.json";

    static string Folder => Path.Combine(Library.Root, ".bin");

    /// <summary>What is in the bin, the newest first.</summary>
    public static IReadOnlyList<BinFile> All =>
        Directory.Exists(Folder) ? [.. Directory.EnumerateDirectories(Folder).Select(Read).OfType<BinFile>().OrderByDescending(b => b.Thrown)] : [];

    static BinFile? Read(string folder)
    {
        try
        {
            return Files.Read(Path.Combine(folder, FileName), NoteShapes.Default.BinFile);
        }
        // NOTE: what was thrown away is still there, so it is offered under the name of its folder, and put into a notebook of its own.
        catch (Exception e) when (e is System.Text.Json.JsonException or IOException or InvalidDataException)
        {
            const string Found = "Found in the trash";
            if (Directory.EnumerateDirectories(folder).FirstOrDefault() is not { } inside)
                return null;
            var kind =
                File.Exists(Path.Combine(inside, Notebook.FileName)) ? BinKind.Notebook
                : File.Exists(Path.Combine(inside, Section.FileName)) ? BinKind.Section
                : BinKind.Page;
            var name = Path.GetFileName(inside);
            return new(Path.GetFileName(folder), kind, name, Directory.GetCreationTimeUtc(folder), name, 0, "", Found, "", Found);
        }
    }

    static string PathOf(BinFile thrown) => Path.Combine(Folder, thrown.Id, thrown.FolderName);

    /// <summary>False once it was put back or the bin was emptied.</summary>
    public static bool Has(BinFile thrown) => Directory.Exists(PathOf(thrown));

    static BinFile Throw(string folder, BinFile entry)
    {
        Files.Write(Path.Combine(Folder, entry.Id, FileName), entry, NoteShapes.Default.BinFile);
        Directory.Move(folder, PathOf(entry));
        return entry;
    }

    public static BinFile Throw(Page page)
    {
        page.Save();
        Writer.Finish();
        var (section, index) = (page.Section, page.Section.IndexOf(page));
        var name = page.Leaf.Name is { Length: > 0 } called ? called : $"Page {index + 1}";
        var entry = Throw(
            page.Folder,
            new(Item.NewId(), BinKind.Page, name, DateTime.UtcNow, page.FolderName, index, section.Notebook.Id, section.Notebook.Name, section.Id, section.Name)
        );
        section.Forget(page);
        return entry;
    }

    public static BinFile Throw(Section section)
    {
        section.Save();
        Writer.Finish();
        var notebook = section.Notebook;
        var index = notebook.Sections.ToList().IndexOf(section);
        var entry = Throw(
            section.Folder,
            new(Item.NewId(), BinKind.Section, section.Name, DateTime.UtcNow, section.FolderName, index, notebook.Id, notebook.Name, section.Id, section.Name)
        );
        notebook.Forget(section);
        return entry;
    }

    public static BinFile Throw(Notebook notebook)
    {
        foreach (var section in notebook.Sections)
            section.Save();
        Writer.Finish();
        var entry = Throw(
            notebook.Folder,
            new(Item.NewId(), BinKind.Notebook, notebook.Name, DateTime.UtcNow, notebook.FolderName, 0, notebook.Id, notebook.Name, "", "")
        );
        Library.Forget(notebook);
        return entry;
    }

    /// <summary>Puts something back where it was. If its section or notebook is gone, one with the same name is made. Returns the section it is in, or the first one of a notebook.</summary>
    public static (Section Section, Page? Page) Restore(BinFile thrown)
    {
        Writer.Finish();
        if (thrown.Kind == BinKind.Notebook)
        {
            var folder = Files.FolderFor(Library.Root, thrown.FolderName);
            Directory.Move(PathOf(thrown), Path.Combine(Library.Root, folder));
            var back = Library.ReadNotebook(folder);
            Library.Insert(back);
            if (back.Sections.Count == 0)
                back.Add("Notes", back.Colour, new());
            Forget(thrown);
            return (back.Sections[0], null);
        }
        var notebook = Library.Notebooks.FirstOrDefault(n => n.Id == thrown.NotebookId) ?? Library.AddEmpty(thrown.NotebookName, 0x3a7bd5);
        if (thrown.Kind == BinKind.Section)
        {
            var folder = Files.FolderFor(notebook.Folder, thrown.FolderName);
            Directory.Move(PathOf(thrown), Path.Combine(notebook.Folder, folder));
            var file = Files.Read(Path.Combine(notebook.Folder, folder, Section.FileName), NoteShapes.Default.SectionFile);
            var back = new Section(notebook, folder, file);
            notebook.Insert(thrown.Index, back);
            Forget(thrown);
            return (back, null);
        }
        var section = notebook.Sections.FirstOrDefault(s => s.Id == thrown.SectionId) ?? notebook.AddEmpty(thrown.SectionName, notebook.Colour);
        // NOTE: the pages have to be known before the folder comes back, or this one would be read twice.
        _ = section.Pages;
        Directory.Move(PathOf(thrown), Path.Combine(section.Folder, thrown.FolderName));
        var page = Page.Read(section, thrown.FolderName);
        section.Insert(thrown.Index, page);
        Forget(thrown);
        return (section, page);
    }

    static void Forget(BinFile thrown) => Directory.Delete(Path.Combine(Folder, thrown.Id), true);

    /// <summary>Deletes everything in the bin for good.</summary>
    public static void Empty()
    {
        if (Directory.Exists(Folder))
            Directory.Delete(Folder, true);
    }
}
