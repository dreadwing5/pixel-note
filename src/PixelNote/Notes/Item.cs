using System.Text.Json.Serialization;

namespace PixelNote.Notes;

/// <summary>Something on a page that is not ink. It never changes: every edit makes a new one with the same id.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(TextItem), "text")]
[JsonDerivedType(typeof(PictureItem), "picture")]
[JsonDerivedType(typeof(TableItem), "table")]
public abstract record Item
{
    public string Id { get; init; } = NewId();
    public Area Place { get; init; }

    public static string NewId() => Guid.NewGuid().ToString("N")[..12];

    public Item Moved(double dx, double dy) => this with { Place = Place.Moved(dx, dy) };

    public abstract Item Scaled(double by, double fromX, double fromY);

    /// <summary>The words in it, for searching.</summary>
    [JsonIgnore]
    public virtual string Words => "";
}

/// <summary>Typed text. Without a set width it is as wide as its longest line, up to the edge of the page.</summary>
public sealed record TextItem : Item
{
    public Passage Text { get; init; } = Passage.Empty(Look.Usual);
    public bool HasWidth { get; init; }
    public override string Words => Text.Text;

    public override Item Scaled(double by, double fromX, double fromY) => this with { Place = Place.Scaled(by, fromX, fromY), Text = Text.Scaled(by) };
}

/// <summary>A picture. File is its name in the page's folder.</summary>
public sealed record PictureItem : Item
{
    public string File { get; init; } = "";

    public override Item Scaled(double by, double fromX, double fromY) => this with { Place = Place.Scaled(by, fromX, fromY) };
}

/// <summary>A table. Its rows are as high as the text in them.</summary>
public sealed record TableItem : Item
{
    public double[] Columns { get; init; } = [];
    public Passage[][] Rows { get; init; } = [];

    /// <summary>Whether the first row is a heading.</summary>
    public bool Head { get; init; } = true;
    public override string Words => string.Join('\n', Rows.Select(row => string.Join('\t', row.Select(cell => cell.Text))));

    public static TableItem New(int rows, int columns, double width, Look look) =>
        new()
        {
            Columns = [.. Enumerable.Repeat(width / columns, columns)],
            Rows = [.. Enumerable.Range(0, rows).Select(row => EmptyRow(columns, look, row == 0))],
        };

    static Passage[] EmptyRow(int columns, Look look, bool head) => [.. Enumerable.Range(0, columns).Select(_ => Passage.Empty(look with { Bold = head }))];

    public override Item Scaled(double by, double fromX, double fromY) =>
        this with
        {
            Place = Place.Scaled(by, fromX, fromY),
            Columns = [.. Columns.Select(c => c * by)],
            Rows = [.. Rows.Select(row => row.Select(cell => cell.Scaled(by)).ToArray())],
        };

    public TableItem With(int row, int column, Passage text) =>
        this with
        {
            Rows = [.. Rows.Select((cells, r) => r != row ? cells : [.. cells.Select((cell, c) => c != column ? cell : text)])],
        };

    public TableItem AddRow(int at)
    {
        var look = Rows[Math.Clamp(at - 1, 0, Rows.Length - 1)][0].Lines[0].LookAt(0);
        return this with { Rows = [.. Rows[..at], EmptyRow(Columns.Length, look with { Bold = false }, false), .. Rows[at..]] };
    }

    /// <summary>A new column takes its room from the others, so that the table does not grow past the page.</summary>
    public TableItem AddColumn(int at)
    {
        var (all, count) = (Columns.Sum(), Columns.Length);
        var shrunk = Columns.Select(c => c * count / (count + 1)).ToArray();
        return this with
        {
            Columns = [.. shrunk[..at], all / (count + 1), .. shrunk[at..]],
            Rows = [.. Rows.Select(row => (Passage[])[.. row[..at], Passage.Empty(row[Math.Clamp(at - 1, 0, count - 1)].Lines[0].LookAt(0)), .. row[at..]])],
        };
    }

    public TableItem DropRow(int at) => this with { Rows = [.. Rows[..at], .. Rows[(at + 1)..]] };

    public TableItem DropColumn(int at) =>
        this with
        {
            Columns = [.. Columns[..at], .. Columns[(at + 1)..]],
            Rows = [.. Rows.Select(row => (Passage[])[.. row[..at], .. row[(at + 1)..]])],
        };
}
