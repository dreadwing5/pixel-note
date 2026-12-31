using PixelNote.Data;
using PixelNote.Draw;
using PixelNote.Notes;

namespace PixelNote.Ui;

/// <summary>The choices about paper: what is printed on it, its colour and its size. Every choice counts at once.</summary>
sealed class PaperChooser
{
    const int SampleWide = 76,
        SampleHigh = 98;
    static readonly (PaperKind Kind, string Name)[] Kinds =
    [
        (PaperKind.Blank, "Blank"),
        (PaperKind.Lines, "Lines"),
        (PaperKind.Grid, "Grid"),
        (PaperKind.Dots, "Dots"),
        (PaperKind.Cornell, "Cornell"),
        (PaperKind.Music, "Music"),
        (PaperKind.Real, "Real paper"),
    ];
    static readonly string[] SpacingNames = ["Narrow", "Medium", "Wide"];

    readonly string sizeTip;
    readonly Func<Paper, Paper> changed;
    readonly Gtk.Box kinds = Parts.Across(8),
        colours = Parts.Across(0),
        more = Parts.Across(8);

    public Paper Paper { get; private set; }
    public Gtk.Box Widget { get; }

    /// <param name="changed">Is told what was chosen and says what it has become.</param>
    public PaperChooser(Paper now, string sizeTip, Func<Paper, Paper> changed)
    {
        (Paper, this.sizeTip, this.changed) = (now, sizeTip, changed);
        Widget = Parts.Down(14, kinds, colours, more);
        Fill();
    }

    void Set(Paper to)
    {
        Paper = changed(to);
        Fill();
    }

    void Fill()
    {
        kinds.Empty();
        foreach (var (kind, name) in Kinds)
            kinds.Append(Sample(kind, name));
        colours.Empty();
        foreach (var (colour, name) in Paper.Colours)
            colours.Append(Palette.Square(colour, name, colour == Paper.Colour, () => Set(Paper with { Colour = colour })));
        more.Empty();
        more.Append(
            Parts.Choice(
                Paper.SizeName ?? $"{Paper.Width / Paper.Millimetre:0} × {Paper.Height / Paper.Millimetre:0} mm",
                sizeTip,
                Parts.Menu([
                    Parts.Tick(Paper.Infinite, Paper.Endless, () => Set(Paper with { Endless = true })),
                    .. Paper.Sizes.Select(s =>
                        Parts.Tick(s.Name, s.Name == Paper.SizeName, () => Set(Paper with { Width = s.Width, Height = s.Height, Endless = false }))
                    ),
                ])
            )
        );
        if (Paper.Kind != PaperKind.Blank)
        {
            var at = Math.Max(0, Array.IndexOf(Paper.Spacings, Paper.Spacing));
            more.Append(
                Parts.Choice(
                    SpacingNames[at],
                    "Distance of the lines",
                    Parts.Menu([.. Paper.Spacings.Select((by, n) => Parts.Tick(SpacingNames[n], n == at, () => Set(Paper with { Spacing = by })))])
                )
            );
        }
    }

    Gtk.Widget Sample(PaperKind kind, string name)
    {
        const double Shrink = 0.52;
        var area = Gtk.DrawingArea.New();
        (area.ContentWidth, area.ContentHeight) = (SampleWide, SampleHigh);
        var paper = Paper with { Kind = kind, Width = SampleWide / Shrink, Height = SampleHigh / Shrink, Endless = false };
        area.SetDrawFunc(
            (_, on, _, _) =>
            {
                on.Scale(Shrink, Shrink);
                PaperArt.Draw(on, paper);
            }
        );
        area.AddCssClass("sheet");
        var words = Parts.Words(name, "small");
        words.Halign = Gtk.Align.Center;
        var button = Gtk.Button.New();
        button.SetChild(Parts.Down(4, area, words));
        button.AddCssClass("sample");
        button.Look("on", kind == Paper.Kind);
        button.OnClicked += (_, _) => Set(Paper with { Kind = kind });
        return button.Kept();
    }
}

/// <summary>Changes the paper of the page that is open, and of the whole section if asked. The size is always that of the whole section.</summary>
static class PaperDialog
{
    const int Wide = 690,
        Room = 24;

    public static void Show(Gtk.Window over, Canvas canvas, Action<string> say)
    {
        if (canvas.CurrentPage is not { } page)
            return;
        var chooser = new PaperChooser(page.Leaf.Paper, "Size of the pages in this section", paper =>
        {
            if (paper.SizeName != page.Leaf.Paper.SizeName)
                canvas.SetSizeOfAll(paper);
            else
                canvas.SetPaper(page, paper);
            Store.Settings.Paper = paper;
            Store.SaveSettings();
            return page.Leaf.Paper;
        });
        var all = Gtk.Button.NewWithLabel("Apply to the whole section");
        all.Halign = Gtk.Align.Start;
        all.OnClicked += (_, _) =>
        {
            canvas.SetPaperOfAll(chooser.Paper);
            say("The whole section has this paper now");
        };
        all.Kept();
        var inside = Parts.Down(18, chooser.Widget, all);
        (inside.MarginStart, inside.MarginEnd, inside.MarginTop, inside.MarginBottom) = (Room, Room, 8, Room);
        Dialogs.Sheet("Paper", inside, Wide).Present(over);
    }
}
