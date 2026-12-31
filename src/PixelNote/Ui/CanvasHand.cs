using PixelNote.Data;
using PixelNote.Draw;
using PixelNote.Notes;

namespace PixelNote.Ui;

/// <summary>This part listens to the pen, the mouse and the touchpad, and does what the chosen tool does.</summary>
public sealed partial class Canvas
{
    const double PenSmoothing = 0.6,
        PenStep = 1.1,
        ClickSlack = 4,
        WheelZoom = 1.12,
        PixelsPerNotch = 40,
        EdgeZone = 40,
        EdgeShare = 0.5,
        HitReach = 5;
    const uint EdgeScrollMs = 30,
        HoldMs = 600,
        Primary = 1,
        Middle1 = 2,
        Secondary = 3;

    enum Doing
    {
        Nothing,
        Panning,
        Drawing,
        Shaping,
        Erasing,
        Looping,
        Moving,
        Resizing,
        Choosing,
        Boxing,
        Column,
        Widening,
    }

    static Settings Choices => Store.Settings;

    readonly Pen pen;

    Doing doing;
    (double X, double Y)? pointer;
    (double X, double Y) pressed,
        scrolledFrom;
    (int Count, uint Time, double X, double Y) clicks;
    double pinchedFrom;

    /// <summary>The ink in hand: its page, its samples, and how it looks for now.</summary>
    Page? strokeOn;
    readonly List<Dot> dots = [];
    Stroke? stroke;
    Stroke[] shape = [];
    uint strokeBegan;
    long lastMove;
    bool snapped;
    Leaf? before;

    /// <summary>A page on which something is being dragged open, from where, and to where it goes now.</summary>
    (int Page, double X, double Y) dragFrom;
    Area? box;

    public Tool Tool { get; private set; } = Tool.Pen;
    public bool IsBusy => doing != Doing.Nothing;

    public event Action? ToolChanged;

    /// <summary>A right click: where in the view, and where on the current page.</summary>
    public event Action<double, double>? MenuAsked;

    /// <summary>The user pressed on a page, so tools may be put away.</summary>
    public event Action? Pressed;

    void Listen()
    {
        var motion = Gtk.EventControllerMotion.New();
        motion.OnEnter += (_, at) => PointAt(at.X, at.Y);
        motion.OnMotion += (_, at) => PointAt(at.X, at.Y);
        motion.OnLeave += (_, _) =>
        {
            (pointer, pointedAt) = (null, default);
            Redraw();
        };
        window.AddController(motion);

        var drag = Gtk.GestureDrag.New();
        drag.Button = 0;
        drag.OnDragBegin += (g, at) =>
        {
            // NOTE: a finger scrolls, so that a hand resting on a touch screen draws nothing.
            if (pen.IsTouch)
                g.SetState(Gtk.EventSequenceState.Denied);
            else
                Press(g.GetCurrentButton(), g.GetCurrentEventState(), g.GetCurrentEventTime(), at.StartX, at.StartY);
        };
        drag.OnDragUpdate += (g, by) => Drag(pressed.X + by.OffsetX, pressed.Y + by.OffsetY, g.GetCurrentEventState());
        drag.OnDragEnd += (_, by) => Release(pressed.X + by.OffsetX, pressed.Y + by.OffsetY);
        drag.OnCancel += (_, _) => Stop();
        window.AddController(drag);

        var wheel = Gtk.EventControllerScroll.New(Gtk.EventControllerScrollFlags.BothAxes);
        wheel.OnScroll += (c, by) =>
        {
            if (!c.GetCurrentEventState().HasFlag(Gdk.ModifierType.ControlMask))
                return false;
            var notches = c.GetUnit() == Gdk.ScrollUnit.Wheel ? by.Dy : by.Dy / PixelsPerNotch;
            ZoomTo(Zoom * Math.Pow(WheelZoom, -notches), pointer?.X, pointer?.Y);
            return true;
        };
        window.AddController(wheel);

        var pinch = Gtk.GestureZoom.New();
        pinch.OnBegin += (_, _) => pinchedFrom = Zoom;
        pinch.OnScaleChanged += (_, by) => ZoomTo(pinchedFrom * by.Scale, pointer?.X, pointer?.Y);
        window.AddController(pinch);
    }

    public void Use(Tool tool)
    {
        Stop();
        FinishTyping();
        Unpick();
        Tool = tool;
        ToolChanged?.Invoke();
        ShowCursor();
        Redraw();
    }

