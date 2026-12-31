using PixelNote.Draw;
using PixelNote.Notes;

namespace PixelNote.Ui;

/// <summary>This part types: into texts on the page and into the cells of tables. The letters are drawn by the same code as on a finished page, so nothing moves when typing ends.</summary>
public sealed partial class Canvas
{
    /// <summary>A text being typed. Item is what it looks like so far, and Before the page as it was when typing began.</summary>
    sealed class Typing(Page page, Item item, Leaf before, Typist typist, (int Row, int Column)? cell)
    {
        public Page Page => page;
        public Item Item { get; set; } = item;
        public Leaf Before => before;
        public Typist Typist { get; set; } = typist;
        public (int Row, int Column)? Cell { get; set; } = cell;

        public Setting Set =>
            Item is TableItem table
                ? PageArt.Set(table, page.Leaf.Paper).Cell(Cell!.Value.Row, Cell.Value.Column)
                : PageArt.Set((TextItem)Item, page.Leaf.Paper);

        /// <summary>Where the text begins on the page.</summary>
        public (double X, double Y) Corner
        {
            get
            {
                if (Item is not TableItem table)
                    return (Item.Place.X0, Item.Place.Y0);
                var at = PageArt.Set(table, page.Leaf.Paper).Place(Cell!.Value.Row, Cell.Value.Column);
                return (table.Place.X0 + at.X0 + Grid.PadX, table.Place.Y0 + at.Y0 + Grid.PadY);
            }
        }
    }

    const uint BlinkMs = 530;
    const double EdgeReach = 5,
        FrameRoom = 5,
        NarrowestFrame = 40,
        GripHigh = 12;

    /// <summary>How far a new text begins over the place that was clicked, as a share of its size.</summary>
    const double Up = 0.7;

    readonly Gtk.IMMulticontext words = Gtk.IMMulticontext.New();
    Typing? typing;
    Gtk.EventControllerKey? typingKeys;
    string unfinished = "";
    bool caretOn;
    int blink;

    /// <summary>The place across the page that the caret keeps to while it goes up and down.</summary>
    double? goal;

    public bool IsTyping => typing is not null;
    public bool IsInTable => typing?.Cell is not null;

    /// <summary>The look of the next letter, or else of what is picked, or the one chosen last.</summary>
    public Look LookNow => typing?.Typist.Look ?? picked?.Items.OfType<TextItem>().FirstOrDefault()?.Text.Lines[0].LookAt(0) ?? Choices.Look;

    public LineKind KindNow => typing?.Typist.Line.Kind ?? LineKind.Text;
    public Side SideNow => typing?.Typist.Line.Side ?? Side.Left;

    /// <summary>The caret moved, or the text changed.</summary>
    public event Action? TypingChanged;

    int? TickAt(TextItem text, double x, double y) =>
        PageArt.Set(text, Pages[Math.Min(Current, Pages.Count - 1)].Leaf.Paper).TickAt(x - text.Place.X0, y - text.Place.Y0);

    static int? EdgeAt(TableItem table, double x)
    {
        var at = table.Place.X0;
        for (var c = 0; c < table.Columns.Length; c++)
            if (Math.Abs((at += table.Columns[c]) - x) <= EdgeReach)
                return c;
        return null;
    }

    void Tick(int n, TextItem text, int line)
    {
        var typist = new Typist(text.Text);
        typist.Tick(line);
        Do(Pages[n], Pages[n].Leaf.Put(text with { Text = typist.Text }));
    }

    void PressToType(int n, double x, double y)
    {
        switch (ItemAt(n, x, y))
        {
            case TextItem text when TickAt(text, x, y) is { } line:
                Tick(n, text, line);
                break;
            case TableItem table when EdgeAt(table, x) is { } column:
                StartColumn(n, table, column);
                break;
            case TextItem or TableItem when ItemAt(n, x, y) is { } item:
                SetPick(new(Pages[n], [item], []));
                (doing, typeAt) = (Doing.Moving, (item, x, y));
                Parts.Later(EdgeScrollMs, ScrollAtEdge);
                break;
            default:
                (doing, dragFrom) = (Doing.Boxing, (n, x, y));
                break;
        }
    }

