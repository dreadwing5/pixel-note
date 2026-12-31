using System.Text;
using PixelNote.Notes;

namespace PixelNote.Draw;

/// <summary>The fonts to choose from by name. All others are fonts on this PC.</summary>
static class Fonts
{
    public static readonly (string Id, string Name, string Family)[] Own =
    [
        ("hand", "Handwriting", "Excalifont"),
        ("serif", "Book", "Gelasio"),
        ("plain", "Plain", "Sans"),
        ("code", "Code", "Comic Shanns Regular"),
    ];

    public static string Family(string id) => Own.FirstOrDefault(f => f.Id == id).Family ?? id;

    public static string Name(string id) => Own.FirstOrDefault(f => f.Id == id).Name ?? id;

    /// <summary>The fonts whose name has these letters. Our own come first, and are also found by the name the font itself has.</summary>
    public static IEnumerable<(string Id, string Name)> Find(IEnumerable<string> others, string wanted)
    {
        bool Has(string name) => name.Contains(wanted, StringComparison.OrdinalIgnoreCase);
        return Own.Where(f => Has(f.Name) || Has(f.Family)).Select(f => (f.Id, f.Name)).Concat(others.Where(Has).Select(f => (f, f)));
    }

    /// <summary>How much larger the letters of a heading are than its size says.</summary>
    public static double Scale(LineKind kind) =>
        kind switch
        {
            LineKind.Title => 2,
            LineKind.Heading => 1.5,
            LineKind.Subheading => 1.2,
            _ => 1,
        };
}

/// <summary>A text set in lines: where every letter stands, and what letter is at a place. All in points from its top left corner.</summary>
sealed class Setting
{
    const double Units = 1024,
        IndentWide = 1.7;

    /// <summary>A line as it was typed, which may take several on the page. X is where its letters begin.</summary>
    readonly record struct Row(Line Line, Pango.Layout Layout, double X, double Y, double Top, double Height, double Size, int Number);

    static readonly Cairo.Context Ruler = new(new Cairo.ImageSurface(Cairo.Format.Argb32, 1, 1));

    readonly Row[] rows;
    readonly uint paper;

    public double Width { get; }
    public double Height { get; }

    /// <param name="most">How wide a line may get before it goes on below.</param>
    /// <param name="fill">Whether the text takes all that width, or only as much as its longest line needs.</param>
    /// <param name="pitch">The distance between the lines of the paper, for text that stands on them. Without it lines are as high as their letters.</param>
    public Setting(Passage text, double most, bool fill, uint paper, double pitch = 0)
    {
        this.paper = paper;
        rows = new Row[text.Lines.Length];
        var numbers = text.Numbers();
        var (y, widest) = (0.0, 0.0);
        for (var n = 0; n < rows.Length; n++)
        {
            var line = text.Lines[n];
            var size = line.Runs.Max(r => r.Look.Size) * Fonts.Scale(line.Kind);
            var x = (line.Indent + (line.IsList ? 1 : 0)) * IndentWide * line.Runs[0].Look.Size;
            var layout = Lay(line, Math.Max(size, most - x));
            layout.GetSize(out var wide, out var tall);
            if (pitch > 0)
            {
                // NOTE: letters may stick out of their line a little, as they do in handwriting, before the text takes every second line.
                const double Tight = 0.84,
                    Foot = 0.2;
                var count = layout.GetLineCount();
                var natural = tall / Units / count;
                var each = Math.Ceiling(natural * Tight / pitch) * pitch;
                layout.SetSpacing((int)((each - natural) * Units));
                rows[n] = new(line, layout, x, y, y + each - pitch * Foot - layout.GetBaseline() / Units, count * each, size, numbers[n]);
            }
            else
            {
                var above = n > 0 && line.Kind is LineKind.Title or LineKind.Heading or LineKind.Subheading ? size * 0.3 : 0;
                rows[n] = new(line, layout, x, y, y + above, above + tall / Units, size, numbers[n]);
            }
            y += rows[n].Height;
            widest = Math.Max(widest, x + wide / Units);
        }
        (Width, Height) = (fill ? most : Math.Min(most, widest + 1), y);
        foreach (var row in rows.Where(r => r.Line.Side != Side.Left))
        {
            row.Layout.SetWidth((int)Math.Ceiling((Width - row.X) * Units));
            row.Layout.SetAlignment(row.Line.Side == Side.Centre ? Pango.Alignment.Center : Pango.Alignment.Right);
        }
    }

