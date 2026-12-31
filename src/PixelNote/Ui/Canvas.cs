using PixelNote.Draw;
using PixelNote.Notes;

namespace PixelNote.Ui;

public enum Tool
{
    Select,
    Pan,
    Pen,
    Marker,
    Shape,
    Text,
    Erase,
}

/// <summary>Shows the pages of a section one below the other, or an infinite page by itself. This part places, scrolls and zooms them.</summary>
public sealed partial class Canvas
{
    const double Gap = 28,
        Margin = 24,
        LeastZoom = 0.2,
        MostZoom = 6,
        ZoomStep = 1.2,
        WidestAtFirst = 940,
        AddHeight = 84,
        TopRoom = 64,
        FarAway = 1e9;

    readonly Gtk.Overlay root = Gtk.Overlay.New();
    readonly Gtk.Picture picture = Gtk.Picture.New();
    readonly Gtk.ScrolledWindow scroller = Gtk.ScrolledWindow.New();
    readonly Gtk.Viewport window = Gtk.Viewport.New(null, null);
    readonly Gtk.Fixed ground = Gtk.Fixed.New();
    readonly Gtk.DrawingArea gauge = Gtk.DrawingArea.New();
    readonly Dictionary<Gtk.Widget, Func<Area?>> floats = [];

    Section? section;
    (double X, double Y, double W, double H)[] places = [];
    int current = -1;

    /// <summary>The first and the last of the pages that are placed in the view together. The others are far away.</summary>
    (int First, int Last) run;

    /// <summary>The page the user is at, so that it stays in view when others are added or taken away.</summary>
    Page? reader;
    bool arranging,
        fitting = true;
    (string Page, double Zoom)? opening;

    public Gtk.Widget Widget => root;
    public Section? Section => section;
    public double Zoom { get; private set; } = 1;
    public int Current => Math.Max(0, current);
    public Page? CurrentPage => section is not null && Current < Pages.Count ? Pages[Current] : null;

    public event Action? Moved,
        Zoomed,
        PagesChanged;
    public event Action<Page>? Edited;
    public event Action<string>? Problem;

    IReadOnlyList<Page> Pages => section?.Pages ?? [];
    double Left => scroller.Hadjustment!.Value;
    double Top => scroller.Vadjustment!.Value;
    double ViewWidth => Math.Max(1, gauge.GetWidth());
    double ViewHeight => Math.Max(1, gauge.GetHeight());

    // NOTE: the exact scale, such as 1.25, because GTK's scale factor is rounded up.
    double Density => root.GetNative()?.GetSurface()?.GetScale() ?? 1;