    void StartColumn(int n, TableItem table, int column)
    {
        SetPick(new(Pages[n], [table], []));
        (doing, edge, before) = (Doing.Column, (table, column), Pages[n].Leaf);
    }

    /// <summary>Starts a new text at a place, as wide as a box if one was dragged open.</summary>
    void StartTyping(int n, double x, double y, Area? wide)
    {
        const double NarrowestBox = 30;
        var look = Choices.Look;
        var paper = Pages[n].Leaf.Paper;
        var item = wide is { Width: > NarrowestBox } box
            ? new TextItem { HasWidth = true, Place = box }
            : new TextItem { Place = new(Math.Min(x, Room(n).Width - 80), y - look.Size * Up, x, y) };
        Begin(new(Pages[n], PageArt.Fit(item with { Text = Passage.Empty(look) }, paper), Pages[n].Leaf, new(Passage.Empty(look)), null));
    }

    /// <summary>Goes on typing in a text or a cell, at the letter nearest to a place.</summary>
    void StartTyping(int n, Item item, double x, double y)
    {
        var page = Pages[n];
        (int, int)? cell = item is TableItem table ? PageArt.Set(table, page.Leaf.Paper).CellAt(x - item.Place.X0, y - item.Place.Y0) : null;
        Begin(new(page, item, page.Leaf, new(TextIn(item, cell)), cell));
        PressTyping(n, x, y, false);
        doing = Doing.Nothing;
    }

    /// <summary>Goes on typing at the end of the lowest text on this page, or starts one at its top. For someone who has no hand on the mouse.</summary>
    public void TypeOn()
    {
        if (CurrentPage is not { } page || IsTyping)
            return;
        page.Load();
        Use(Tool.Text);
        if (page.Leaf.Items.OfType<TextItem>().MaxBy(t => t.Place.Y1) is { } last)
            StartTyping(current, last, last.Place.X1, last.Place.Y1);
        else
            TypeBelow(current);
    }

    /// <summary>Starts a text right below the title.</summary>
    void TypeBelow(int n)
    {
        if (Tool != Tool.Text)
            Use(Tool.Text);
        var (x, y) = Heading.Below(Pages[n].Leaf.Paper);
        StartTyping(n, x, y + Choices.Look.Size * Up, null);
    }

    static Passage TextIn(Item item, (int Row, int Column)? cell) =>
        item is TableItem table ? table.Rows[cell!.Value.Row][cell.Value.Column] : ((TextItem)item).Text;

    void Begin(Typing next)
    {
        Unpick();
        typing = next;
        SetWithout();
        typingKeys = Gtk.EventControllerKey.New();
        typingKeys.SetImContext(words);
        words.SetClientWidget(ground);
        words.OnCommit += Commit;
        words.OnPreeditChanged += Compose;
        typingKeys.OnKeyPressed += (_, key) => Key(key.Keyval, key.State);
        ground.AddController(typingKeys);
        ground.GrabFocus();
        words.FocusIn();
        ToolChanged?.Invoke();
        Typed(changed: false);
        Blink(++blink);
    }

    void Commit(Gtk.IMContext _, Gtk.IMContext.CommitSignalArgs given)
    {
        unfinished = "";
        typing?.Typist.Type(given.Str);
        Typed();
    }

    /// <summary>Letters that are still being put together, as in Japanese or with an accent. They are shown at the caret.</summary>
    void Compose(Gtk.IMContext from, EventArgs _)
    {
        from.GetPreeditString(out var letters, out var looks, out var at);
        unfinished = letters;
        Redraw();
    }

    void Blink(int mine)
    {
        if (typing is null || mine != blink)
            return;
        caretOn = !caretOn;
        Redraw();
        Parts.Later(BlinkMs, () => Blink(mine));
    }