    Pango.Layout Lay(Line line, double width)
    {
        var layout = PangoCairo.Functions.CreateLayout(Ruler);
        var context = layout.GetContext();
        PangoCairo.Functions.ContextSetResolution(context, 72);
        // NOTE: letters placed on whole dots would stand unevenly in small text, and lines would end elsewhere at another zoom.
        context.SetRoundGlyphPositions(false);
        var options = new Cairo.FontOptions
        {
            HintMetrics = Cairo.HintMetrics.Off,
            HintStyle = Cairo.HintStyle.None,
            Antialias = Cairo.Antialias.Gray,
        };
        PangoCairo.Functions.ContextSetFontOptions(context, options);
        layout.ContextChanged();
        layout.SetWidth((int)(width * Units));
        layout.SetWrap(Pango.WrapMode.WordChar);
        // NOTE: an empty line has no letters to take its height from, so a space nobody sees stands in.
        layout.SetMarkup(line.Length == 0 ? Markup(line, line.Runs[0] with { Text = " " }) : string.Concat(line.Runs.Select(r => Markup(line, r))), -1);
        return layout;
    }

    string Markup(Line line, Run run)
    {
        var look = run.Look;
        var colour = Tone.Seen(look.Colour, paper);
        if (line.Done)
            colour = Tone.Mix(colour, paper, 0.45);
        var words = run.Text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
        var family = Fonts.Family(look.Font).Replace("&", "&amp;").Replace("\"", "&quot;");
        var size = (int)(look.Size * Fonts.Scale(line.Kind) * Units);
        var bold = look.Bold || line.Kind == LineKind.Subheading;
        return $"""<span font_family="{family}" size="{size}" foreground="#{colour:x6}"{(bold ? " weight=\"bold\"" : "")}{(look.Italic ? " style=\"italic\"" : "")}{(look.Under ? " underline=\"single\"" : "")}{(look.Strike || line.Done ? " strikethrough=\"true\"" : "")}>{words}</span>""";
    }

    public void Draw(Cairo.Context on)
    {
        foreach (var row in rows)
        {
            if (row.Line.IsList)
                Sign(on, row);
            on.MoveTo(row.X, row.Top);
            PangoCairo.Functions.ShowLayout(on, row.Layout);
        }
    }

    static double Baseline(Row row) => row.Top + row.Layout.GetBaseline() / Units;

    /// <summary>The bullet, number or tick box in front of a line.</summary>
    void Sign(Cairo.Context on, Row row)
    {
        var look = row.Line.Runs[0].Look;
        var ink = Tone.Seen(look.Colour, paper);
        on.Colour(ink);
        switch (row.Line.Kind)
        {
            case LineKind.Bullet:
                on.NewPath();
                on.Arc(row.X - row.Size * 0.72, Baseline(row) - row.Size * 0.3, row.Size * 0.14, 0, Math.Tau);
                if (row.Line.Indent % 2 == 0)
                    on.Fill();
                else
                {
                    on.LineWidth = row.Size * 0.07;
                    on.Stroke();
                }
                break;
            case LineKind.Number:
                var number = Lay(new Line { Runs = [new($"{row.Number}.", look)] }, row.Size * 4);
                number.GetSize(out var wide, out _);
                on.MoveTo(row.X - row.Size * 0.42 - wide / Units, Baseline(row) - number.GetBaseline() / Units);
                PangoCairo.Functions.ShowLayout(on, number);
                break;
            case LineKind.Todo:
                var box = TickBox(row);
                on.LineWidth = row.Size * 0.085;
                on.LineJoin = Cairo.LineJoin.Miter;
                on.Colour(row.Line.Done ? Tone.Seen(0xb4532f, paper) : ink);
                on.Box(box);
                if (row.Line.Done)
                {
                    on.FillPreserve();
                    on.Stroke();
                    on.Colour(paper);
                    on.LineWidth = row.Size * 0.11;
                    on.MoveTo(box.X0 + box.Width * 0.2, box.Y0 + box.Height * 0.52);
                    on.LineTo(box.X0 + box.Width * 0.42, box.Y0 + box.Height * 0.74);
                    on.LineTo(box.X0 + box.Width * 0.8, box.Y0 + box.Height * 0.27);
                }
                on.Stroke();
                break;
        }
    }

