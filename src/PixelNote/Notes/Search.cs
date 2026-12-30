namespace PixelNote.Notes;

/// <summary>A page on which words were found, with the line around the first place.</summary>
public sealed record Hit(Section Section, Page Page, int Number, string Before, string Found, string After);

/// <summary>Looks for words in titles, texts and tables. It runs away from the window, as it may have to read many pages.</summary>
public static class Search
{
    const int WordsBefore = 24,
        WordsAfter = 60;

    public static IEnumerable<Hit> In(IEnumerable<Section> sections, string words, CancellationToken stop = default)
    {
        words = words.Trim();
        if (words == "")
            yield break;
        foreach (var section in sections)
        {
            var number = 0;
            foreach (var page in section.Snapshot())
            {
                stop.ThrowIfCancellationRequested();
                number++;
                var leaf = page.Leaf;
                if (
                    leaf
                        .Items.OrderBy(i => i.Place.Y0)
                        .Select(i => i.Words)
                        .Prepend(leaf.Title)
                        .Select(text => Around(text, words))
                        .FirstOrDefault(found => found is not null)
                    is var (before, found, after)
                )
                    yield return new(section, page, number, before, found, after);
            }
        }
    }

    static (string Before, string Found, string After)? Around(string text, string words)
    {
        var at = text.IndexOf(words, StringComparison.OrdinalIgnoreCase);
        if (at < 0)
            return null;
        var from = Math.Max(0, at - WordsBefore);
        var end = at + words.Length;
        var to = Math.Min(text.Length, end + WordsAfter);
        // NOTE: starts at a whole word, unless there is none near.
        if (from > 0 && text.IndexOfAny([' ', '\n', '\t'], from, at - from) is >= 0 and var space)
            from = space + 1;
        static string Line(string part) => part.Replace('\n', ' ').Replace('\t', ' ');
        return ((from > 0 ? "…" : "") + Line(text[from..at]), Line(text[at..end]), Line(text[end..to]));
    }
}