    /// <summary>Takes over what was typed and brings the caret into view.</summary>
    void Typed(bool changed = true)
    {
        if (typing is not { } open)
            return;
        var paper = open.Page.Leaf.Paper;
        if (changed)
        {
            open.Item = PageArt.Fit(
                open.Item is TableItem table
                    ? table.With(open.Cell!.Value.Row, open.Cell.Value.Column, open.Typist.Text)
                    : ((TextItem)open.Item) with
                    {
                        Text = open.Typist.Text,
                    },
                paper
            );
            // NOTE: kept on the page while it is typed, so that a crash costs a few words at most.
            open.Page.Change(Finished(open));
            Resized(open.Page);
            Edited?.Invoke(open.Page);
        }
        goal = null;
        // NOTE: the caret starts its rhythm anew, so that it can be seen while it moves.
        caretOn = false;
        Blink(++blink);
        ShowCaret();
        TypingChanged?.Invoke();
        Redraw();
    }

    /// <summary>The page with the text as it is now. An empty text is not kept.</summary>
    static Leaf Finished(Typing open) =>
        open.Item is TextItem { Text.IsBlank: true }
            ? open.Page.Leaf.Without(new HashSet<string> { open.Item.Id }, new HashSet<Stroke>())
            : open.Page.Leaf.Put(open.Item);

    Area Caret()
    {
        var (x, y, height) = typing!.Set.CaretAt(typing.Typist.Caret);
        var (cx, cy) = typing.Corner;
        return new(cx + x, cy + y, cx + x + 1, cy + y + height);
    }

    void ShowCaret()
    {
        if (Pages.ToList().IndexOf(typing!.Page) is var n && n < 0)
            return;
        var at = ToView(n, Caret());
        const double Spare = 40;
        var (dx, dy) = (
            at.X0 < Spare ? at.X0 - Spare
            : at.X1 > ViewWidth - Spare ? at.X1 - ViewWidth + Spare
            : 0,
            at.Y0 < Spare ? at.Y0 - Spare
            : at.Y1 > ViewHeight - Spare ? at.Y1 - ViewHeight + Spare
            : 0
        );
        if ((dx, dy) != (0, 0))
            Pan(dx, dy);
        var seen = ToView(n, Caret());
        words.SetCursorLocation(
            new()
            {
                X = (int)(seen.X0 + Left),
                Y = (int)(seen.Y0 + Top),
                Width = 1,
                Height = (int)seen.Height,
            }
        );
    }

    public void FinishTyping()
    {
        EndTitle(keep: true);
        if (typing is not { } open)
            return;
        typing = null;
        blink++;
        unfinished = "";
        words.Reset();
        words.FocusOut();
        words.OnCommit -= Commit;
        words.OnPreeditChanged -= Compose;
        ground.RemoveController(typingKeys!);
        typingKeys = null;
        SetWithout();
        Choices.Look = Choices.Look.Calm();
        if (!ReferenceEquals(open.Before, open.Page.Leaf))
            Remember(open.Page, open.Before);
        ToolChanged?.Invoke();
        Redraw();
    }

    // ---- Moving a text while the text tool is in hand ----

    /// <summary>The text or table under the pointer, which shows a bar to move it by.</summary>
    Item? pointedAt;

    /// <summary>The frame around a text in the view.</summary>
    Area FrameOf(int n, Item item)
    {
        var frame = item.Place.Grow(FrameRoom);
        return ToView(n, frame with { X1 = Math.Max(frame.X1, frame.X0 + NarrowestFrame) });
    }

    /// <summary>The bar on top of the frame.</summary>
    static Area GripOn(Area frame) => new(frame.X0 - 1, frame.Y0 - GripHigh, frame.X1 + 1, frame.Y0);

    static bool HasGrip(Item item) => item is TextItem or TableItem;

    /// <summary>The text or table at a spot in the view, counting its frame and its bar.</summary>
    Item? BoxAt(int n, double x, double y)
    {
        if (Pages.ElementAtOrDefault(n) is not { CanChange: true } page || n < run.First || n > run.Last)
            return null;
        bool Holds(Item item) => FrameOf(n, item) is var frame && (frame.Holds(x, y) || GripOn(frame).Holds(x, y));
        return typing is { } open && open.Page == page && Holds(open.Item) ? open.Item : page.Leaf.Items.LastOrDefault(i => HasGrip(i) && Holds(i));
    }

