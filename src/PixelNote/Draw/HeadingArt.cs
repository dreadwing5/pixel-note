using System.Globalization;
using PixelNote.Notes;

namespace PixelNote.Draw;

/// <summary>Draws the title of a page, the line under it and the date.</summary>
static class HeadingArt
{
    public const double TitleSize = 20;
    const double DateSize = 9,
        Edge = 14,
        Smallest = 0.55,
        DateShare = 0.66,
        HintShare = 0.36;
    const uint Black = 0x242329;

    static uint Grey(Paper paper, double share) => Tone.Mix(paper.Colour, paper.IsDark ? 0xffffffu : Black, share);

    public static uint TitleColour(Paper paper) => Tone.Seen(Black, paper.Colour);

    public static void Draw(Cairo.Context on, Leaf leaf, bool withoutTitle)
    {
        var (heading, paper) = (Heading.Of(leaf), leaf.Paper);
        if (heading.Title != "" && !withoutTitle)
            Title(on, paper, heading.Title);
        if (heading.Title != "" || withoutTitle)
            Rule(on, paper);
        if (!heading.HasDate)
            return;
        var date = Heading.DatePlace(paper);
        Faintly(on, DateShare, () => Words(on, Day(leaf.Created), new("plain", DateSize, Black), paper, date.X0, date.Middle.Y, date.Width * 2, 1));
    }

    /// <summary>What stands there on the screen as long as a page has no title.</summary>
    public static void Hint(Cairo.Context on, Paper paper)
    {
        Faintly(on, HintShare, () => Title(on, paper, "Title"));
        Rule(on, paper);
    }

    /// <summary>Lets the paper show through. A grey would not do, because grey ink is made brighter on dark paper.</summary>
    static void Faintly(Cairo.Context on, double share, Action draw)
    {
        on.PushGroup();
        draw();
        on.PopGroupToSource();
        on.PaintWithAlpha(share);
    }

    /// <summary>The day in full, such as "Wednesday, August 7, 2024".</summary>
    public static string Day(DateTime when) => when.ToLocalTime().ToString("dddd, MMMM d, yyyy", CultureInfo.InvariantCulture);

    static void Rule(Cairo.Context on, Paper paper)
    {
        var x = Heading.TitlePlace(paper).X0;
        on.Colour(Grey(paper, 0.3));
        on.LineWidth = 0.6;
        on.MoveTo(x, Heading.Rule);
        on.LineTo(x + Heading.Wide, Heading.Rule);
        on.Stroke();
    }

    static void Title(Cairo.Context on, Paper paper, string title)
    {
        var place = Heading.TitlePlace(paper);
        Words(on, title, new("serif", TitleSize, Black), paper, place.X0, place.Middle.Y, paper.UsualWidth - Edge - place.X0, Smallest);
    }

    /// <summary>One line of words around a height. What is too long gets smaller, and in the end is cut off.</summary>
    static void Words(Cairo.Context on, string words, Look look, Paper paper, double x, double middle, double most, double smallest)
    {
        const double NoEnd = 1e5;
        var set = new Setting(Passage.Of(words, look), NoEnd, false, paper.Colour);
        while (set.Width * smallest > most && words.Length > 1)
        {
            words = words[..Math.Max(1, (int)(words.Length * Math.Min(0.98, most / (set.Width * smallest))))];
            set = new Setting(Passage.Of(words.TrimEnd() + "\u2026", look), NoEnd, false, paper.Colour);
        }
        var by = Math.Min(1, most / set.Width);
        on.Save();
        on.Translate(x, middle - set.Height * by / 2);
        on.Scale(by, by);
        set.Draw(on);
        on.Restore();
    }
}
