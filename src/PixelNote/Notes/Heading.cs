using System.Runtime.CompilerServices;

namespace PixelNote.Notes;

/// <summary>The title of a page and the day it was begun, at its top. Older pages may have notes there already, which it never covers.</summary>
/// <param name="Title">The title as it is shown, or empty.</param>
/// <param name="HasDate">Whether the day is shown.</param>
/// <param name="IsOpen">Whether a title can be written here, because there is one or nothing is in its place.</param>
public sealed record Heading(string Title, bool HasDate, bool IsOpen)
{
    public const double Wide = 300,
        Rule = 41;
    const double Side = 36,
        RealSide = 84,
        TitleTop = 6,
        TitleEnd = 38,
        DateTop = 43,
        DateEnd = 59;

    static readonly ConditionalWeakTable<Leaf, Heading> Known = [];

    /// <summary>What can be seen of the heading of a page.</summary>
    public static Heading Of(Leaf leaf) => Known.GetValue(leaf, Look);

    static Heading Look(Leaf leaf)
    {
        var isOpen = leaf.Headed || IsFree(leaf, TitlePlace(leaf.Paper));
        var hasDate = leaf.Headed && leaf.Title != "" || IsFree(leaf, DatePlace(leaf.Paper));
        return new(isOpen ? leaf.Title : "", hasDate, isOpen);
    }

    static bool IsFree(Leaf leaf, Area place) =>
        !leaf.Items.Any(i => i.Place.Meets(place)) && !leaf.Ink.Any(s => s.Bounds.Grow(0.1).Meets(place) && s.Dots.Any(d => place.Holds(d.X, d.Y)));

    /// <summary>The page after a change. A title that could be seen before stays, even if something is now drawn over it.</summary>
    public static Leaf Keep(Leaf old, Leaf now) => !now.Headed && now.Title != "" && Of(old).Title != "" ? now with { Headed = true } : now;

    static double Left(Paper paper) => paper.Kind == PaperKind.Real ? RealSide : Side;

    public static Area TitlePlace(Paper paper) => new(Left(paper), TitleTop, Left(paper) + Wide, TitleEnd);

    public static Area DatePlace(Paper paper) => new(Left(paper), DateTop, Left(paper) + Wide / 2, DateEnd);

    /// <summary>All of the heading, as far to the right as a long title goes.</summary>
    public static Area Place(Paper paper) => new(Left(paper), TitleTop, paper.UsualWidth, DateEnd);

    /// <summary>The corner of the first text below it.</summary>
    public static (double X, double Y) Below(Paper paper)
    {
        const double First = 80,
            FirstOnRules = 68,
            Beside = 10;
        return (paper.Kind == PaperKind.Cornell ? paper.UsualWidth * Paper.CueShare + Beside : Left(paper), paper.FirstRule is null ? First : FirstOnRules);
    }

    /// <summary>Whether a text can begin right below the title, because nothing is there.</summary>
    public static bool IsClearBelow(Leaf leaf)
    {
        const double High = 40;
        var (x, y) = Below(leaf.Paper);
        return IsFree(leaf, new(x, y, x + Wide, y + High));
    }
}