    /// <summary>The text or table that a press at a spot in the view takes hold of: by its bar, or by its frame while it is being typed.</summary>
    Item? GripAt(int n, double x, double y)
    {
        const double Inside = 3,
            Outside = 4;
        if (typing is null && Tool != Tool.Text || BoxAt(n, x, y) is not { } item)
            return null;
        var frame = FrameOf(n, item);
        if (GripOn(frame).Holds(x, y))
            return item;
        var isEdge = frame.Grow(Outside).Holds(x, y) && !frame.Grow(-Inside).Holds(x, y);
        return isEdge && item is TextItem && item.Id == typing?.Item.Id ? item : null;
    }

    void TakeByGrip(int n, Item item)
    {
        var page = Pages[n];
        FinishTyping();
        // NOTE: what was just typed is on the page as a newer item, and an empty text is not there at all.
        if (page.Leaf.Items.FirstOrDefault(i => i.Id == item.Id) is not { } now)
            return;
        SetPick(new(page, [now], []));
        doing = Doing.Moving;
        ShowCursor();
        Parts.Later(EdgeScrollMs, ScrollAtEdge);
    }

    /// <summary>Shows how to take hold of the text under the pointer.</summary>
    void DrawPointedAt(Gtk.Snapshot on)
    {
        if (pointedAt is not { } item || Tool != Tool.Text || doing != Doing.Nothing || picked is not null || item.Id == typing?.Item.Id)
            return;
        var n = Pages.ToList().FindIndex(p => p.Leaf.Items.Contains(item));
        if (n < run.First || n > run.Last)
            return;
        Frame(on, FrameOf(n, item), dashed: true);
        DrawGrip(on, FrameOf(n, item));
    }

    static void DrawGrip(Gtk.Snapshot on, Area frame)
    {
        const double Dot = 2,
            Apart = 5;
        var bar = GripOn(frame);
        on.AppendColor(Rgba(Theme.Now.Bar), Rect(bar));
        var (x, y) = (Math.Round(bar.Middle.X), Math.Round(bar.Middle.Y));
        for (var i = -2; i <= 2; i++)
            on.AppendColor(Rgba(Theme.Now.Page), Rect(x + i * Apart - Dot / 2, y - Dot / 2, Dot, Dot));
    }

    /// <summary>Whether a press at a spot in the view goes to the title and not to what is picked.</summary>
    bool IsForTitle(int n, double x, double y)
    {
        var (px, py) = ((x + Left - places[n].X) / Zoom, (y + Top - places[n].Y) / Zoom);
        return HandleAt(x, y) is null && !IsPicked(n, px, py) && IsOnTitle(n, px, py);
    }

    bool IsOverTyping(int n, double x, double y) =>
        typing is not null && Pages.ElementAtOrDefault(n) == typing.Page && typing.Item.Place.Grow(6 / Zoom).Holds(x, y);

    Spot SpotAt(double x, double y)
    {
        var (cx, cy) = typing!.Corner;
        return typing.Set.SpotAt(x - cx, y - cy);
    }

    void PressTyping(int n, double x, double y, bool select)
    {
        var open = typing!;
        if (open.Item is TableItem table)
        {
            if (EdgeAt(table, x) is { } column)
            {
                FinishTyping();
                if (Pages[n].Leaf.Items.FirstOrDefault(i => i.Id == table.Id) is TableItem now)
                    StartColumn(n, now, column);
                return;
            }
            var cell = PageArt.Set(table, open.Page.Leaf.Paper).CellAt(x - table.Place.X0, y - table.Place.Y0);
            if (cell != open.Cell)
                GoToCell(cell.Row, cell.Column);
        }
        else if (TickAt((TextItem)open.Item, x, y) is { } line)
        {
            open.Typist.Tick(line);
            Typed();
            return;
        }
        var spot = SpotAt(x, y);
        switch (clicks.Count)
        {
            case 2:
                open.Typist.SelectWord(spot);
                break;
            case 3:
                open.Typist.SelectLine(spot);
                break;
            default:
                open.Typist.Place(spot, select);
                break;
        }
        doing = Doing.Choosing;
        Parts.Later(EdgeScrollMs, ScrollAtEdge);
        Typed(changed: false);
    }

