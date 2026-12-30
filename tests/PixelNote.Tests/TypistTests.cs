using PixelNote.Notes;

namespace PixelNote.Tests;

public sealed class TypistTests
{
    static Typist New(string words = "")
    {
        var typist = new Typist(Passage.Empty(Look.Usual));
        Type(typist, words);
        return typist;
    }

    static void Type(Typist typist, string words)
    {
        foreach (var letter in words.EnumerateRunes())
            if (letter.Value == '\n')
                typist.Break();
            else
                typist.Type(letter.ToString());
    }

    [Theory]
    [InlineData("- milk", LineKind.Bullet, "milk")]
    [InlineData("1. milk", LineKind.Number, "milk")]
    [InlineData("[] milk", LineKind.Todo, "milk")]
    [InlineData("# milk", LineKind.Title, "milk")]
    [InlineData("## milk", LineKind.Heading, "milk")]
    [InlineData("a - milk", LineKind.Text, "a - milk")]
    public void Signs_at_the_beginning_make_lists_and_headings(string typed, LineKind kind, string left)
    {
        var typist = New(typed);
        Assert.Equal((kind, left), (typist.Line.Kind, typist.Line.Text));
    }

    [Fact]
    public void Undo_brings_back_the_signs_as_typed()
    {
        var typist = New("- ");
        typist.Undo();
        Assert.Equal((LineKind.Text, "- "), (typist.Line.Kind, typist.Line.Text));
    }

    [Fact]
    public void A_list_goes_on_until_an_empty_line_and_a_heading_does_not()
    {
        var typist = New("- a\nb\n\nc");
        Assert.Equal([LineKind.Bullet, LineKind.Bullet, LineKind.Text], typist.Text.Lines.Select(l => l.Kind));
        Assert.Equal([LineKind.Title, LineKind.Text], New("# a\nb").Text.Lines.Select(l => l.Kind));
    }

    [Fact]
    public void Undo_and_redo_go_all_the_way()
    {
        var typist = New("one two\nthree");
        var all = typist.Text.Text;
        while (typist.CanUndo)
            typist.Undo();
        Assert.Equal("", typist.Text.Text);
        while (typist.CanRedo)
            typist.Redo();
        Assert.Equal(all, typist.Text.Text);
    }

    [Fact]
    public void Bold_counts_only_for_what_is_selected()
    {
        var typist = New("one two three");
        typist.SelectWord(new(0, 5));
        typist.Restyle(l => l with { Bold = true });
        Assert.Equal(["one ", "two", " three"], typist.Line.Runs.Select(r => r.Text));
        Assert.Equal([false, true, false], typist.Line.Runs.Select(r => r.Look.Bold));
    }

    [Fact]
    public void Bold_without_a_selection_counts_for_the_next_letters()
    {
        var typist = New("a");
        typist.Restyle(l => l with { Bold = true });
        Type(typist, "b");
        Assert.Equal([("a", false), ("b", true)], typist.Line.Runs.Select(r => (r.Text, r.Look.Bold)));
    }

    [Fact]
    public void An_emoji_is_one_letter()
    {
        var typist = New("a👩‍🚀");
        typist.Erase(-1);
        Assert.Equal("a", typist.Text.Text);
    }

    [Fact]
    public void Erasing_at_the_beginning_joins_lines()
    {
        var typist = New("one\ntwo");
        typist.Place(new(1, 0));
        typist.Erase(-1);
        Assert.Equal(("onetwo", new Spot(0, 3)), (typist.Text.Text, typist.Caret));
    }

    [Fact]
    public void What_is_selected_across_lines_is_replaced()
    {
        var typist = New("one\ntwo\nthree");
        typist.Place(new(0, 1));
        typist.Place(new(2, 2), select: true);
        Assert.Equal("ne\ntwo\nth", typist.Selected.Text);
        typist.Type("X");
        Assert.Equal("oXree", typist.Text.Text);
    }

    [Fact]
    public void Numbers_begin_anew_for_each_list()
    {
        var typist = New("1. a\nb\n\ntext\n1. c");
        Assert.Equal([1, 2, 1], typist.Text.Numbers().Where((_, n) => typist.Text.Lines[n].Kind == LineKind.Number));
    }

    [Fact]
    public void Random_typing_never_breaks_the_text()
    {
        var dice = new Random(7);
        var typist = New();
        for (var n = 0; n < 20_000; n++)
        {
            switch (dice.Next(14))
            {
                case 0:
                    typist.Break();
                    break;
                case 1:
                    typist.Erase(-1, dice.Next(3) == 0);
                    break;
                case 2:
                    typist.Erase(1, dice.Next(3) == 0);
                    break;
                case 3:
                    typist.Move(dice.Next(2) * 2 - 1, dice.Next(2) == 0, dice.Next(2) == 0);
                    break;
                case 4:
                    typist.SetKind((LineKind)dice.Next(7));
                    break;
                case 5:
                    typist.Indent(dice.Next(3) - 1);
                    break;
                case 6:
                    typist.Undo();
                    break;
                case 7:
                    typist.Redo();
                    break;
                case 8:
                    typist.Restyle(l => l with { Bold = !l.Bold });
                    break;
                case 9:
                    typist.Place(new(dice.Next(9) - 1, dice.Next(30) - 1), dice.Next(2) == 0);
                    break;
                case 10:
                    typist.Insert(typist.Selected);
                    break;
                default:
                    typist.Type(new[] { "a", " ", "é", "- ", "word", "#" }[dice.Next(6)]);
                    break;
            }
            if (typist.Text.Text.Length > 400)
            {
                typist.SelectAll();
                typist.Erase(-1);
            }
            Assert.NotEmpty(typist.Text.Lines);
            Assert.All(typist.Text.Lines, l => Assert.NotEmpty(l.Runs));
            Assert.InRange(typist.Caret.Line, 0, typist.Text.Lines.Length - 1);
            Assert.InRange(typist.Caret.At, 0, typist.Line.Length);
        }
    }
}
