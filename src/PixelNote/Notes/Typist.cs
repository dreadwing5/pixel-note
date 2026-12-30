using System.Globalization;

namespace PixelNote.Notes;

/// <summary>A text being typed: where the caret is, what is selected, and what the keys do to it. It knows nothing about the screen.</summary>
public sealed class Typist(Passage text)
{
    readonly Stack<(Passage Text, Spot Caret)> done = [],
        undone = [];

    /// <summary>The look that was chosen for the next letter, where it differs from the letters around it.</summary>
    Look? waiting;
    bool wasLetter;

    public Passage Text { get; private set; } = text;
    public Spot Caret { get; private set; } = text.End;
    public Spot Anchor { get; private set; } = text.End;
    public bool HasSelection => Caret != Anchor;
    public Spot From => Caret < Anchor ? Caret : Anchor;
    public Spot To => Caret < Anchor ? Anchor : Caret;
    public Line Line => Text.Lines[Caret.Line];

    /// <summary>How the next letter will look, or how the selected ones look at their beginning.</summary>
    public Look Look => waiting ?? (HasSelection ? Text.Lines[From.Line].LookAt(From.At + 1) : Line.LookAt(Caret.At));

    public Passage Selected => Text.Cut(From, To);
    public bool CanUndo => done.Count > 0;
    public bool CanRedo => undone.Count > 0;

    void Remember(bool letter = false)
    {
        // NOTE: letters typed in a row are undone together, up to the last space.
        if (!letter || !wasLetter)
            done.Push((Text, Caret));
        wasLetter = letter;
        undone.Clear();
    }

    void Set(Passage text, Spot caret)
    {
        (Text, Caret, Anchor, waiting) = (text, caret, caret, null);
    }

    public void Place(Spot at, bool select = false)
    {
        var line = Math.Clamp(at.Line, 0, Text.Lines.Length - 1);
        Caret = new(line, Math.Clamp(at.At, 0, Text.Lines[line].Length));
        if (!select)
            Anchor = Caret;
        (waiting, wasLetter) = (null, false);
    }

    public void SelectAll()
    {
        Place(new(0, 0));
        Place(Text.End, select: true);
    }

    public void SelectWord(Spot at)
    {
        var (from, to) = WordAt(at);
        Place(from);
        Place(to, select: true);
    }

    public void SelectLine(Spot at)
    {
        Place(at with { At = 0 });
        Place(at with { At = Text.Lines[at.Line].Length }, select: true);
    }

    (Spot From, Spot To) WordAt(Spot at)
    {
        var line = Text.Lines[at.Line].Text;
        var (from, to) = (at.At, at.At);
        while (from > 0 && char.IsLetterOrDigit(line[from - 1]))
            from--;
        while (to < line.Length && char.IsLetterOrDigit(line[to]))
            to++;
        return (at with { At = from }, at with { At = to });
    }

    /// <summary>One letter back or on, where a letter may be several characters, such as an emoji.</summary>
    public Spot Next(Spot at, int step, bool word = false)
    {
        var line = Text.Lines[at.Line].Text;
        if (step < 0 && at.At == 0)
            return at.Line == 0 ? at : new(at.Line - 1, Text.Lines[at.Line - 1].Length);
        if (step > 0 && at.At == line.Length)
            return at.Line == Text.Lines.Length - 1 ? at : new(at.Line + 1, 0);
        var to = at.At;
        if (word)
        {
            if (step < 0)
            {
                while (to > 0 && !char.IsLetterOrDigit(line[to - 1]))
                    to--;
                return at with { At = WordAt(at with { At = to }).From.At };
            }
            while (to < line.Length && !char.IsLetterOrDigit(line[to]))
                to++;
            return at with { At = WordAt(at with { At = to }).To.At };
        }
        if (step > 0)
            return at with { At = to + StringInfo.GetNextTextElementLength(line, to) };
        var starts = StringInfo.ParseCombiningCharacters(line[..to]);
        return at with { At = starts[^1] };
    }

    public void Move(int step, bool word, bool select)
    {
        // NOTE: an arrow without Shift goes to the end of a selection and not past it.
        if (HasSelection && !select)
            Place(step < 0 ? From : To);
        else
            Place(Next(Caret, step, word), select);
    }

    void Swap(Spot from, Spot to, Passage with)
    {
        var (text, end) = Text.Replace(from, to, with);
        Set(text, end);
    }

