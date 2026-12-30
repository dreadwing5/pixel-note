using PixelNote.Notes;

namespace PixelNote.Tests;

[Collection(OneLibrary.Name)]
public sealed class BinTests : IDisposable
{
    readonly Desk desk = new();

    public void Dispose() => desk.Dispose();

    [Fact]
    public void A_page_comes_back_to_its_place()
    {
        desk.Section.Add(1, new Leaf { Title = "B" });
        desk.Section.Add(2, new Leaf { Title = "C" });
        var thrown = Bin.Throw(desk.Section.Pages[1]);
        Assert.Equal(["", "C"], desk.Section.Pages.Select(p => p.Leaf.Title));
        Bin.Restore(thrown);
        Assert.Equal(["", "B", "C"], desk.Reopened().Sections[0].Pages.Select(p => p.Leaf.Title));
        Assert.Empty(Bin.All);
    }

    [Fact]
    public void A_page_that_was_just_written_on_is_saved_before_it_is_thrown_away()
    {
        var page = desk.Section.Pages[0];
        page.Change(page.Leaf.Write(Desk.Line(0, 0, 5, 5)) with { Title = "late" });
        var back = Bin.Restore(Bin.Throw(page)).Page!;
        back.Load();
        Assert.Equal(("late", 1), (back.Leaf.Title, back.Leaf.Ink.Length));
    }

    [Fact]
    public void A_page_whose_section_and_notebook_are_gone_comes_back_in_new_ones()
    {
        desk.Section.Pages[0].Change(desk.Section.Pages[0].Leaf with { Title = "alone" });
        var page = Bin.Throw(desk.Section.Pages[0]);
        Bin.Throw(desk.Notebook);
        Assert.Empty(Library.Notebooks);
        var (section, back) = Bin.Restore(page);
        Assert.Equal(("Physics", "Notes", "alone"), (section.Notebook.Name, section.Name, back!.Leaf.Title));
        Assert.Single(section.Pages);
    }

    [Fact]
    public void Sections_and_notebooks_come_back()
    {
        desk.Notebook.Add("Second", 0x123456, new());
        var thrown = Bin.Throw(desk.Section);
        Assert.Single(desk.Notebook.Sections);
        Assert.Equal("Notes", Bin.Restore(thrown).Section.Name);
        Assert.Equal(["Notes", "Second"], desk.Notebook.Sections.Select(s => s.Name));
        Bin.Restore(Bin.Throw(desk.Notebook));
        Assert.Equal(["Notes", "Second"], desk.Reopened().Sections.Select(s => s.Name));
    }

    [Fact]
    public void The_bin_is_not_a_notebook_and_can_be_emptied()
    {
        Bin.Throw(desk.Section.Pages[0]);
        desk.Reopened();
        Assert.Single(Library.Notebooks);
        Assert.Equal("Page 1", Assert.Single(Bin.All).Name);
        Bin.Empty();
        Assert.Empty(Bin.All);
    }

    [Fact]
    public void A_damaged_entry_does_not_hide_the_others_and_can_be_put_back()
    {
        desk.Section.Add(1, new Leaf());
        var first = Bin.Throw(desk.Section.Pages[1]);
        Bin.Throw(desk.Section.Pages[0]);
        File.WriteAllText(desk.FileOf("Notes", ".bin", first.Id, "bin.json"), "{");
        Assert.Equal(2, Bin.All.Count);
        Assert.NotNull(Bin.Restore(Bin.All.Single(b => b.Id == first.Id)).Page);
        Assert.Single(Bin.All);
    }
}