    void PointAt(double x, double y)
    {
        // NOTE: GTK says again where the mouse is whenever something on the screen changes, as it does with every letter.
        if (pointer == (x, y))
            return;
        pointer = (x, y);
        if (section is null)
            return;
        ShowCursor();
        var before = pointedAt;
        pointedAt = doing == Doing.Nothing ? HoldAt(FromView(x, y).Page, x, y) : pointedAt;
        if (pointedAt != before || Tool == Tool.Erase || y > AddPlace().Y0)
            Redraw();
    }

    void ShowCursor()
    {
        if (section is null || pointer is not var (x, y) || places.Length == 0)
            return;
        var (n, px, py) = FromView(x, y);
        window.SetCursorFromName(
            doing == Doing.Panning ? "grabbing"
            : AddPlace().Holds(x, y) ? "pointer"
            : doing == Doing.Widening || doing == Doing.Nothing && HoldAt(n, x, y).Hold == Hold.Width ? "ew-resize"
            : doing == Doing.Moving && Tool == Tool.Text ? "grabbing"
            : doing == Doing.Nothing && HoldAt(n, x, y).Hold == Hold.Move ? "grab"
            : IsOverTyping(n, px, py) ? "text"
            : doing == Doing.Nothing && !(pen.IsPen && Tool is not (Tool.Select or Tool.Text)) && IsForTitle(n, x, y) ? "text"
            : Tool switch
            {
                Tool.Pan => "grab",
                Tool.Erase => "none",
                Tool.Pen or Tool.Marker or Tool.Shape => Choices.PenCursor == PenCursor.Arrow ? "default" : "crosshair",
                Tool.Text => ItemAt(n, px, py) switch
                {
                    TableItem table when EdgeAt(table, px) is not null => "col-resize",
                    TextItem text when TickAt(text, px, py) is not null => "pointer",
                    PictureItem => "pointer",
                    _ => "text",
                },
                _ => HandleAt(x, y) switch
                {
                    Handle.Width => "ew-resize",
                    Handle.TopLeft or Handle.BottomRight => "nwse-resize",
                    Handle.TopRight or Handle.BottomLeft => "nesw-resize",
                    _ when IsPicked(n, px, py) => "move",
                    _ when StrokeAt(n, px, py) is not null || ItemAt(n, px, py) is not null => "pointer",
                    _ => "default",
                },
            }
        );
    }

    bool OnPage(int n, double x, double y) => n < places.Length && x >= 0 && y >= 0 && Room(n) is var (width, height) && x <= width && y <= height;

    void CountClicks(uint time, double x, double y)
    {
        var near = Math.Abs(x - clicks.X) < ClickSlack && Math.Abs(y - clicks.Y) < ClickSlack;
        var quick = time - clicks.Time < Gtk.Settings.GetDefault()!.GtkDoubleClickTime;
        clicks = (near && quick ? clicks.Count % 3 + 1 : 1, time, x, y);
    }

    void Press(uint button, Gdk.ModifierType keys, uint time, double x, double y)
    {
        if (section is null || places.Length == 0)
            return;
        CountClicks(time, x, y);
        (pressed, scrolledFrom, box, typeAt) = ((x, y), (Left, Top), null, null);
        Pressed?.Invoke();
        ground.GrabFocus();
        var (n, px, py) = FromView(x, y);
        if (pen.IsErasing)
        {
            FinishTyping();
            StartErasing(n, px, py);
            return;
        }
        if (button == Middle1 || Tool == Tool.Pan && button == Primary)
        {
            doing = Doing.Panning;
            ShowCursor();
            return;
        }
        if (button == Primary && HoldAt(n, x, y) is { Item: { } held, Hold: not Hold.None and var hold })
        {
            TakeHold(n, held, hold);
            return;
        }
        if (IsOverTyping(n, px, py))
        {
            if (button == Primary)
                PressTyping(n, px, py, keys.HasFlag(Gdk.ModifierType.ShiftMask));
            else if (button == Secondary)
                MenuAsked?.Invoke(x, y);
            return;
        }
        FinishTyping();
        if (button == Secondary)
        {
            if (!IsPicked(n, px, py))
                PickAt(n, px, py);
            MenuAsked?.Invoke(x, y);
            return;
        }
        if (button != Primary)
            return;
        if (AddPlace().Holds(x, y))
        {
            AddPage(Pages.Count);
            return;
        }
        if (n >= Pages.Count || !Pages[n].CanChange)
            return;
        if (Tool is Tool.Select or Tool.Text && IsForTitle(n, x, y))
        {
            StartTitle(n);
            return;
        }
        switch (Tool)
        {
            case Tool.Select:
                PressToPick(n, px, py, x, y);
                break;
            case Tool.Text when OnPage(n, px, py):
                PressToType(n, px, py);
                break;
            case Tool.Pen or Tool.Marker when OnPage(n, px, py):
                StartDrawing(n, px, py, time);
                break;
            case Tool.Shape when OnPage(n, px, py):
                (doing, dragFrom, strokeOn, shape) = (Doing.Shaping, (n, px, py), Pages[n], []);
                break;
            case Tool.Erase:
                StartErasing(n, px, py);
                break;
        }
        PlaceFloats();
        Redraw();
    }

