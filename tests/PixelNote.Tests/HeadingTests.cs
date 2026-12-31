using System.Text.Json;
using PixelNote.Draw;
using PixelNote.Notes;

namespace PixelNote.Tests;

/// <summary>The title and the date at the top of a page, which must never cover what is there already.</summary>
[Collection(OneLibrary.Name)]
public sealed class HeadingTests
{
    static Stroke Line(double fromX, double fromY, double toX, double toY) =>
        new(PenKind.Ball, 0, 1.6, [new((float)fromX, (float)fromY, 0.5f, 0), new((float)toX, (float)toY, 0.5f, 10)]);

    static readonly Stroke AtTheTop = Line(60, 20, 90, 30);

    [Fact]
    public void An_empty_page_has_room_for_a_title_and_shows_the_date() => Assert.Equal(new Heading("", true, true), Heading.Of(new Leaf()));

    [Fact]
    public void A_title_does_not_cover_what_an_older_page_has_there()
    {
        var page = new Leaf { Title = "Heart", Ink = [AtTheTop, Line(60, 45, 90, 55)] };
        Assert.Equal(new Heading("", false, false), Heading.Of(page));
        Assert.False(Heading.Of(new Leaf { Items = [Desk.Text("words", 40, 10)] }).IsOpen);
    }

    [Fact]
    public void Ink_beside_the_title_does_not_hide_it() => Assert.True(Heading.Of(new Leaf { Ink = [Line(10, 5, 10, 300), Line(400, 20, 500, 20)] }).IsOpen);

    [Fact]
    public void A_title_that_was_there_first_stays_when_it_is_underlined()
    {
        var before = new Leaf { Title = "Heart" };
        var after = Heading.Keep(before, before.Write(AtTheTop));
        Assert.Equal(new Heading("Heart", true, true), Heading.Of(after));
        // NOTE: erasing the ink of an older page must not count as having had the title first.
        var older = before.Write(AtTheTop);
        Assert.False(Heading.Keep(older, older.Write(AtTheTop)).Headed);
    }

    [Fact]
    public void Another_title_is_drawn_anew()
    {
        var before = new Leaf();
        Assert.Contains(Heading.Place(before.Paper), (before with { Title = "Heart" }).ChangedFrom(before)!);
        Assert.Contains(Heading.Place(before.Paper), before.Write(AtTheTop).ChangedFrom(before)!);
        Assert.Empty((before with { Marked = true }).ChangedFrom(before)!);
    }

    [Fact]
    public void The_first_text_begins_below_the_date_on_every_paper()
    {
        foreach (var kind in Enum.GetValues<PaperKind>())
        foreach (var spacing in Paper.Spacings)
        {
            var paper = new Paper { Kind = kind, Spacing = spacing };
            var (x, y) = Heading.Below(paper);
            var text = PageArt.Fit(Desk.Text("words", x, y), paper);
            Assert.True(text.Place.Y0 >= Heading.DatePlace(paper).Y1, $"{kind} {spacing}: {text.Place.Y0}");
            Assert.True(text.Place.Y0 < 110, $"{kind} {spacing}: {text.Place.Y0}");
        }
    }

    [Fact]
    public void A_page_of_an_older_version_can_still_be_read()
    {
        var page = JsonSerializer.Deserialize("""{ "version": 1, "title": "Heart", "items": [] }""", NoteShapes.Default.Leaf)!;
        Assert.Equal(("Heart", false), (page.Title, page.Headed));
    }

    [Fact]
    public void The_date_is_written_in_full() =>
        Assert.Equal("Wednesday, August 7, 2024", HeadingArt.Day(new DateTime(2024, 8, 7, 12, 0, 0, DateTimeKind.Local).ToUniversalTime()));
}
