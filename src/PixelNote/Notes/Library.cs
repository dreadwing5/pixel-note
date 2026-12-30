namespace PixelNote.Notes;

/// <summary>Part of a notebook: a folder with a folder for each page.</summary>
public sealed class Section
{
    internal const string FileName = "section.json";

    readonly Lock reading = new();
    string[] order;
    List<Page>? pages;

    public Notebook Notebook { get; }
    public string FolderName { get; private set; }
    public string Folder => Path.Combine(Notebook.Folder, FolderName);
    public string Id { get; }
    public string Name { get; private set; }
    public uint Colour { get; private set; }

    internal Section(Notebook notebook, string folderName, SectionFile file) =>
        (Notebook, FolderName, Id, Name, Colour, order) = (notebook, folderName, file.Id, file.Name, file.Colour, file.Pages);

    /// <summary>The pages in their order. They are read the first time somebody asks.</summary>
    public IReadOnlyList<Page> Pages
    {
        get
        {
            lock (reading)
                return pages ??= ReadPages();
        }
    }

    /// <summary>How many pages there are, without reading them.</summary>
    public int Count => pages?.Count ?? Library.Folders(Folder, "page.json").Count();

    /// <summary>The pages as they are now, for work on another thread.</summary>
    public Page[] Snapshot()
    {
        lock (reading)
            return [.. Pages];
    }

    List<Page> ReadPages()
    {
        // NOTE: a page that is missing from the list is put at the end and not left out, so a page can never vanish because of a damaged list.
        var there = Library.Folders(Folder, "page.json").ToHashSet();
        var names = order.Where(there.Contains).Concat(there.Except(order).Order()).ToList();
        return [.. names.AsParallel().AsOrdered().Select(name => Page.Read(this, name))];
    }

    internal void Write()
    {
        order = pages is null ? order : [.. pages.Select(p => p.FolderName)];
        Files.Write(Path.Combine(Folder, FileName), new SectionFile(Id, Name, Colour, order), NoteShapes.Default.SectionFile);
    }

    public void Rename(string name, uint colour)
    {
        Writer.Finish();
        if (name != Name)
        {
            var folder = Files.FolderFor(Notebook.Folder, name);
            Directory.Move(Folder, Path.Combine(Notebook.Folder, folder));
            FolderName = folder;
        }
        (Name, Colour) = (name, colour);
        Write();
        Notebook.Write();
    }

    public Page Add(int at, Leaf leaf)
    {
        // NOTE: the pages have to be known before the new folder is there, or this one would be read as well and be in the list twice.
        _ = Pages;
        var page = Page.Create(this, leaf);
        Insert(at, page);
        return page;
    }

    /// <summary>A copy of a page, right after it, with its pictures.</summary>
    public Page Duplicate(Page page)
    {
        page.Load();
        var copy = Add(IndexOf(page) + 1, page.Leaf with { Items = [], Ink = page.Leaf.Ink, Marked = false, Created = DateTime.UtcNow });
        copy.Change(copy.Leaf with { Items = [.. page.Leaf.Items.Select(i => copy.Adopt(i, page))] });
        copy.Save();
        return copy;
    }

    public int IndexOf(Page page) => ((List<Page>)Pages).IndexOf(page);

    /// <summary>Moves a page to a place in this or another section.</summary>
    public void Move(Page page, Section to, int at)
    {
        Writer.Finish();
        _ = (Pages, to.Pages);
        if (to != this)
            Directory.Move(page.Folder, Path.Combine(to.Folder, page.FolderName));
        lock (reading)
            pages!.Remove(page);
        page.Section = to;
        to.Insert(at, page);
        if (to != this)
            Write();
    }

    /// <summary>Takes a page out of the list. Its folder has to be moved away by the caller.</summary>
    internal void Forget(Page page)
    {
        _ = Pages;
        lock (reading)
            pages!.Remove(page);
        Write();
    }

    internal void Insert(int at, Page page)
    {
        _ = Pages;
        lock (reading)
            pages!.Insert(Math.Clamp(at, 0, pages.Count), page);
        Write();
    }

    public bool IsSaved => pages?.TrueForAll(p => p.IsSaved || !p.CanChange) ?? true;

    public void Save() => pages?.ForEach(p => p.Save());
}

/// <summary>A notebook: a folder with a folder for each section.</summary>
public sealed class Notebook
{
    internal const string FileName = "notebook.json";

    readonly List<Section> sections = [];

    public string FolderName { get; private set; }
    public string Folder => Path.Combine(Library.Root, FolderName);
    public string Id { get; }
    public string Name { get; private set; }
    public uint Colour { get; private set; }
    public DateTime Created { get; }
    public IReadOnlyList<Section> Sections => sections;