    /// <summary>Puts letters in the place of the selection, or at the caret.</summary>
    public void Type(string letters)
    {
        if (letters.Length == 0)
            return;
        var look = Look;
        Remember(letter: !HasSelection && letters.Length <= 2 && letters != " ");
        Swap(From, To, Passage.Of(letters, look));
        if (letters == " ")
            Shorthand();
    }

    /// <summary>Puts text with its own looks at the caret.</summary>
    public void Insert(Passage passage)
    {
        Remember();
        Swap(From, To, passage);
    }

    /// <summary>What is typed at the beginning of a line can turn it into a list or a heading.</summary>
    void Shorthand()
    {
        if (Line.Kind != LineKind.Text)
            return;
        LineKind? kind = Line.Text[..Caret.At] switch
        {
            "- " or "* " => LineKind.Bullet,
            "1. " or "1) " => LineKind.Number,
            "[] " or "[ ] " => LineKind.Todo,
            "# " => LineKind.Title,
            "## " => LineKind.Heading,
            "### " => LineKind.Subheading,
            _ => null,
        };
        if (kind is not { } wanted)
            return;
        // NOTE: a step of its own, so that undo brings back just what was typed.
        Remember();
        var (text, end) = Text.Replace(new(Caret.Line, 0), Caret, Passage.Empty(Look));
        Set(text.OnLines(end.Line, end.Line, (_, line) => line with { Kind = wanted }), end);
    }

    public void Break()
    {
        if (!HasSelection && Line is { IsList: true, Length: 0 })
        {
            // NOTE: Enter in an empty line of a list leaves the list, one step out at a time.
            if (Line.Indent > 0)
                Indent(-1);
            else
                SetKind(LineKind.Text);
            return;
        }
        var look = Look;
        Remember();
        var empty = Text.Lines[From.Line] with { Runs = [new("", look)] };
        Swap(From, To, new([empty, empty]));
        var above = Text.Lines[Caret.Line - 1];
        // NOTE: a list goes on in the next line, a heading does not.
        var kind = above.IsList ? above.Kind : LineKind.Text;
        Text = Text.OnLines(Caret.Line, Caret.Line, (_, line) =>
            line with
            {
                Kind = above.IsList || line.Length == 0 ? kind : above.Kind,
                Indent = above.Indent,
                Side = above.Side,
                Done = false,
            }
        );
    }

    public void Erase(int step, bool word = false)
    {
        if (HasSelection)
        {
            Remember();
            Swap(From, To, Passage.Empty(Look));
            return;
        }
        if (step < 0 && Caret.At == 0 && Line.Indent > 0)
        {
            Indent(-1);
            return;
        }
        if (step < 0 && Caret.At == 0 && Line.Kind != LineKind.Text)
        {
            SetKind(LineKind.Text);
            return;
        }
        var other = Next(Caret, step, word);
        if (other == Caret)
            return;
        var look = Look;
        Remember();
        var (from, to) = other < Caret ? (other, Caret) : (Caret, other);
        Swap(from, to, Passage.Empty(look));
    }

    /// <summary>Changes the look of the selection, or of the next letter.</summary>
    public void Restyle(Func<Look, Look> change)
    {
        if (!HasSelection && Line.Length > 0)
        {
            waiting = change(Look);
            return;
        }
        Remember();
        waiting = null;
        Text = Text.Restyle(From, To, change);
    }

    void OnLines(Func<Line, Line> change)
    {
        Remember();
        Text = Text.OnLines(From.Line, To.Line, (_, line) => change(line));
    }

    /// <summary>Makes the selected lines a kind. If they all are that already, they become plain text.</summary>
    public void SetKind(LineKind kind)
    {
        var all = Enumerable.Range(From.Line, To.Line - From.Line + 1).All(n => Text.Lines[n].Kind == kind);
        OnLines(line => line with { Kind = all ? LineKind.Text : kind, Done = false });
    }

    public void SetSide(Side side) => OnLines(line => line with { Side = side });

    public void Indent(int by)
    {
        const int Deepest = 6;
        OnLines(line => line with { Indent = Math.Clamp(line.Indent + by, 0, Deepest) });
    }

    public void Tick(int line)
    {
        Remember();
        Text = Text.OnLines(line, line, (_, l) => l with { Done = !l.Done });
    }

    public void Undo() => Replay(done, undone);

    public void Redo() => Replay(undone, done);

    void Replay(Stack<(Passage, Spot)> from, Stack<(Passage, Spot)> to)
    {
        if (!from.TryPop(out var step))
            return;
        to.Push((Text, Caret));
        Set(step.Item1, step.Item2);
        wasLetter = false;
    }
}
