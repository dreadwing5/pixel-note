using System.Text;
using System.Text.Json.Serialization;

namespace PixelNote.Notes;

public enum LineKind
{
    Text,
    Title,
    Heading,
    Subheading,
    Bullet,
    Number,
    Todo,
}

public enum Side
{
    Left,
    Centre,
    Right,
}

/// <summary>How letters look. The font is one of ours ("hand", "serif", "plain", "code") or the name of a font on this PC.</summary>
public readonly record struct Look
{
    public const string UsualFont = "hand";
    public const double UsualSize = 14;
    public const uint UsualColour = 0x1e1e1e;

    [JsonConstructor]
    public Look(string? font, double size, uint colour, bool bold = false, bool italic = false, bool under = false, bool strike = false) =>
        (Font, Size, Colour, Bold, Italic, Under, Strike) = (font ?? UsualFont, size == 0 ? UsualSize : size, colour, bold, italic, under, strike);

    public string Font { get; init; }
    public double Size { get; init; }
    public uint Colour { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Bold { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Italic { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Under { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Strike { get; init; }

    public static Look Usual => new(UsualFont, UsualSize, UsualColour);

    /// <summary>The same font, size and colour, without what is only meant for a few words.</summary>
    public Look Calm() => this with { Bold = false, Italic = false, Under = false, Strike = false };
}

/// <summary>Letters that look alike.</summary>
public sealed record Run(string Text, Look Look);

/// <summary>One line as it was typed, up to the next Enter. It always has a run, so that an empty line knows how letters in it will look.</summary>
public sealed record Line
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public LineKind Kind { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Side Side { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Indent { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Done { get; init; }

    public Run[] Runs { get; init; } = [];

    [JsonIgnore]
    public string Text => Runs.Length == 1 ? Runs[0].Text : string.Concat(Runs.Select(r => r.Text));

    [JsonIgnore]
    public int Length => Runs.Sum(r => r.Text.Length);

    [JsonIgnore]
    public bool IsList => Kind is LineKind.Bullet or LineKind.Number or LineKind.Todo;

    /// <summary>How the letter before a place looks, which is how the next one typed there will look.</summary>
    public Look LookAt(int at)
    {
        foreach (var run in Runs)
            if ((at -= run.Text.Length) <= 0)
                return run.Look;
        return Runs[^1].Look;
    }

    /// <summary>The runs between two places. Never empty: with nothing in between, one empty run keeps the look.</summary>
    public Run[] Cut(int from, int to)
    {
        var cut = new List<Run>();
        var start = 0;
        foreach (var run in Runs)
        {
            var (a, b) = (Math.Max(from - start, 0), Math.Min(to - start, run.Text.Length));
            if (a < b)
                cut.Add(run with { Text = run.Text[a..b] });
            start += run.Text.Length;
        }
        return cut.Count > 0 ? [.. cut] : [new("", LookAt(from))];
    }

    /// <summary>Joins runs that look alike and drops empty ones.</summary>
    public static Run[] Tidy(IEnumerable<Run> runs)
    {
        var tidy = new List<Run>();
        Run? empty = null;
        foreach (var run in runs)
            if (run.Text == "")
                empty ??= run;
            else if (tidy.Count > 0 && tidy[^1].Look == run.Look)
                tidy[^1] = run with { Text = tidy[^1].Text + run.Text };
            else
                tidy.Add(run);
        return tidy.Count > 0 ? [.. tidy] : [empty ?? new("", Look.Usual)];
    }
}

/// <summary>A place between two letters: the line, and how many letters of it come before.</summary>
public readonly record struct Spot(int Line, int At) : IComparable<Spot>
{
    public int CompareTo(Spot other) => (Line, At).CompareTo((other.Line, other.At));

    public static bool operator <(Spot a, Spot b) => a.CompareTo(b) < 0;

    public static bool operator >(Spot a, Spot b) => a.CompareTo(b) > 0;
}

/// <summary>Typed text with its looks. It never changes: every edit makes a new one.</summary>
public sealed record Passage(Line[] Lines)
{
    public static Passage Empty(Look look) => new([new Line { Runs = [new("", look)] }]);

    /// <summary>Plain text, all of it looking alike. Characters that cannot be seen are left out.</summary>
    public static Passage Of(string text, Look look) =>
        new([
            .. text.ReplaceLineEndings("\n")
                .Split('\n')
                .Select(line => new Line { Runs = [new(string.Concat(line.EnumerateRunes().Where(r => r.Value == '\t' || !Rune.IsControl(r))), look)] }),
        ]);

    [JsonIgnore]
    public string Text => string.Join('\n', Lines.Select(l => l.Text));

    [JsonIgnore]
    public bool IsBlank => Lines.All(l => !l.IsList && string.IsNullOrWhiteSpace(l.Text));

    [JsonIgnore]
    public Spot End => new(Lines.Length - 1, Lines[^1].Length);

    /// <summary>The text as it is copied into another program, with marks for lists.</summary>
    public string ToPlain()
    {
        var plain = new StringBuilder();
        var numbers = Numbers();
        for (var i = 0; i < Lines.Length; i++)
        {
            var line = Lines[i];
            if (i > 0)
                plain.Append('\n');
            plain.Append(' ', line.Indent * 4);
            plain.Append(
                line.Kind switch
                {
                    LineKind.Bullet => "- ",
                    LineKind.Number => $"{numbers[i]}. ",
                    LineKind.Todo => line.Done ? "[x] " : "[ ] ",
                    _ => "",
                }
            );
            plain.Append(line.Text);
        }
        return plain.ToString();
    }

    /// <summary>The number in front of each numbered line. A list goes on past lines that are set in deeper.</summary>
    public int[] Numbers()
    {
        var numbers = new int[Lines.Length];
        var counts = new List<int>();
        for (var i = 0; i < Lines.Length; i++)
        {
            var (kind, indent) = (Lines[i].Kind, Lines[i].Indent);
            while (counts.Count <= indent)
                counts.Add(0);
            counts.RemoveRange(indent + 1, counts.Count - indent - 1);
            counts[indent] = kind == LineKind.Number ? counts[indent] + 1 : 0;
            numbers[i] = counts[indent];
        }
        return numbers;
    }

    /// <summary>The part between two places as a text of its own.</summary>
    public Passage Cut(Spot from, Spot to) =>
        new([
            .. Enumerable
                .Range(from.Line, to.Line - from.Line + 1)
                .Select(n => Lines[n] with { Runs = Lines[n].Cut(n == from.Line ? from.At : 0, n == to.Line ? to.At : Lines[n].Length) }),
        ]);

    /// <summary>Puts another text in the place of what lies between two places. Returns where that text ends.</summary>
    public (Passage After, Spot End) Replace(Spot from, Spot to, Passage with)
    {
        var (first, last) = (Lines[from.Line], Lines[to.Line]);
        var head = first.Cut(0, from.At);
        var tail = last.Cut(to.At, last.Length);
        var middle = with.Lines;
        // NOTE: a text put into an empty line brings its own kind of line along, such as a list that is pasted.
        var frame = first.Length == 0 && middle.Length > 1 && first.Kind == LineKind.Text ? middle[0] : first;
        Line[] between =
            middle.Length == 1
                ? [frame with { Runs = Line.Tidy([.. head, .. middle[0].Runs, .. tail]) }]
                :
                [
                    frame with
                    {
                        Runs = Line.Tidy([.. head, .. middle[0].Runs]),
                    },
                    .. middle[1..^1],
                    middle[^1] with
                    {
                        Runs = Line.Tidy([.. middle[^1].Runs, .. tail]),
                    },
                ];
        var end = middle.Length == 1 ? new Spot(from.Line, from.At + middle[0].Length) : new Spot(from.Line + middle.Length - 1, middle[^1].Length);
        return (new([.. Lines[..from.Line], .. between, .. Lines[(to.Line + 1)..]]), end);
    }

    /// <summary>Changes how the letters between two places look. Lines that are touched without any letters change their waiting look.</summary>
    public Passage Restyle(Spot from, Spot to, Func<Look, Look> change) => OnLines(from.Line, to.Line, (n, line) =>
        {
            var (a, b) = (n == from.Line ? from.At : 0, n == to.Line ? to.At : line.Length);
            if (line.Length == 0)
                return line with { Runs = [new("", change(line.Runs[0].Look))] };
            var changed = line.Cut(a, b).Select(r => r with { Look = change(r.Look) });
            return line with { Runs = Line.Tidy([.. line.Cut(0, a), .. changed, .. line.Cut(b, line.Length)]) };
        });

    public Passage OnLines(int from, int to, Func<int, Line, Line> change) =>
        new([.. Lines.Select((line, n) => n >= from && n <= to ? change(n, line) : line)]);

    /// <summary>The same text with all its letters larger or smaller.</summary>
    public Passage Scaled(double by) => Restyle(new(0, 0), End, look => look with { Size = Math.Round(look.Size * by, 1) });
}