    void Drag(double x, double y, Gdk.ModifierType keys)
    {
        if (section is null || doing == Doing.Nothing)
            return;
        pointer = (x, y);
        var (n, px, py) = FromView(x, y);
        switch (doing)
        {
            case Doing.Panning:
                ScrollTo(scrolledFrom.X + pressed.X - x, scrolledFrom.Y + pressed.Y - y);
                break;
            case Doing.Drawing:
                foreach (var (bx, by, press, time) in pen.Between)
                    Extend(bx, by, press, time);
                Extend(x, y, pen.Press, pen.Time);
                break;
            case Doing.Shaping:
                DragShape(x, y, keys.HasFlag(Gdk.ModifierType.ShiftMask));
                break;
            case Doing.Erasing:
                foreach (var (bx, by, _, _) in pen.Between)
                    EraseAt(bx, by);
                EraseAt(x, y);
                break;
            case Doing.Choosing:
                ChooseTo(px, py, n);
                break;
            case Doing.Widening:
                DragWidth(x);
                break;
            case Doing.Boxing when !IsStill(x, y):
                var (ox, oy) = On(dragFrom.Page, x, y);
                box = Area.Of(dragFrom.X, dragFrom.Y, ox, oy);
                break;
            case Doing.Looping or Doing.Moving or Doing.Resizing or Doing.Column:
                DragPicked(x, y);
                break;
        }
        ShowCursor();
        Redraw();
    }

    bool IsStill(double x, double y) => Math.Abs(x - pressed.X) < ClickSlack && Math.Abs(y - pressed.Y) < ClickSlack;

    /// <summary>A spot in the view as a place on one given page, kept inside of it.</summary>
    (double X, double Y) On(int n, double x, double y)
    {
        var (width, height) = Room(n);
        return (Math.Clamp((x + Left - places[n].X) / Zoom, 0, width), Math.Clamp((y + Top - places[n].Y) / Zoom, 0, height));
    }

    void Release(double x, double y)
    {
        var done = doing;
        doing = Doing.Nothing;
        if (section is null)
            return;
        switch (done)
        {
            // NOTE: a click with the mouse on the title writes in it. A pen that touches there means a dot.
            case Doing.Drawing or Doing.Shaping when !pen.IsPen && dots.Count <= 1 && IsStill(x, y) && IsForTitle(FromView(x, y).Page, x, y):
                (stroke, strokeOn, shape) = (null, null, []);
                dots.Clear();
                StartTitle(FromView(x, y).Page);
                break;
            case Doing.Drawing:
                FinishStroke(x, y);
                break;
            case Doing.Shaping when strokeOn is { } page:
                (var ink, strokeOn, stroke, shape) = (shape, null, null, []);
                if (ink.Length > 0)
                    Do(page, page.Leaf.Write(ink));
                break;
            case Doing.Erasing when strokeOn is { } page && before is { } old:
                (strokeOn, before) = (null, null);
                Remember(page, old);
                break;
            case Doing.Boxing:
                StartTyping(dragFrom.Page, dragFrom.X, dragFrom.Y, box);
                box = null;
                break;
            case Doing.Looping or Doing.Moving or Doing.Resizing or Doing.Column:
                DropPicked(done, x, y);
                break;
            case Doing.Widening:
                DropWidth();
                break;
        }
        TypeAgain();
        ShowCursor();
        PlaceFloats();
        Redraw();
    }