    internal Notebook(string folderName, NotebookFile file)
    {
        (FolderName, Id, Name, Colour, Created) = (folderName, file.Id, file.Name, file.Colour, file.Created);
        var there = Library.Folders(Folder, Section.FileName).ToHashSet();
        foreach (var name in file.Sections.Where(there.Contains).Concat(there.Except(file.Sections).Order()))
            sections.Add(
                new(
                    this,
                    name,
                    Library.ReadOrRebuild(Path.Combine(Folder, name, Section.FileName), NoteShapes.Default.SectionFile, new(Item.NewId(), name, Colour, []))
                )
            );
    }

    internal void Write() =>
        Files.Write(
            Path.Combine(Folder, FileName),
            new NotebookFile(Id, Name, Colour, Created, [.. sections.Select(s => s.FolderName)]),
            NoteShapes.Default.NotebookFile
        );

    public void Rename(string name, uint colour)
    {
        Writer.Finish();
        if (name != Name)
        {
            var folder = Files.FolderFor(Library.Root, name);
            Directory.Move(Folder, Path.Combine(Library.Root, folder));
            FolderName = folder;
        }
        (Name, Colour) = (name, colour);
        Write();
    }

    /// <summary>A new section with one page in it.</summary>
    public Section Add(string name, uint colour, Paper paper)
    {
        var section = AddEmpty(name, colour);
        section.Add(0, new Leaf { Paper = paper }.Fitted());
        return section;
    }

    internal Section AddEmpty(string name, uint colour)
    {
        var section = new Section(this, Files.FolderFor(Folder, name), new(Item.NewId(), name, colour, []));
        section.Write();
        sections.Add(section);
        Write();
        return section;
    }

    public void Move(Section section, int at)
    {
        sections.Remove(section);
        sections.Insert(Math.Clamp(at, 0, sections.Count), section);
        Write();
    }

    internal void Forget(Section section)
    {
        sections.Remove(section);
        Write();
    }

    internal void Insert(int at, Section section)
    {
        sections.Insert(Math.Clamp(at, 0, sections.Count), section);
        Write();
    }
}

/// <summary>All notebooks: plain folders in one folder, readable without this app.</summary>
public static class Library
{
    static readonly List<Notebook> notebooks = [];

    public static string Root { get; private set; } = "";
    public static IReadOnlyList<Notebook> Notebooks => notebooks;

    public static void Open(string root)
    {
        Root = Path.GetFullPath(root);
        Directory.CreateDirectory(Root);
        notebooks.Clear();
        notebooks.AddRange(Folders(Root, Notebook.FileName).Order().Select(ReadNotebook));
    }

    internal static Notebook ReadNotebook(string folder) =>
        new(
            folder,
            ReadOrRebuild(
                Path.Combine(Root, folder, Notebook.FileName),
                NoteShapes.Default.NotebookFile,
                new(Item.NewId(), folder, 0x3a7bd5, DateTime.UtcNow, [])
            )
        );

    /// <summary>The names of the folders in a folder that hold a certain file.</summary>
    internal static IEnumerable<string> Folders(string inside, string holding) =>
        Directory.Exists(inside)
            ? Directory
                .EnumerateDirectories(inside)
                .Where(d => File.Exists(Path.Combine(d, holding)))
                .Select(d => Path.GetFileName(d)!)
                .Where(n => !n.StartsWith('.'))
            : [];

    /// <summary>Reads the list of a notebook or section. A damaged one is put aside and made anew, as the folders themselves tell what is there.</summary>
    internal static T ReadOrRebuild<T>(string file, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> shape, T anew)
        where T : class
    {
        try
        {
            return Files.Read(file, shape);
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidDataException)
        {
            File.Move(file, file + ".damaged", true);
            Files.Write(file, anew, shape);
            return anew;
        }
    }

    /// <summary>A new notebook with one section and one page.</summary>
    public static Notebook Add(string name, uint colour, Paper paper)
    {
        var notebook = AddEmpty(name, colour);
        notebook.Add("Notes", colour, paper);
        return notebook;
    }

    internal static Notebook AddEmpty(string name, uint colour)
    {
        var folder = Files.FolderFor(Root, name);
        Files.Write(
            Path.Combine(Root, folder, Notebook.FileName),
            new NotebookFile(Item.NewId(), name, colour, DateTime.UtcNow, []),
            NoteShapes.Default.NotebookFile
        );
        var notebook = ReadNotebook(folder);
        notebooks.Add(notebook);
        return notebook;
    }

    internal static void Forget(Notebook notebook) => notebooks.Remove(notebook);

    internal static void Insert(Notebook notebook) => notebooks.Add(notebook);
}
