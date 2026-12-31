using PixelNote.Draw;
using PixelNote.Notes;

namespace PixelNote.Tests;

/// <summary>Everything that is drawn or measured. Pango is not made for several threads, so these run with the library's.</summary>
[Collection(OneLibrary.Name)]
public sealed class PageTests : IDisposable
{
    readonly Desk desk = new();

    public void Dispose() => desk.Dispose();

    [Fact]
    public void Text_stands_on_the_lines_of_the_paper()
    {
        var paper = new Paper { Kind = PaperKind.Lines };
        foreach (var y in new[] { 0.0, 33, 81, 200.5 })
        {
            var item = PageArt.Fit(Desk.Text("one\ntwo", 50, y), paper);
            var from = (item.Place.Y0 - paper.FirstRule!.Value) / paper.Spacing;
            Assert.Equal(Math.Round(from), from, 6);
            Assert.Equal(2 * paper.Spacing, item.Place.Height, 0.5);
        }
    }

    [Fact]
    public void Text_never_goes_past_the_edge_of_the_page()
    {
        var paper = new Paper();
        var item = PageArt.Fit(Desk.Text(string.Join(' ', Enumerable.Repeat("word", 200)), 300), paper);
        Assert.True(item.Place.X1 <= paper.Width);
        Assert.True(item.Place.Height > 10 * paper.Spacing);
    }

    [Fact]
    public void A_place_in_the_text_and_back_is_the_same_place()
    {
        var text = Desk.Text("The quick brown fox jumps over the lazy dog and runs far away from here\n- list\nend", 50);
        var set = PageArt.Set(text, new Paper());
        for (var line = 0; line < text.Text.Lines.Length; line++)
        for (var at = 0; at < text.Text.Lines[line].Length; at++)
        {
            var (x, y, height) = set.CaretAt(new(line, at));
            Assert.Equal(new Spot(line, at), set.SpotAt(x + 0.5, y + height / 2));
        }
    }

    [Fact]
    public void Words_are_found_where_they_are()
    {
        var set = PageArt.Set(Desk.Text("one Two\ntwo"), new Paper());
        Assert.Equal(2, set.Find("two").Count());
        Assert.Empty(set.Find("three"));
    }

    [Fact]
    public void An_infinite_page_grows_and_shrinks_with_what_is_on_it()
    {
        var leaf = new Leaf { Paper = new Paper { Endless = true } }.Fitted();
        var larger = leaf.Write(Desk.Line(0, 0, 2000, 3000)).Fitted();
        Assert.True(larger.Paper.Width > 2000);
        Assert.True(larger.Paper.Height > 3000);
        Assert.Equal(leaf.Paper, (larger with { Ink = [] }).Fitted().Paper);
    }

    [Fact]
    public void Text_keeps_its_lines_while_an_infinite_page_grows()
    {
        var text = Desk.Text(string.Join(' ', Enumerable.Repeat("words", 200)));
        var paper = new Paper { Endless = true };
        Assert.Equal(PageArt.Set(text, paper).Height, PageArt.Set(text, paper with { Width = 5000 }).Height);
    }

    [Fact]
    public void An_infinite_page_is_cut_into_sheets_between_its_lines()
    {
        var leaf = new Leaf { Paper = new Paper { Endless = true } };
        Assert.Equal(new(0, 842, 1), Assert.Single(Export.Sheets(leaf.Write(Desk.Line(10, 10, 500, 700)), 595, 842)));

        var written = leaf.Write([.. Enumerable.Range(0, 60).Select(n => Desk.Line(20, 20 + n * 40, 400, 45 + n * 40))]);
        var sheets = Export.Sheets(written, 595, 842);
        Assert.Equal(3, sheets.Count);
        Assert.All(sheets, s => Assert.DoesNotContain(written.Ink, i => i.Bounds.Y0 < s.From && i.Bounds.Y1 > s.From));
        Assert.All(sheets.Zip(sheets.Skip(1)), two => Assert.Equal(two.First.To, two.Second.From));

        Assert.InRange(Export.Sheets(leaf.Write(Desk.Line(0, 10, 1150, 20)), 595, 842)[0].Scale, 0.4, 0.51);
    }

    [Fact]
    public void Only_what_is_different_is_drawn_anew()
    {
        var leaf = new Leaf { Items = [Desk.Text("a")], Ink = [Desk.Line(0, 0, 9, 9)] };
        var more = leaf.Write(Desk.Line(200, 200, 220, 220));
        var area = Assert.Single(more.ChangedFrom(leaf)!);
        Assert.True(area.Holds(210, 210));
        Assert.Null((leaf with { Paper = new Paper { Kind = PaperKind.Grid } }).ChangedFrom(leaf));
    }