    static Area TickBox(Row row)
    {
        var (size, x, bottom) = (row.Size * 0.78, row.X - row.Size * 1.28, Baseline(row) + row.Size * 0.06);
        return new(x, bottom - size, x + size, bottom);
    }

    /// <summary>The line whose tick box is at a place, or null.</summary>
    public int? TickAt(double x, double y)
    {
        for (var n = 0; n < rows.Length; n++)
            if (rows[n].Line.Kind == LineKind.Todo && TickBox(rows[n]).Holds(x, y, rows[n].Size * 0.2))
                return n;
        return null;
    }

    static int ToBytes(string text, int at) => Encoding.UTF8.GetByteCount(text.AsSpan(0, Math.Min(at, text.Length)));

    static int FromBytes(string text, int bytes)
    {
        var at = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            if (bytes <= 0)
                break;
            bytes -= rune.Utf8SequenceLength;
            at += rune.Utf16SequenceLength;
        }
        return at;
    }

    public Spot SpotAt(double x, double y)
    {
        var n = Math.Max(0, Array.FindLastIndex(rows, r => r.Y <= y));
        var row = rows[n];
        var text = row.Line.Text;
        if (text == "")
            return new(n, 0);
        row.Layout.XyToIndex((int)(Math.Clamp(x - row.X, -1e5, 1e5) * Units), (int)(Math.Clamp(y - row.Top, 0, 1e6) * Units), out var index, out var trailing);
        var at = FromBytes(text, index);
        for (; trailing > 0 && at < text.Length; trailing--)
            at += char.IsHighSurrogate(text[at]) && at + 1 < text.Length ? 2 : 1;
        return new(n, at);
    }

    /// <summary>The caret before a letter: its place and height.</summary>
    public (double X, double Y, double Height) CaretAt(Spot spot)
    {
        var row = rows[spot.Line];
        row.Layout.GetCursorPos(ToBytes(row.Line.Text, spot.At), out var strong, out _);
        return (row.X + strong.X / Units, row.Top + strong.Y / Units, strong.Height / Units);
    }

    /// <summary>The lines as they are seen, one below the other.</summary>
    public IEnumerable<Area> Lines()
    {
        foreach (var row in rows)
        {
            var count = row.Layout.GetLineCount();
            for (var n = 0; n < count; n++)
                yield return new(0, row.Y + row.Height * n / count, Width, row.Y + row.Height * (n + 1) / count);
        }
    }

    /// <summary>The areas behind the letters between two places, one or more for each line.</summary>
    public IEnumerable<Area> Behind(Spot from, Spot to)
    {
        const double LineEnd = 4;
        for (var n = from.Line; n <= to.Line; n++)
        {
            var row = rows[n];
            var text = row.Line.Text;
            var (a, b) = (n == from.Line ? from.At : 0, n == to.Line ? to.At : text.Length);
            Area? sum = null;
            for (var at = a; at < b; at++)
            {
                if (char.IsLowSurrogate(text[at]))
                    continue;
                row.Layout.IndexToPos(ToBytes(text, at), out var p);
                var letter = Area.Of(p.X / Units, p.Y / Units, (p.X + p.Width) / Units, (p.Y + p.Height) / Units).Moved(row.X, row.Top);
                if (sum is { } so && Math.Abs(so.Y0 - letter.Y0) > 1)
                {
                    yield return so;
                    sum = null;
                }
                sum = sum?.With(letter) ?? letter;
            }
            if (sum is { } last)
                yield return last;
            // NOTE: a chosen line end shows as a small bar, so that empty lines are seen to be selected too.
            if (n < to.Line)
            {
                var (x, y, height) = CaretAt(new(n, text.Length));
                yield return new(x, y, x + LineEnd, y + height);
            }
        }
    }

    /// <summary>Where words are found in the text, as areas.</summary>
    public IEnumerable<Area> Find(string words)
    {
        for (var n = 0; n < rows.Length; n++)
        {
            var text = rows[n].Line.Text;
            for (
                var at = text.IndexOf(words, StringComparison.OrdinalIgnoreCase);
                at >= 0;
                at = text.IndexOf(words, at + words.Length, StringComparison.OrdinalIgnoreCase)
            )
                foreach (var area in Behind(new(n, at), new(n, at + words.Length)))
                    yield return area;
        }
    }
}