    void ChooseTo(double x, double y, int n)
    {
        if (typing is not { } open || clicks.Count > 1)
            return;
        // NOTE: a drag may leave the page of the text, and is then measured on the nearest one.
        var (px, py) = (x, y + (places[n].Y - places[Pages.ToList().IndexOf(open.Page)].Y) / Zoom);
        open.Typist.Place(SpotAt(px, py), select: true);
        Typed(changed: false);
    }

    void GoToCell(int row, int column)
    {
        var open = typing!;
        open.Cell = (row, column);
        open.Typist = new(TextIn(open.Item, open.Cell));
        Typed(changed: false);
    }

    /// <summary>Goes to the next cell. After the last one the table gets another row.</summary>
    void NextCell(int step)
    {
        var table = (TableItem)typing!.Item;
        var (row, column) = typing.Cell!.Value;
        var at = row * table.Columns.Length + column + step;
        if (at < 0)
            return;
        if (at >= table.Rows.Length * table.Columns.Length)
            ChangeTable(t => t.AddRow(t.Rows.Length));
        GoToCell(at / table.Columns.Length, at % table.Columns.Length);
        typing.Typist.SelectAll();
        Typed(changed: false);
    }

    void ChangeTable(Func<TableItem, TableItem> change)
    {
        if (typing is not { Item: TableItem table } open)
            return;
        var next = (TableItem)PageArt.Fit(change(table), open.Page.Leaf.Paper);
        var (row, column) = open.Cell!.Value;
        open.Item = next;
        (row, column) = (Math.Min(row, next.Rows.Length - 1), Math.Min(column, next.Columns.Length - 1));
        GoToCell(row, column);
        Typed();
    }

    public void AddRow() => ChangeTable(t => t.AddRow(typing!.Cell!.Value.Row + 1));

    public void AddColumn() => ChangeTable(t => t.AddColumn(typing!.Cell!.Value.Column + 1));

    public void DropRow() => ChangeTable(t => t.Rows.Length > 1 ? t.DropRow(typing!.Cell!.Value.Row) : t);

    public void DropColumn() => ChangeTable(t => t.Columns.Length > 1 ? t.DropColumn(typing!.Cell!.Value.Column) : t);

    /// <summary>Changes how letters look: the selected ones, those picked with the lasso, or the next ones.</summary>
    public void Restyle(Func<Look, Look> change)
    {
        if (typing is { } open)
        {
            open.Typist.Restyle(change);
            Choices.Look = open.Typist.Look;
            Typed();
            ground.GrabFocus();
            return;
        }
        Choices.Look = change(Choices.Look);
        if (picked is { } pick && pick.Items.Any(i => i is TextItem))
            Swap(
                pick,
                i => i is TextItem text ? PageArt.Fit(text with { Text = text.Text.Restyle(new(0, 0), text.Text.End, change) }, pick.Page.Leaf.Paper) : i,
                s => s
            );
        TypingChanged?.Invoke();
    }

    /// <summary>Changes the lines the caret or the selection is in.</summary>
    public void OnLines(Action<Typist> change)
    {
        if (typing is not { } open)
            return;
        change(open.Typist);
        Typed();
        ground.GrabFocus();
    }