    [Fact]
    public void Tables_grow_and_shrink_by_rows_and_columns()
    {
        var table = TableItem.New(2, 2, 200, Look.Usual).With(1, 1, Passage.Of("x", Look.Usual));
        var wider = table.AddColumn(1).AddRow(1);
        Assert.Equal((3, 3, 200.0), (wider.Rows.Length, wider.Columns.Length, Math.Round(wider.Columns.Sum(), 6)));
        Assert.Equal("x", wider.Rows[2][2].Text);
        Assert.Equal("x", wider.DropRow(0).DropColumn(0).Rows[1][1].Text);
    }

    [Theory]
    [InlineData(PaperKind.Blank)]
    [InlineData(PaperKind.Lines)]
    [InlineData(PaperKind.Grid)]
    [InlineData(PaperKind.Dots)]
    [InlineData(PaperKind.Cornell)]
    [InlineData(PaperKind.Music)]
    [InlineData(PaperKind.Real)]
    public async Task Every_paper_can_be_exported(PaperKind kind)
    {
        var page = desk.Section.Pages[0];
        page.Change(
            page.Leaf with
            {
                Paper = new Paper { Kind = kind, Colour = Paper.Colours[^1].Colour },
                Items = [Desk.Text("Hello export")],
                Ink = [Desk.Line(20, 20, 200, 200, PenKind.Fountain), Desk.Line(20, 90, 90, 90, PenKind.Marker)],
            }
        );
        var (pdf, png) = (desk.FileOf("a.pdf"), desk.FileOf("a.png"));
        await Export.Pdf([page, page], pdf, null);
        await Export.Pictures([page], _ => png);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(pdf)[..4]));
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], File.ReadAllBytes(png)[..4]);
        Assert.False(File.Exists(pdf + ".new"));
    }

    [Fact]
    public async Task Many_pages_become_as_many_pictures_and_a_failure_is_told()
    {
        var pages = Enumerable.Repeat(desk.Section.Pages[0], 15).ToList();
        await Export.Pictures(pages, n => desk.FileOf($"{n}.png"));
        Assert.All(Enumerable.Range(0, 15), n => Assert.True(new FileInfo(desk.FileOf($"{n}.png")).Length > 1000));
        await Assert.ThrowsAsync<IOException>(() => Export.Pictures(pages, n => desk.FileOf("nowhere", $"{n}.png")));
    }

    [Fact]
    public async Task Export_to_a_folder_that_is_not_there_is_an_error_that_can_be_shown() =>
        await Assert.ThrowsAsync<IOException>(() => Export.Pdf([desk.Section.Pages[0]], desk.FileOf("nowhere", "a.pdf"), null));

    [Fact]
    public void Words_are_found_in_titles_texts_and_tables()
    {
        var page = desk.Section.Pages[0];
        page.Change(
            page.Leaf with
            {
                Title = "About friction",
                Items = [Desk.Text("nothing\nhere"), TableItem.New(1, 2, 100, Look.Usual).With(0, 1, Passage.Of("Gravity", Look.Usual))],
            }
        );
        desk.Section.Add(1, new Leaf { Items = [Desk.Text("gravity again")] });
        Assert.Equal([1, 2], Search.In(desk.Notebook.Sections, " GRAVITY ").Select(h => h.Number));
        Assert.Equal("friction", Assert.Single(Search.In(desk.Notebook.Sections, "friction")).Found);
        Assert.Empty(Search.In(desk.Notebook.Sections, "  "));
    }

    [Fact]
    public void A_page_is_called_after_its_heading()
    {
        var text = new Passage([new Line { Runs = [new("intro", Look.Usual)] }, new Line { Kind = LineKind.Title, Runs = [new("Real name", Look.Usual)] }]);
        var leaf = new Leaf { Items = [new TextItem { Text = text }] };
        Assert.Equal("Real name", leaf.Name);
        Assert.Equal("Mine", (leaf with { Title = "Mine" }).Name);
    }

    [Fact]
    public void Ink_can_be_seen_on_every_paper()
    {
        foreach (var (paper, _) in Paper.Colours)
        foreach (var (ink, _) in Ui.Palette.Inks)
            Assert.True(Tone.Contrast(Tone.Seen(ink, paper), paper) >= 1.9, $"{ink:x6} on {paper:x6}");
    }
}
