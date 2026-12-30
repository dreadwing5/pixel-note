namespace PixelNote.Notes;

/// <summary>A page and its folder: page.json, ink.inkml and the pictures in files.</summary>
public sealed class Page(Section section, string folderName, Leaf leaf, string? problem = null)
{
    const string LeafFile = "page.json",
        InkFile = "ink.inkml";

    volatile Leaf saved = leaf;
    Task? reading;

    /// <summary>What a page whose file could not be read is shown as.</summary>
    public string? Problem { get; private set; } = problem;
    public Section Section { get; internal set; } = section;
    public string FolderName => folderName;
    public string Folder => Path.Combine(Section.Folder, folderName);
    public string Id => folderName;

    /// <summary>What is on the page now. Without its ink until that is there.</summary>
    public Leaf Leaf { get; private set; } = leaf;

    /// <summary>Whether the ink has been read. Until then the page is shown but cannot be changed.</summary>
    public bool HasInk { get; private set; }
    public bool CanChange => HasInk && Problem is null && Leaf.Version <= Leaf.Newest;
    public bool IsSaved => ReferenceEquals(saved, Leaf);

    public string FileOf(PictureItem picture) => Path.Combine(Folder, "files", picture.File);

    internal static Page Read(Section section, string folderName)
    {
        var file = Path.Combine(section.Folder, folderName, LeafFile);
        try
        {
            return new(section, folderName, Files.Read(file, NoteShapes.Default.Leaf));
        }
        // NOTE: a page that cannot be read is still shown, and never written over, so that it can be rescued.
        catch (Exception e)
            when (e is System.Text.Json.JsonException or IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
        {
            return new(section, folderName, new Leaf(), "This page could not be read. Its files are left as they are.") { HasInk = true };
        }
    }

    /// <summary>Makes a page of what it is given and writes it at once.</summary>
    internal static Page Create(Section section, Leaf leaf)
    {
        var page = new Page(section, Item.NewId(), leaf) { HasInk = true };
        page.WriteLeaf(leaf);
        if (leaf.Ink.Length > 0)
            page.WriteInk(leaf.Ink);
        return page;
    }

    /// <summary>Reads the ink from the disk. This may run on any thread; Take puts it on the page.</summary>
    public Stroke[] ReadInk()
    {
        var folder = Folder;
        var file = Path.Combine(folder, InkFile);
        if (!File.Exists(file))
            // NOTE: if the page itself is gone too, its folder was moved meanwhile. Taking that for a page without ink would lose the ink at the next save.
            return File.Exists(Path.Combine(folder, LeafFile)) ? [] : throw new FileNotFoundException("The page is not there any more.");
        using var from = File.OpenRead(file);
        return InkMl.Read(from);
    }

    public void Take(Stroke[] ink)
    {
        if (HasInk)
            return;
        saved = Leaf = Leaf with { Ink = ink };
        HasInk = true;
    }

    /// <summary>Reads the ink now, if it is not there yet.</summary>
    public void Load()
    {
        if (HasInk)
            return;
        try
        {
            Take(ReadInk());
        }
        catch (Exception)
        {
            Fail();
        }
    }

    /// <summary>Reads the ink away from the window, if it is not there yet.</summary>
    public Task LoadAsync() => HasInk ? Task.CompletedTask : reading ??= ReadAsync();

    async Task ReadAsync()
    {
        try
        {
            Take(await Task.Run(ReadInk));
        }
        // NOTE: the folder may just have got another name, so it is tried once more where it is now.
        catch (IOException)
        {
            Load();
        }
        catch (Exception)
        {
            Fail();
        }
        reading = null;
    }

    void Fail()
    {
        if (!HasInk)
            (Problem, HasInk) = ("The ink of this page could not be read. Its files are left as they are.", true);
    }

    public void Change(Leaf to) => Leaf = to.Fitted() with { Changed = DateTime.UtcNow };

    /// <summary>Writes what changed since the last time, in the background.</summary>
    public void Save()
    {
        if (IsSaved || !CanChange)
            return;
        var (before, now) = (saved, Leaf);
        saved = now;
        Writer.Do(
            () =>
            {
                if (!ReferenceEquals(before.Ink, now.Ink))
                    WriteInk(now.Ink);
                WriteLeaf(now);
            },
            // NOTE: goes back to what is certainly on the disk, so the next try writes all of it again.
            () => saved = before
        );
    }

    void WriteLeaf(Leaf leaf) => Files.Write(Path.Combine(Folder, LeafFile), leaf, NoteShapes.Default.Leaf);

    void WriteInk(Stroke[] ink) => Files.Write(Path.Combine(Folder, InkFile), to => InkMl.Write(to, ink));

    /// <summary>Copies a picture into the page's folder. Returns the name it has there.</summary>
    public string AddFile(byte[] content, string ending)
    {
        var name = $"{Item.NewId()}{ending}";
        Files.Write(Path.Combine(Folder, "files", name), to => to.Write(content));
        return name;
    }

    /// <summary>Brings the pictures along when something from another page is put on this one.</summary>
    public Item Adopt(Item item, Page from)
    {
        if (item is PictureItem picture && from != this)
            return picture with { Id = Item.NewId(), File = AddFile(File.ReadAllBytes(from.FileOf(picture)), Path.GetExtension(picture.File)) };
        return item with { Id = Item.NewId() };
    }
}
