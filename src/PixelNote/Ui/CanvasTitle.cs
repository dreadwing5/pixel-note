using System.Globalization;
using PixelNote.Draw;
using PixelNote.Notes;

namespace PixelNote.Ui;

/// <summary>This part writes the title at the top of a page. It is the same title as in the bar and on the side.</summary>
public sealed partial class Canvas
{
    const uint AboveStyle = 802;

    readonly Gtk.Entry titleField = Gtk.Entry.New();
    readonly Gtk.EventControllerFocus titleFocus = Gtk.EventControllerFocus.New();
    readonly Gtk.CssProvider titleStyle = Gtk.CssProvider.New();

    /// <summary>The page whose title is being written.</summary>
    Page? titled;

    public bool IsTitling => titled is not null;

    void ListenToTitle()
    {
        titleField.AddCssClass("page-title");
        (titleField.PlaceholderText, titleField.Visible, titleField.HasFrame) = ("Title", false, false);
        titleField.OnActivate += (_, _) =>
        {
            if (titled is not { } page)
                return;
            EndTitle(keep: true);
            if (Heading.IsClearBelow(page.Leaf))
                TypeBelow(Pages.ToList().IndexOf(page));
        };
        titleFocus.OnLeave += (_, _) => EndTitle(keep: true);
        titleField.AddController(titleFocus);
        ground.Put(titleField, 0, 0);
        Gtk.StyleContext.AddProviderForDisplay(Gdk.Display.GetDefault()!, titleStyle, AboveStyle);
    }

    /// <summary>Whether a click at a place is meant for the title: it is there, or there is room for one, and nothing else lies over it.</summary>
    bool IsOnTitle(int n, double x, double y)
    {
        const double PerLetter = 0.5;
        if (Pages.ElementAtOrDefault(n) is not { CanChange: true } page || Heading.Of(page.Leaf) is not { IsOpen: true } heading)
            return false;
        var place = Heading.TitlePlace(page.Leaf.Paper);
        var end = Math.Min(page.Leaf.Paper.UsualWidth, place.X0 + heading.Title.Length * HeadingArt.TitleSize * PerLetter);
        return (place with { X1 = Math.Max(place.X1, end), Y1 = Heading.Rule }).Holds(x, y) && ItemAt(n, x, y) is null && StrokeAt(n, x, y) is null;
    }

    void StartTitle(int n)
    {
        FinishTyping();
        Unpick();
        titled = Pages[n];
        titleField.SetText(titled.Leaf.Title);
        titleField.Visible = true;
        PlaceTitle();
        SetWithout();
        titleField.GrabFocus();
        titleField.SetPosition(-1);
        Redraw();
    }

    /// <summary>Keeps the field where the title is drawn, and its letters as large.</summary>
    void PlaceTitle()
    {
        if (titled is not { } page || Pages.ToList().IndexOf(page) is var n && (n < run.First || n > run.Last))
            return;
        var paper = page.Leaf.Paper;
        var place = Heading.TitlePlace(paper);
        var size = (HeadingArt.TitleSize * Zoom).ToString("0.##", CultureInfo.InvariantCulture);
        titleStyle.LoadFromString(
            $"entry.page-title {{ font-size: {size}px; color: #{HeadingArt.TitleColour(paper):x6}; caret-color: #{Tone.Seen(0xb4532f, paper.Colour):x6}; }}"
        );
        titleField.SetSizeRequest((int)((paper.UsualWidth - place.X0) * Zoom), (int)(place.Height * Zoom));
        ground.Move(titleField, places[n].X + place.X0 * Zoom, places[n].Y + place.Y0 * Zoom);
    }

    public void EndTitle(bool keep)
    {
        if (titled is not { } page)
            return;
        // NOTE: let go of first, because hiding the field takes the keyboard from it, which ends up here again.
        titled = null;
        var title = titleField.GetText().Trim();
        var hadKeys = titleFocus.ContainsFocus;
        titleField.Visible = false;
        SetWithout();
        if (keep && title != page.Leaf.Title)
            SetTitle(page, title);
        if (hadKeys)
            Focus();
        Redraw();
    }

    /// <summary>Says where a title goes, on the pages that have none yet.</summary>
    void DrawTitleHint(Gtk.Snapshot on, int n)
    {
        var page = Pages[n];
        if (!page.CanChange || page == titled || Heading.Of(page.Leaf) is not { IsOpen: true, Title: "" })
            return;
        var place = Heading.TitlePlace(page.Leaf.Paper);
        if (strokeOn == page && stroke is { } ink && ink.Bounds.Meets(place))
            return;
        var (x, y) = Origin(n);
        Paint(on, place.Grow(4).Scaled(Zoom, 0, 0).Moved(x, y), c =>
        {
            c.Translate(x, y);
            c.Scale(Zoom, Zoom);
            HeadingArt.Hint(c, page.Leaf.Paper);
        });
    }
}