    /// <summary>What a key does while typing. Letters come through the input method instead.</summary>
    bool Key(uint key, Gdk.ModifierType held)
    {
        if (typing is not { } open)
            return false;
        var typist = open.Typist;
        var (control, shift) = (held.HasFlag(Gdk.ModifierType.ControlMask), held.HasFlag(Gdk.ModifierType.ShiftMask));
        var before = typist.Text;
        switch (key)
        {
            case Gdk.Constants.KEY_Left or Gdk.Constants.KEY_KP_Left:
                typist.Move(-1, control, shift);
                break;
            case Gdk.Constants.KEY_Right or Gdk.Constants.KEY_KP_Right:
                typist.Move(1, control, shift);
                break;
            case Gdk.Constants.KEY_Up or Gdk.Constants.KEY_KP_Up:
                MoveLine(-1, shift);
                return true;
            case Gdk.Constants.KEY_Down or Gdk.Constants.KEY_KP_Down:
                MoveLine(1, shift);
                return true;
            case Gdk.Constants.KEY_Home or Gdk.Constants.KEY_KP_Home:
                typist.Place(control ? new(0, 0) : EndOfRow(-1), shift);
                break;
            case Gdk.Constants.KEY_End or Gdk.Constants.KEY_KP_End:
                typist.Place(control ? typist.Text.End : EndOfRow(1), shift);
                break;
            case Gdk.Constants.KEY_BackSpace:
                typist.Erase(-1, control);
                break;
            case Gdk.Constants.KEY_Delete or Gdk.Constants.KEY_KP_Delete:
                typist.Erase(1, control);
                break;
            case Gdk.Constants.KEY_Return or Gdk.Constants.KEY_KP_Enter:
                typist.Break();
                break;
            case Gdk.Constants.KEY_Tab or Gdk.Constants.KEY_ISO_Left_Tab when open.Cell is not null:
                NextCell(shift ? -1 : 1);
                return true;
            case Gdk.Constants.KEY_Tab or Gdk.Constants.KEY_ISO_Left_Tab:
                typist.Indent(shift ? -1 : 1);
                break;
            case Gdk.Constants.KEY_a when control:
                typist.SelectAll();
                break;
            default:
                return false;
        }
        Typed(changed: !ReferenceEquals(before, typist.Text));
        return true;
    }

    /// <summary>The beginning or the end of the line on the page, which may be part of a longer one that was typed.</summary>
    Spot EndOfRow(int way)
    {
        var (_, y, height) = typing!.Set.CaretAt(typing.Typist.Caret);
        return typing.Set.SpotAt(way * 1e4, y + height / 2);
    }

    void MoveLine(int way, bool select)
    {
        var open = typing!;
        var (x, y, height) = open.Set.CaretAt(open.Typist.Caret);
        var across = goal ?? x;
        var to = open.Set.SpotAt(across, way < 0 ? y - height * 0.4 : y + height * 1.4);
        if (to.Line == open.Typist.Caret.Line && open.Set.CaretAt(to).Y == y)
        {
            // NOTE: past the first or last line of a cell the caret goes on in the next one, and in a text to its very end.
            if (open is { Item: TableItem table, Cell: var (row, column) } && row + way >= 0 && row + way < table.Rows.Length)
            {
                GoToCell(row + way, column);
                return;
            }
            to = way < 0 ? new(0, 0) : open.Typist.Text.End;
        }
        open.Typist.Place(to, select);
        Typed(changed: false);
        goal = across;
    }

    void DrawTyping(Gtk.Snapshot on)
    {
        if (typing is not { } open || Pages.ToList().IndexOf(open.Page) is var n && n < 0)
            return;
        const double CaretWide = 1.6;
        var paper = open.Page.Leaf.Paper;
        var (x, y) = Origin(n);
        var seen = FrameOf(n, open.Item);
        Paint(on, seen.Grow(60), c =>
        {
            c.Translate(x, y);
            c.Scale(Zoom, Zoom);
            var (cx, cy) = open.Corner;
            if (open.Typist.HasSelection)
            {
                c.Colour(0x5b8dff, paper.IsDark ? 0.45 : 0.28);
                foreach (var area in open.Set.Behind(open.Typist.From, open.Typist.To))
                    c.Box(area.Moved(cx, cy));
                c.Fill();
            }
            PageArt.Draw(c, open.Page, open.Item, paper);
            var caret = Caret();
            if (caretOn && unfinished == "")
            {
                c.Colour(Tone.Seen(0xb4532f, paper.Colour));
                c.Rectangle(caret.X0 - CaretWide / Zoom / 2, caret.Y0, CaretWide / Zoom, caret.Height);
                c.Fill();
            }
            if (unfinished == "")
                return;
            var letters = new Setting(Passage.Of(unfinished, open.Typist.Look with { Under = true }), paper.Width, false, paper.Colour);
            c.Colour(paper.Colour);
            c.Rectangle(caret.X0, caret.Y0, letters.Width + 4, caret.Height);
            c.Fill();
            c.Translate(caret.X0, caret.Y0);
            letters.Draw(c);
        });
        if (open.Cell is null)
            Frame(on, seen, dashed: true);
        DrawGrip(on, seen);
    }
}