    public Canvas()
    {
        (picture.CanShrink, picture.ContentFit, picture.CanTarget) = (true, Gtk.ContentFit.Fill, false);
        ground.Focusable = true;
        ground.Call("Page");
        window.ScrollToFocus = false;
        window.SetChild(ground);
        scroller.SetChild(window);
        scroller.AddCssClass("list");
        gauge.CanTarget = false;
        gauge.OnResize += (_, _) => GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_HIGH_IDLE, () =>
            {
                Arrange();
                return false;
            });
        root.SetChild(picture);
        root.AddOverlay(scroller);
        root.AddOverlay(gauge);
        scroller.Vadjustment!.OnValueChanged += (_, _) => Scrolled();
        scroller.Hadjustment!.OnValueChanged += (_, _) => Scrolled();
        Theme.Changed += Redraw;
        ListenToTitle();
        pen = new(window);
        Listen();
    }

    /// <summary>Shows a section, at a page if one is named.</summary>
    public void Show(Section next, string page = "", double zoom = 0)
    {
        Clear();
        section = next;
        if (next.Pages.Count == 0)
            next.Add(0, new Leaf { Paper = Data.Store.Settings.Paper }.Fitted());
        opening = (page, zoom);
        Arrange();
        PagesChanged?.Invoke();
    }

    public void Clear()
    {
        FinishTyping();
        Unpick();
        ForgetEdits();
        foreach (var page in sheets.Keys.ToList())
            Forget(page);
        section?.Save();
        (section, current, hits, crumple, closing) = (null, -1, [], null, null);
    }

    /// <summary>Places every page for the current zoom, keeping the same spot in the middle of the view.</summary>
    void Arrange()
    {
        if (section is null || arranging || gauge.GetWidth() == 0)
            return;
        arranging = true;
        if (opening is var (page, zoom))
        {
            opening = null;
            fitting = zoom == 0;
            current = Math.Max(0, Pages.ToList().FindIndex(p => p.Id == page));
            Zoom = fitting ? FittingZoom() : Math.Clamp(zoom, LeastZoom, MostZoom);
            PlacePages();
            ScrollTo(Middle(), places[current].Y - TopRoom);
        }
        else if (IsInfinite(Current) && places.Length == Pages.Count)
        {
            var (left, top) = (Left / Zoom, (Top - TopRoom) / Zoom);
            if (fitting)
                Zoom = FittingZoom();
            PlacePages();
            ScrollTo(left * Zoom, top < 0 ? Top : TopRoom + top * Zoom);
        }
        else
        {
            var isAtTop = Top == 0;
            var (n, x, y) = current >= 0 && current < places.Length ? FromView(ViewWidth / 2, Gap) : (0, 0, 0);
            if (fitting)
                Zoom = FittingZoom();
            PlacePages();
            n = Math.Min(n, places.Length - 1);
            ScrollTo(fitting ? Middle() : places[n].X + x * Zoom - ViewWidth / 2, isAtTop ? 0 : places[n].Y + y * Zoom - Gap);
        }
        arranging = false;
        Scrolled();
        Zoomed?.Invoke();
    }

    double Middle() => IsInfinite(Current) ? 0 : (scroller.Hadjustment!.Upper - ViewWidth) / 2;

    bool IsInfinite(int n) => n < Pages.Count && Pages[n].Leaf.Paper.Endless;

    /// <summary>How much of a page there is to see and to write on, in points. An infinite page always fills the view, and goes on beyond what is on it.</summary>
    (double Width, double Height) Room(int n)
    {
        const double Beyond = 0.5;
        var paper = Pages[n].Leaf.Paper;
        if (!paper.Endless)
            return (paper.Width, paper.Height);
        var (wide, high) = (ViewWidth / Zoom, Math.Max(1, ViewHeight - TopRoom) / Zoom);
        // NOTE: a page that is not wider than a sheet stays put sideways, or every touch of the touchpad would move it.
        return (Math.Max(wide, paper.Width > paper.UsualWidth ? paper.Width + wide * Beyond : 0), Math.Max(high, paper.Height + high * Beyond));
    }

    /// <summary>The pages that are shown together with one: all those around it that have a size, or only itself if it is infinite.</summary>
    (int First, int Last) RunOf(int n)
    {
        var (first, last) = (n, n);
        if (IsInfinite(n))
            return (n, n);
        while (first > 0 && !IsInfinite(first - 1))
            first--;
        while (last < Pages.Count - 1 && !IsInfinite(last + 1))
            last++;
        return (first, last);
    }

    double FittingZoom()
    {
        var wide = Pages[Math.Min(Current, Pages.Count - 1)].Leaf.Paper.UsualWidth;
        return Math.Clamp(Math.Min(ViewWidth - 2 * Margin, WidestAtFirst) / wide, LeastZoom, MostZoom);
    }

    void PlacePages()
    {
        var (first, last) = run = RunOf(Math.Min(Current, Pages.Count - 1));
        places = new (double, double, double, double)[Pages.Count];
        for (var n = 0; n < places.Length; n++)
            places[n] = (0, n < first ? -FarAway : FarAway, 0, 0);
        if (IsInfinite(first))
        {
            var (wide, high) = Room(first);
            places[first] = (0, TopRoom, wide * Zoom, high * Zoom);
            Stretch(wide * Zoom, TopRoom + high * Zoom);
            PlaceTitle();
            return;
        }
        var width = Math.Max(ViewWidth, Enumerable.Range(first, last - first + 1).Max(n => Room(n).Width) * Zoom + 2 * Margin);
        // NOTE: the options of a tool float over the top of the view, and should not cover the title.
        var y = TopRoom;
        for (var n = first; n <= last; n++)
        {
            var (w, h) = (Room(n).Width * Zoom, Room(n).Height * Zoom);
            places[n] = (Math.Round((width - w) / 2), Math.Round(y), w, h);
            y += h + Gap;
        }
        Stretch(width, y + (HasAddPlace ? AddHeight + Gap : 0));
        PlaceTitle();
    }

    void Stretch(double width, double height)
    {
        ground.SetSizeRequest((int)width, (int)Math.Max(height, ViewHeight));
        // NOTE: GTK learns the new size only at the next layout. Telling the scroll bars now lets the view jump there at once.
        Stretch(scroller.Hadjustment!, width, ViewWidth);
        Stretch(scroller.Vadjustment!, Math.Max(height, ViewHeight), ViewHeight);
    }

    static void Stretch(Gtk.Adjustment bar, double upper, double page) =>
        bar.Configure(Math.Clamp(bar.Value, 0, Math.Max(0, upper - page)), 0, upper, page * 0.1, page * 0.9, page);

    void ScrollTo(double x, double y) => (scroller.Hadjustment!.Value, scroller.Vadjustment!.Value) = (x, y);

    void Pan(double dx, double dy) => ScrollTo(Left + dx, Top + dy);

    public void ScrollBy(double share) => Pan(0, ViewHeight * share);

    (double X, double Y) ToView(int n, double x, double y) => (places[n].X + x * Zoom - Left, places[n].Y + y * Zoom - Top);

    Area ToView(int n, Area a)
    {
        var (x, y) = ToView(n, a.X0, a.Y0);
        return new(x, y, x + a.Width * Zoom, y + a.Height * Zoom);
    }

    /// <summary>The nearest page to a spot in the view, and the spot in that page's points. It may lie outside the page.</summary>
    (int Page, double X, double Y) FromView(double x, double y)
    {
        var (cx, cy) = (x + Left, y + Top);
        var n = PageAt(cy);
        return (n, (cx - places[n].X) / Zoom, (cy - places[n].Y) / Zoom);
    }

    int PageAt(double y)
    {
        var (low, high) = run;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (places[middle].Y + places[middle].H + Gap / 2 < y)
                low = middle + 1;
            else
                high = middle;
        }
        return low;
    }

    IEnumerable<int> OnScreen(double around = 0)
    {
        if (places.Length != Pages.Count || places.Length == 0)
            yield break;
        for (var n = PageAt(Top - around); n < places.Length && places[n].Y < Top + ViewHeight + around; n++)
            if (places[n].Y + places[n].H > Top - around)
                yield return n;
    }

    void Scrolled()
    {
        if (section is null || arranging)
            return;
        var before = current;
        current = OnScreen()
            .OrderByDescending(n => Math.Min(places[n].Y + places[n].H, Top + ViewHeight) - Math.Max(places[n].Y, Top))
            .FirstOrDefault(Math.Min(Current, Math.Max(0, places.Length - 1)));
        reader = CurrentPage;
        if (current != before)
            Moved?.Invoke();
        Redraw();
        PlaceFloats();
    }

    public void ZoomTo(double zoom, double? atX = null, double? atY = null)
    {
        if (section is null)
            return;
        zoom = Math.Clamp(zoom, LeastZoom, MostZoom);
        if (Math.Abs(zoom - Zoom) < 0.0001)
            return;
        var (x, y) = (atX ?? ViewWidth / 2, atY ?? ViewHeight / 2);
        var (n, px, py) = FromView(x, y);
        (Zoom, fitting, arranging) = (zoom, false, true);
        PlacePages();
        ScrollTo(places[n].X + px * Zoom - x, places[n].Y + py * Zoom - y);
        arranging = false;
        Scrolled();
        Zoomed?.Invoke();
    }

    public void ZoomBy(int steps) => ZoomTo(Zoom * Math.Pow(ZoomStep, steps));

    public void FitWidth()
    {
        fitting = true;
        Arrange();
    }

    /// <summary>Whether the page is shown as wide as the window allows, which is then kept when the window changes.</summary>
    public bool IsFitted => fitting;

    public void GoTo(int n)
    {
        if (places.Length == 0)
            return;
        n = Math.Clamp(n, 0, places.Length - 1);
        if (n < run.First || n > run.Last)
        {
            FinishTyping();
            Unpick();
            Turn(n);
            return;
        }
        // NOTE: a view that still glides from a turn of the wheel would run on and undo the jump. Switching this off stops it.
        scroller.KineticScrolling = false;
        scroller.KineticScrolling = true;
        ScrollTo(Left, places[n].Y - TopRoom);
        // NOTE: several short pages can be on screen at once, and near the end the view cannot scroll as far as asked.
        if (current == n)
            return;
        current = n;
        reader = CurrentPage;
        Moved?.Invoke();
    }

    /// <summary>Goes to a page that is not in the view together with the one shown now, as with every infinite page.</summary>
    void Turn(int n)
    {
        arranging = true;
        current = n;
        if (fitting)
            Zoom = FittingZoom();
        PlacePages();
        ScrollTo(Middle(), places[n].Y - TopRoom);
        arranging = false;
        Scrolled();
        current = n;
        reader = CurrentPage;
        Zoomed?.Invoke();
        Moved?.Invoke();
    }

    public void GoTo(Page page) => GoTo(Pages.ToList().IndexOf(page));

    /// <summary>Scrolls just far enough to see a part of a page.</summary>
    void Reveal(int n, Area part)
    {
        const double Spare = 60;
        var at = ToView(n, part);
        double Shift(double from, double to, double room) =>
            from >= Spare && to <= room - Spare ? 0
            : to - from > room - 2 * Spare || from < Spare ? from - Spare
            : to - (room - Spare);
        Pan(Shift(at.X0, at.X1, ViewWidth), Shift(at.Y0, at.Y1, ViewHeight));
    }

    bool HasAddPlace => run.Last == Pages.Count - 1 && !IsInfinite(run.Last);

    /// <summary>The place below the last page where a click adds another one.</summary>
    Area AddPlace()
    {
        if (!HasAddPlace)
            return new(0, FarAway, 0, FarAway);
        var (x, y, w, h) = places[^1];
        return new(x - Left, y + h + Gap - Top, x + w - Left, y + h + Gap + AddHeight - Top);
    }

    /// <summary>Shows a widget below or above a place on the view, and keeps it there while the page moves. Without a place it is hidden.</summary>
    void Float(Gtk.Widget widget, Func<Area?> beside)
    {
        (widget.Halign, widget.Valign) = (Gtk.Align.Start, Gtk.Align.Start);
        if (floats.TryAdd(widget, beside))
            root.AddOverlay(widget);
        floats[widget] = beside;
        PlaceFloats();
    }

    /// <summary>Shows a widget beside what is picked, for as long as something is.</summary>
    public void FloatBesidePick(Gtk.Widget widget) =>
        Float(widget, () =>
            picked is { } pick && Tool == Tool.Select && PickedPage is >= 0 and var n && n < places.Length ? ToView(n, pick.Bounds).Grow(HitReach) : null
        );

    void PlaceFloats()
    {
        const double Away = 14,
            Edge = 10;
        foreach (var (widget, beside) in floats)
        {
            widget.Visible = beside() is { } place && place.Y1 > 0 && place.Y0 < ViewHeight && doing is Doing.Nothing or Doing.Drawing && Fits(place);
            bool Fits(Area at)
            {
                widget.Measure(Gtk.Orientation.Horizontal, -1, out _, out var wide, out _, out _);
                widget.Measure(Gtk.Orientation.Vertical, wide, out _, out var tall, out _, out _);
                // NOTE: margins count as part of what is measured, so they are taken off again.
                wide -= widget.MarginStart;
                tall -= widget.MarginTop;
                var y = at.Y0 - Away - tall > TopRoom ? at.Y0 - Away - tall : Math.Min(at.Y1 + Away, ViewHeight - tall - Edge);
                widget.MarginStart = (int)Math.Clamp(at.Middle.X - wide / 2.0, Edge, Math.Max(Edge, ViewWidth - wide - Edge));
                widget.MarginTop = (int)Math.Clamp(y, Edge, Math.Max(Edge, ViewHeight - tall - Edge));
                return true;
            }
        }
    }

    public void Focus() => ground.GrabFocus();

    public bool HasFocus => ground.HasFocus;

    void Tell(string problem) => Problem?.Invoke(problem);
}
