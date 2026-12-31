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
        HandleAway = 6,
        MoveSide = 24,
        WidthWide = 4,
        WidthHigh = 20;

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
            pointedAt = default;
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

    // ---- Moving a text, and making it wider or narrower, while the text tool is in hand ----

    /// <summary>What a text shows beside it: a handle to move it by, and one on its right edge that makes it wider or narrower.</summary>
    enum Hold
    {
        None,
        Move,
        Width,
    }

    /// <summary>The text or table under the pointer, and which of its handles.</summary>
    (Item? Item, Hold Hold) pointedAt;

    /// <summary>The text that was being typed when it was taken hold of. Typing goes on in it afterwards.</summary>
    (string Id, Spot Caret)? typedLast;

    /// <summary>The page before a text on it got another width, and how wide the text was.</summary>
    (Page Page, Leaf Before, TextItem Text)? widening;

    /// <summary>The handle left of the first line, in the view.</summary>
    Area MoveHandle(int n, Item item)
    {
        var at = ToView(n, item.Place);
        var middle = item is TextItem text && PageArt.Set(text, Pages[n].Leaf.Paper).CaretAt(new(0, 0)) is var first ? first.Y + first.Height / 2 : 14;
        // NOTE: a text at the edge of the view still has to be got hold of.
        var (x, y) = (Math.Round(Math.Max(0, at.X0 - HandleAway - MoveSide)), Math.Round(at.Y0 + middle * Zoom - MoveSide / 2));
        return new(x, y, x + MoveSide, y + MoveSide);
    }

    /// <summary>The handle on the right edge, in the view.</summary>
    Area WidthHandle(int n, Item item)
    {
        var at = ToView(n, item.Place);
        var (x, y) = (Math.Round(at.X1 + HandleAway), Math.Round(at.Middle.Y - WidthHigh / 2));
        return new(x, y, x + WidthWide, y + WidthHigh);
    }

    /// <summary>The text or table at a spot in the view, counting its handles and the way to them.</summary>
    (Item? Item, Hold Hold) HoldAt(int n, double x, double y)
    {
        const double Reach = 4;
        if (typing is null && Tool != Tool.Text || Pages.ElementAtOrDefault(n) is not { CanChange: true } page || n < run.First || n > run.Last)
            return default;
        if (typing is { } open && open.Page == page && Of(open.Item) is { Item: not null } typed)
            return typed;
        return page.Leaf.Items.Reverse().Where(i => i is TextItem or TableItem && i.Id != typing?.Item.Id).Select(Of).FirstOrDefault(h => h.Item is not null);

        (Item? Item, Hold Hold) Of(Item item)
        {
            if (MoveHandle(n, item) is var move && move.Holds(x, y, Reach))
                return (item, Hold.Move);
            if (item is TextItem && WidthHandle(n, item).Holds(x, y, Reach))
                return (item, Hold.Width);
            var all = ToView(n, item.Place).Grow(HitReach).With(move);
            return ((item is TextItem ? all.With(WidthHandle(n, item)) : all).Holds(x, y) ? item : null, Hold.None);
        }
    }

    void TakeHold(int n, Item item, Hold hold)
    {
        var page = Pages[n];
        typedLast = typing is { Cell: null } open && open.Item.Id == item.Id ? (item.Id, open.Typist.Caret) : null;
        FinishTyping();
        // NOTE: what was just typed is on the page as a newer item, and an empty text is not there at all.
        if (page.Leaf.Items.FirstOrDefault(i => i.Id == item.Id) is not { } now)
            return;
        if (hold == Hold.Width && now is TextItem text)
            (doing, widening) = (Doing.Widening, (page, page.Leaf, text));
        else
        {
            SetPick(new(page, [now], []));
            doing = Doing.Moving;
            Parts.Later(EdgeScrollMs, ScrollAtEdge);
        }
        ShowCursor();
    }

    /// <summary>Makes the text as wide as it is dragged. Its words go on in the next line right away.</summary>
    void DragWidth(double x)
    {
        const double Narrowest = 40;
        if (widening is not var (page, _, text) || Pages.ToList().IndexOf(page) is var n && n < 0)
            return;
        var most = Math.Max(Narrowest, Room(n).Width - text.Place.X0);
        var width = Math.Clamp(text.Place.Width + (x - pressed.X) / Zoom, Narrowest, most);
        var old = page.Leaf;
        var sized = PageArt.Fit(Wider(text, width), old.Paper);
        page.Change(old.Put(sized));
        Refresh(page, old);
        pointedAt = (sized, Hold.Width);
    }

    void DropWidth()
    {
        if (widening is not var (page, before, _))
            return;
        widening = null;
        Remember(page, before);
    }

    /// <summary>Goes on typing where it was left to move the text or to change its width.</summary>
    void TypeAgain()
    {
        if (typedLast is not var (id, caret))
            return;
        typedLast = null;
        if (Pages.FirstOrDefault(p => p.Leaf.Items.Any(i => i.Id == id)) is not { } page || page.Leaf.Items.First(i => i.Id == id) is not TextItem text)
            return;
        var typist = new Typist(text.Text);
        typist.Place(caret, false);
        Begin(new(page, text, page.Leaf, typist, null));
    }

    /// <summary>Shows the handles of the text under the pointer. The one to move it by stays while the text is being typed.</summary>
    void DrawHandles(Gtk.Snapshot on)
    {
        const double Edge = 2,
            Dot = 4,
            Apart = 6;
        if (picked is not null || doing is not (Doing.Nothing or Doing.Widening or Doing.Choosing))
            return;
        if (typing is { } open)
            Show(open.Item, open.Item.Id == pointedAt.Item?.Id);
        if (pointedAt.Item is { } item && item.Id != typing?.Item.Id)
            Show(item, true);

        void Show(Item known, bool isPointedAt)
        {
            var isTyped = known.Id == typing?.Item.Id;
            var n = Pages.ToList().FindIndex(p => isTyped ? p == typing!.Page : p.Leaf.Items.Any(i => i.Id == known.Id));
            if (n < run.First || n > run.Last)
                return;
            // NOTE: it may have been moved or changed since the pointer came over it.
            var item = isTyped ? known : Pages[n].Leaf.Items.First(i => i.Id == known.Id);
            var paper = Pages[n].Leaf.Paper;
            Gdk.RGBA Ink(double share) => Rgba($"#{Tone.Mix(paper.Colour, paper.IsDark ? 0xffffffu : 0x242329u, share):x6}");
            var held = isPointedAt ? pointedAt.Hold : Hold.None;
            var bar = Rgba(Theme.Now.Bar);
            if (doing != Doing.Widening)
            {
                var move = MoveHandle(n, item);
                on.AppendColor(held == Hold.Move ? bar : Ink(0.24), Rect(move));
                on.AppendColor(held == Hold.Move ? bar : Ink(0.03), Rect(move.Grow(-Edge)));
                var (x, y) = (move.X0 + (MoveSide - Apart - Dot) / 2, move.Y0 + (MoveSide - 2 * Apart - Dot) / 2);
                for (var row = 0; row < 3; row++)
                for (var column = 0; column < 2; column++)
                    on.AppendColor(held == Hold.Move ? Rgba(Theme.Now.Page) : Ink(0.85), Rect(x + column * Apart, y + row * Apart, Dot, Dot));
            }
            if (isPointedAt && item is TextItem)
                on.AppendColor(held == Hold.Width ? bar : Ink(0.5), Rect(WidthHandle(n, item)));
        }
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
        var seen = ToView(n, open.Item.Place);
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
    }
}
