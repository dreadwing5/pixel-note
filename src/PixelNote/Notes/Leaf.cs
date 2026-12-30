using System.Text.Json.Serialization;

namespace PixelNote.Notes;

/// <summary>All that is on a page. It never changes: every edit makes a new one, so undoing is going back to the one before.</summary>
public sealed record Leaf
{
    /// <summary>What this version writes. A page of a later version is shown but not saved.</summary>
    public const int Newest = 1;

    public int Version { get; init; } = Newest;
    public string Title { get; init; } = "";
    public DateTime Created { get; init; } = DateTime.UtcNow;
    public DateTime Changed { get; init; } = DateTime.UtcNow;
    public bool Marked { get; init; }
    public Paper Paper { get; init; } = new();

    /// <summary>Text, pictures and tables, the lowest first. Ink lies over them all.</summary>
    public Item[] Items { get; init; } = [];

    /// <summary>In a file of its own, ink.inkml.</summary>
    [JsonIgnore]
    public Stroke[] Ink { get; init; } = [];

    [JsonIgnore]
    public bool IsEmpty => Items.Length == 0 && Ink.Length == 0;

    /// <summary>What the page is called: its title, or else the first words typed on it, the heading before anything else.</summary>
    [JsonIgnore]
    public string Name
    {
        get
        {
            if (Title != "")
                return Title;
            var lines = Items.OfType<TextItem>().OrderBy(t => t.Place.Y0).SelectMany(t => t.Text.Lines).Where(l => !string.IsNullOrWhiteSpace(l.Text)).ToList();
            return (
                lines.FirstOrDefault(l => l.Kind == LineKind.Title) ?? lines.FirstOrDefault(l => l.Kind == LineKind.Heading) ?? lines.FirstOrDefault()
            )?.Text.Trim() ?? "";
        }
    }

    public Leaf Put(Item item) => this with { Items = Items.Any(i => i.Id == item.Id) ? [.. Items.Select(i => i.Id == item.Id ? item : i)] : [.. Items, item] };

    public Leaf Without(IReadOnlySet<string> ids, IReadOnlySet<Stroke> strokes) =>
        this with
        {
            Items = ids.Count == 0 ? Items : [.. Items.Where(i => !ids.Contains(i.Id))],
            Ink = strokes.Count == 0 ? Ink : [.. Ink.Where(s => !strokes.Contains(s))],
        };

    public Leaf Write(params ReadOnlySpan<Stroke> strokes) => this with { Ink = [.. Ink, .. strokes] };

    /// <summary>An endless page is a little longer than what is on it, and never shorter than an ordinary one.</summary>
    public Leaf Fitted()
    {
        const double Spare = 240,
            Step = 120;
        if (!Paper.Endless)
            return this;
        var bottom = Items.Select(i => i.Place.Y1).Concat(Ink.Select(s => s.Bounds.Y1)).DefaultIfEmpty(0).Max();
        var height = Math.Max(Paper.Width * Paper.Sizes[0].Height / Paper.Sizes[0].Width, Math.Ceiling((bottom + Spare) / Step) * Step);
        return height == Paper.Height ? this : this with { Paper = Paper with { Height = height } };
    }

    /// <summary>The parts of the page that look different on another version of it. Null means all of it.</summary>
    public IEnumerable<Area>? ChangedFrom(Leaf before)
    {
        if (before.Paper != Paper)
            return null;
        var areas = new List<Area>();
        if (!ReferenceEquals(before.Ink, Ink))
        {
            var (old, now) = (before.Ink.ToHashSet(), Ink.ToHashSet());
            areas.AddRange(before.Ink.Where(s => !now.Contains(s)).Concat(Ink.Where(s => !old.Contains(s))).Select(s => s.Bounds));
        }
        if (!ReferenceEquals(before.Items, Items))
        {
            areas.AddRange(
                before
                    .Items.Except(Items, ReferenceEqualityComparer.Instance)
                    .Concat(Items.Except(before.Items, ReferenceEqualityComparer.Instance))
                    .Cast<Item>()
                    .Select(i => i.Place)
            );
            if (before.Items.Length == Items.Length && areas.Count == 0)
                areas.AddRange(Items.Select(i => i.Place));
        }
        return areas;
    }
}