    /// <summary>Lets go of whatever is in hand, as if it had not been picked up.</summary>
    void Stop()
    {
        if (doing == Doing.Erasing && strokeOn is { } page && before is { } old)
            Remember(page, old);
        DropWidth();
        typedLast = null;
        (doing, stroke, strokeOn, shape, before, box, loop, drop) = (Doing.Nothing, null, null, [], null, null, [], null);
        dots.Clear();
        SetWithout();
        Redraw();
    }

    void StartDrawing(int n, double x, double y, uint time)
    {
        (doing, strokeOn, strokeBegan, snapped, lastMove) = (Doing.Drawing, Pages[n], time, false, Environment.TickCount64);
        dots.Clear();
        dots.Add(new((float)x, (float)y, FirstPress(), 0));
        ShowInk();
        Parts.Later(HoldMs / 4, WatchHold);
    }

    /// <summary>A pen that has just touched down hardly presses yet, but a dot should still be seen.</summary>
    float FirstPress() =>
        pen.IsPen ? Math.Max(0.15f, pen.Press)
        : Tool == Tool.Pen && Choices.Pen == PenKind.Fountain ? 0.35f
        : Stroke.UsualPress;

    void ShowInk()
    {
        var kind = Tool == Tool.Marker ? PenKind.Marker : Choices.Pen;
        var choice = Choices.Of(kind);
        stroke = new(kind, choice.Colour, choice.Width, [.. dots]);
    }

    void Extend(double x, double y, float press, uint time)
    {
        if (strokeOn is null || snapped)
            return;
        var (px, py) = On(Pages.ToList().IndexOf(strokeOn), x, y);
        if (Tool == Tool.Marker && Choices.StraightMarker)
        {
            var (sx, sy) = (dots[0].X, dots[0].Y);
            // NOTE: a marker line is nearly always meant to be level, so it is held to that unless it clearly goes somewhere else.
            const double Level = 0.12;
            var end = Math.Abs(py - sy) < Math.Abs(px - sx) * Level ? sy : (float)py;
            dots.RemoveRange(1, dots.Count - 1);
            dots.Add(new((float)px, end, Stroke.UsualPress, (int)(time - strokeBegan)));
            ShowInk();
            return;
        }
        var last = dots[^1];
        var (dx, dy) = ((px - last.X) * PenSmoothing, (py - last.Y) * PenSmoothing);
        var far = Math.Sqrt(dx * dx + dy * dy) * Zoom;
        if (far < PenStep)
            return;
        lastMove = Environment.TickCount64;
        if (!pen.IsPen)
            press = SpeedAsPress(far, Math.Max(1, (int)(time - strokeBegan) - last.Ms));
        dots.Add(new((float)(last.X + dx), (float)(last.Y + dy), last.Press + (press - last.Press) * 0.4f, (int)(time - strokeBegan)));
        ShowInk();
    }

    /// <summary>A mouse has no pressure, so a fountain pen gets thinner when it is quick, as real ink does.</summary>
    static float SpeedAsPress(double pixels, int ms) => (float)Math.Clamp(0.72 - pixels / ms * 0.16, 0.3, 0.72);

    /// <summary>When the pen rests at the end of a stroke without being lifted, the drawing becomes the clean shape it comes close to.</summary>
    void WatchHold()
    {
        if (doing != Doing.Drawing || snapped)
            return;
        if (Tool == Tool.Pen && Environment.TickCount64 - lastMove >= HoldMs && Shape.Guess(dots) is { } clean)
        {
            snapped = true;
            dots.Clear();
            dots.AddRange(clean.Select((p, i) => new Dot((float)p.X, (float)p.Y, Stroke.UsualPress, i)));
            ShowInk();
            Redraw();
            return;
        }
        Parts.Later(HoldMs / 4, WatchHold);
    }

    void FinishStroke(double x, double y)
    {
        if (strokeOn is not { } page)
            return;
        if (!snapped && !IsStill(x, y) && !(Tool == Tool.Marker && Choices.StraightMarker))
        {
            var (px, py) = On(Pages.ToList().IndexOf(page), x, y);
            dots.Add(dots[^1] with { X = (float)px, Y = (float)py });
            ShowInk();
        }
        var ink = stroke!;
        (stroke, strokeOn) = (null, null);
        dots.Clear();
        var old = page.Leaf;
        page.Change(Heading.Keep(old, old.Write(ink)));
        AddToTiles(page, ink);
        if (Heading.Of(old) != Heading.Of(page.Leaf))
            Damage(page, [Heading.Place(page.Leaf.Paper)]);
        Remember(page, old, isShown: true);
    }

