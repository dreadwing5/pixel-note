using System.Text;
using PixelNote.Notes;

namespace PixelNote.Tests;

[Collection(OneLibrary.Name)]
public sealed class StorageTests : IDisposable
{
    readonly Desk desk = new();

    public void Dispose() => desk.Dispose();

    static void Same(Stroke[] wanted, Stroke[] got)
    {
        Assert.Equal(wanted.Length, got.Length);
        foreach (var (a, b) in wanted.Zip(got))
        {
            Assert.Equal((a.Kind, a.Colour, a.Width, a.Dots.Length), (b.Kind, b.Colour, b.Width, b.Dots.Length));
            foreach (var (p, q) in a.Dots.Zip(b.Dots))
            {
                Assert.Equal(p.X, q.X, 0.006);
                Assert.Equal(p.Y, q.Y, 0.006);
                Assert.Equal(p.Press, q.Press, 0.0002);
                Assert.Equal(p.Ms, q.Ms);
            }
        }
    }

    [Fact]
    public void A_new_notebook_has_one_page_and_knows_it_once()
    {
        Assert.Single(desk.Section.Pages);
        Assert.Single(desk.Reopened().Sections[0].Pages);
    }

    [Fact]
    public void Everything_on_a_page_comes_back_from_the_disk()
    {
        var page = desk.Section.Pages[0];
        var text = new TextItem
        {
            Place = new(40.5, 60, 200, 90),
            HasWidth = true,
            Text = new([
                new Line
                {
                    Kind = LineKind.Title,
                    Side = Side.Centre,
                    Runs = [new("Heading “ä 日本 🙂", new("Gelasio", 22, 0xe03131, bold: true, under: true))],
                },
                new Line
                {
                    Kind = LineKind.Todo,
                    Done = true,
                    Indent = 2,
                    Runs = [new("done ", Look.Usual), new("really", Look.Usual with { Strike = true, Italic = true })],
                },
            ]),
        };
        var table = TableItem.New(2, 3, 300, Look.Usual) with { Place = new(10, 200, 310, 260) };
        table = table.With(1, 2, Passage.Of("cell", Look.Usual));
        var picture = new PictureItem { File = page.AddFile([1, 2, 3], ".png"), Place = new(5, 300, 105, 380) };
        Stroke[] ink =
        [
            Desk.Line(10, 10, 400, 300, PenKind.Fountain),
            Desk.Line(10, 50, 60, 50, PenKind.Marker),
            new(PenKind.Pencil, 0, 0.8, [new(5, 5, 1, 0)]),
        ];
        page.Change(
            page.Leaf with
            {
                Title = "First",
                Marked = true,
                Items = [text, table, picture],
                Ink = ink,
                Paper = new Paper
                {
                    Kind = PaperKind.Real,
                    Colour = 0xfbeed8,
                    Width = 842,
                    Height = 595,
                },
            }
        );

        var back = desk.Reopened().Sections[0].Pages[0];
        back.Load();
        Assert.Null(back.Problem);
        Assert.Equal(("First", true, page.Leaf.Paper), (back.Leaf.Title, back.Leaf.Marked, back.Leaf.Paper));
        var read = Assert.IsType<TextItem>(back.Leaf.Items[0]);
        Assert.Equal((text.Id, text.Place, true), (read.Id, read.Place, read.HasWidth));
        Assert.Equal(text.Text.Lines.SelectMany(l => l.Runs), read.Text.Lines.SelectMany(l => l.Runs));
        Assert.Equal(text.Text.Lines.Select(l => (l.Kind, l.Side, l.Indent, l.Done)), read.Text.Lines.Select(l => (l.Kind, l.Side, l.Indent, l.Done)));
        var grid = Assert.IsType<TableItem>(back.Leaf.Items[1]);
        Assert.Equal(table.Columns, grid.Columns);
        Assert.Equal("cell", grid.Rows[1][2].Text);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(back.FileOf(Assert.IsType<PictureItem>(back.Leaf.Items[2]))));
        Same(ink, back.Leaf.Ink);
    }

    [Fact]
    public void Saving_ink_twice_does_not_change_it()
    {
        Stroke[] ink = [Desk.Line(1.234, 5.678, 401.239, 300.001, PenKind.Fountain, 200)];
        byte[] Round(Stroke[] strokes)
        {
            using var to = new MemoryStream();
            InkMl.Write(to, strokes);
            return to.ToArray();
        }
        var once = Round(ink);
        Assert.Equal(once, Round(InkMl.Read(new MemoryStream(once))));
    }

    [Fact]
    public void Colours_are_readable_in_the_files()
    {
        desk.Section.Pages[0].Save();
        Assert.Contains("\"#3a7bd5\"", File.ReadAllText(Path.Combine(desk.Notebook.Folder, "notebook.json")));
    }

    [Fact]
    public void A_damaged_page_is_shown_as_such_and_never_written_over()
    {
        var folder = desk.Section.Pages[0].Folder;
        Writer.Finish();
        File.WriteAllText(Path.Combine(folder, "page.json"), "{ \"title\": \"half");
        var page = desk.Reopened().Sections[0].Pages[0];
        Assert.NotNull(page.Problem);
        page.Change(page.Leaf with { Title = "new" });
        page.Save();
        Writer.Finish();
        Assert.Equal("{ \"title\": \"half", File.ReadAllText(Path.Combine(folder, "page.json")));
    }

    [Fact]
    public void Damaged_ink_is_never_written_over()
    {
        var page = desk.Section.Pages[0];
        page.Change(page.Leaf.Write(Desk.Line(0, 0, 9, 9)));
        page.Save();
        Writer.Finish();
        var file = Path.Combine(page.Folder, "ink.inkml");
        File.WriteAllText(file, "<ink><trace>1 2");
        var back = desk.Reopened().Sections[0].Pages[0];
        back.Load();
        Assert.False(back.CanChange);
        back.Change(back.Leaf with { Title = "x" });
        back.Save();
        Writer.Finish();
        Assert.Equal("<ink><trace>1 2", File.ReadAllText(file));
    }

    [Fact]
    public void A_page_of_a_later_version_is_not_changed()
    {
        var page = desk.Section.Pages[0];
        page.Change(page.Leaf with { Version = Leaf.Newest + 1 });
        page.Load();
        Assert.False(page.CanChange);
    }

    [Fact]
    public void Lists_that_are_damaged_or_gone_do_not_lose_pages()
    {
        desk.Section.Add(1, new Leaf { Title = "Two" });
        desk.Section.Add(2, new Leaf { Title = "Three" });
        var list = Path.Combine(desk.Section.Folder, "section.json");
        desk.Reopened();
        File.WriteAllText(list, "not json");
        var section = desk.Reopened().Sections[0];
        Assert.Equal(3, section.Pages.Count);
        Assert.True(File.Exists(list + ".damaged"));
    }

    [Fact]
    public void Ink_that_cannot_be_found_because_the_folder_moved_is_not_taken_for_an_empty_page()
    {
        desk.Section.Pages[0].Change(desk.Section.Pages[0].Leaf.Write(Desk.Line(0, 0, 9, 9)));
        var section = desk.Reopened().Sections[0];
        var page = section.Pages[0];
        var away = section.Folder + "-away";
        Directory.Move(section.Folder, away);
        Assert.Throws<FileNotFoundException>(page.ReadInk);
        Directory.Move(away, section.Folder);
        page.Load();
        Assert.Single(page.Leaf.Ink);
    }

    [Fact]
    public async Task Renaming_while_ink_is_read_keeps_the_ink()
    {
        for (var n = 0; n < 20; n++)
        {
            var filled = desk.Section.Add(0, new Leaf().Write(Desk.Line(0, 0, 90, 90, dots: 4000)));
            Assert.Single(filled.Leaf.Ink);
        }
        var section = desk.Reopened().Sections[0];
        var reading = section.Pages.Select(p => p.LoadAsync()).ToArray();
        section.Rename("Other name", 0);
        await Task.WhenAll(reading);
        Assert.All(section.Pages.Take(20), p => Assert.Single(p.Leaf.Ink));
        Assert.All(section.Pages, p => Assert.Null(p.Problem));
    }

    [Fact]
    public void Renaming_moves_the_folders_and_pages_go_on_saving()
    {
        var page = desk.Section.Pages[0];
        page.Change(page.Leaf with { Title = "before" });
        desk.Notebook.Rename("Maths: a/b", 0xc8553d);
        desk.Section.Rename("Lectures", 0x5b8c5a);
        page.Change(page.Leaf with { Title = "after" });
        var back = desk.Reopened();
        Assert.Equal(("Maths: a/b", 0xc8553du, "Lectures"), (back.Name, back.Colour, back.Sections[0].Name));
        Assert.Equal("after", back.Sections[0].Pages[0].Leaf.Title);
        Assert.Single(Directory.GetDirectories(desk.Root));
    }

    [Theory]
    [InlineData("..", "Untitled")]
    [InlineData("  ", "Untitled")]
    [InlineData("a/../b", "a .. b")]
    [InlineData(".hidden", "hidden")]
    public void Names_make_safe_folders(string name, string folder) => Assert.Equal(folder, Files.FolderFor(desk.Root, name));

    [Fact]
    public void Two_notebooks_may_have_the_same_name()
    {
        Library.Add("Physics", 0, new());
        desk.Reopened();
        Assert.Equal(["Physics", "Physics"], Library.Notebooks.Select(n => n.Name));
    }

    [Fact]
    public void Pages_keep_their_order_when_they_are_moved()
    {
        var section = desk.Section;
        section.Pages[0].Change(section.Pages[0].Leaf with { Title = "A" });
        section.Add(1, new Leaf { Title = "B" });
        section.Add(2, new Leaf { Title = "C" });
        section.Move(section.Pages[2], section, 0);
        var other = desk.Notebook.Add("Other", 0, new());
        section.Move(section.Pages[1], other, 0);
        var back = desk.Reopened();
        Assert.Equal(["C", "B"], back.Sections[0].Pages.Select(p => p.Leaf.Title));
        Assert.Equal(["A", ""], back.Sections[1].Pages.Select(p => p.Leaf.Title));
    }

    [Fact]
    public void A_copy_of_a_page_has_its_own_pictures()
    {
        var page = desk.Section.Pages[0];
        page.Change(page.Leaf.Put(new PictureItem { File = page.AddFile([7], ".png"), Place = new(0, 0, 9, 9) }).Write(Desk.Line(0, 0, 5, 5)));
        var copy = desk.Section.Duplicate(page);
        var picture = Assert.IsType<PictureItem>(Assert.Single(copy.Leaf.Items));
        Assert.NotEqual(((PictureItem)page.Leaf.Items[0]).File, picture.File);
        Bin.Throw(page);
        Bin.Empty();
        var back = desk.Reopened().Sections[0].Pages[0];
        back.Load();
        Assert.Equal([7], File.ReadAllBytes(back.FileOf((PictureItem)back.Leaf.Items[0])));
        Assert.Single(back.Leaf.Ink);
    }

    [Fact]
    public void What_cannot_be_written_stays_unsaved_and_is_said()
    {
        if (Environment.IsPrivilegedProcess)
            return;
        var page = desk.Section.Pages[0];
        page.Load();
        var said = "";
        void Listen(string problem) => said = problem;
        Writer.Failed += Listen;
        File.SetUnixFileMode(page.Folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        page.Change(page.Leaf with { Title = "kept" });
        page.Save();
        Writer.Finish();
        File.SetUnixFileMode(page.Folder, UnixFileMode.UserRead | UnixFileMode.UserExecute | UnixFileMode.UserWrite);
        Writer.Failed -= Listen;
        Assert.NotEqual("", said);
        Assert.False(desk.Section.IsSaved);
        Assert.Equal("kept", desk.Reopened().Sections[0].Pages[0].Leaf.Title);
    }

    [Fact]
    public void Nothing_but_known_files_is_left_in_the_folders()
    {
        desk.Section.Pages[0].Change(desk.Section.Pages[0].Leaf.Write(Desk.Line(0, 0, 5, 5)));
        desk.Reopened();
        Assert.Equal(
            ["ink.inkml", "notebook.json", "page.json", "section.json"],
            Directory.GetFiles(desk.Root, "*", SearchOption.AllDirectories).Select(f => Path.GetFileName(f)!).Order()
        );
    }
}