    void DragShape(double x, double y, bool even)
    {
        var (px, py) = On(dragFrom.Page, x, y);
        if (even)
            (px, py) = Shape.Straighten(Choices.Shape, dragFrom.X, dragFrom.Y, px, py);
        shape = IsStill(x, y)
            ? []
            : Shape.Ink(Shape.Draw(Choices.Shape, dragFrom.X, dragFrom.Y, px, py), PenKind.Ball, Choices.ShapeColour, Choices.ShapeWidth);
    }

    void StartErasing(int n, double x, double y)
    {
        if (!Pages[n].CanChange)
            return;
        (doing, strokeOn, before) = (Doing.Erasing, Pages[n], Pages[n].Leaf);
        var (vx, vy) = ToView(n, x, y);
        EraseAt(vx, vy);
        Redraw();
    }

    void EraseAt(double x, double y)
    {
        // NOTE: with its button held a pen also moves while it is in the air, and only touching the page should erase.
        if (strokeOn is not { } page || pen is { IsPen: true, Press: <= 0 })
            return;
        var (n, px, py) = FromView(x, y);
        if (Pages[n] != page)
        {
            if (!Pages[n].CanChange)
                return;
            Remember(page, before!);
            (page, before) = (Pages[n], Pages[n].Leaf);
            strokeOn = page;
        }
        var reach = Choices.EraserSize / Zoom;
        var ink = page.Leaf.Ink;
        if (!ink.Any(s => s.Touches(px, py, reach)))
            return;
        var old = page.Leaf;
        page.Change(old with { Ink = Choices.EraseWhole ? [.. ink.Where(s => !s.Touches(px, py, reach))] : [.. ink.SelectMany(s => s.Rubbed(px, py, reach))] });
        Refresh(page, old);
    }

    /// <summary>Draws the shape, the box for text and the round eraser under the pointer.</summary>
    void DrawHand(Gtk.Snapshot on)
    {
        if (shape.Length > 0 && strokeOn is not null)
        {
            var (x, y) = Origin(dragFrom.Page);
            Paint(on, Area.Around(shape.Select(s => s.Bounds))!.Value.Scaled(Zoom, 0, 0).Moved(x, y).Grow(2), c =>
            {
                c.Translate(x, y);
                c.Scale(Zoom, Zoom);
                foreach (var line in shape)
                    InkArt.Draw(c, line, strokeOn.Leaf.Paper.Colour);
            });
        }
        if (doing == Doing.Boxing && box is { } wanted)
            Frame(on, ToView(dragFrom.Page, wanted), dashed: true);
        if ((Tool == Tool.Erase || doing == Doing.Erasing) && pointer is var (ex, ey))
        {
            var reach = Choices.EraserSize;
            Paint(on, new Area(ex, ey, ex, ey).Grow(reach + 3), c =>
            {
                c.Arc(ex, ey, reach, 0, Math.Tau);
                c.Colour(0xffffff, 0.35);
                c.FillPreserve();
                c.Colour(0x242329, 0.8);
                c.LineWidth = 1.5;
                c.Stroke();
            });
        }
    }

    static void Frame(Gtk.Snapshot on, Area at, bool dashed)
    {
        Paint(on, at.Grow(2), c =>
        {
            c.Colour(Hex(Theme.Now.Bar));
            c.LineWidth = 1.5;
            if (dashed)
                c.SetDash([5, 4], 0);
            c.Box(at);
            c.Stroke();
        });
    }

    /// <summary>Scrolls on while something is dragged to an edge of the view.</summary>
    void ScrollAtEdge()
    {
        if (doing is not (Doing.Moving or Doing.Looping or Doing.Resizing or Doing.Choosing) || pointer is not var (x, y))
            return;
        var beyond = y < EdgeZone ? y - EdgeZone : Math.Max(0, y - (ViewHeight - EdgeZone));
        if (beyond != 0 && !IsStill(x, y))
        {
            Pan(0, beyond * EdgeShare);
            Drag(x, y, 0);
        }
        Parts.Later(EdgeScrollMs, ScrollAtEdge);
    }
}
