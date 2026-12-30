using System.Runtime.CompilerServices;
using PixelNote.Notes;

namespace PixelNote.Tests;

/// <summary>A folder for notebooks that lasts as long as one test. Tests never see the notes of whoever runs them.</summary>
public sealed class Desk : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("pixel-note-test-").FullName;

    public string Root => Path.Combine(folder, "Notes");
    public Notebook Notebook { get; }
    public Section Section => Notebook.Sections[0];

    public Desk()
    {
        Library.Open(Root);
        Notebook = Library.Add("Physics", 0x3a7bd5, new Paper());
    }

    [ModuleInitializer]
    internal static void Prepare()
    {
        Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", Directory.CreateTempSubdirectory("pixel-note-test-").FullName);
        Adw.Module.Initialize();
    }

    /// <summary>Reads everything from the disk again, as the next start of the app does.</summary>
    public Notebook Reopened()
    {
        foreach (var section in Library.Notebooks.SelectMany(n => n.Sections))
            section.Save();
        Writer.Finish();
        Library.Open(Root);
        return Library.Notebooks.Single(n => n.Id == Notebook.Id);
    }

    public string FileOf(params string[] parts) => Path.Combine([folder, .. parts]);

    public void Dispose()
    {
        Writer.Finish();
        Directory.Delete(folder, true);
    }

    public static Stroke Line(double x0, double y0, double x1, double y1, PenKind kind = PenKind.Ball, int dots = 11) =>
        new(
            kind,
            0x1a4fd6,
            1.6,
            [
                .. Enumerable
                    .Range(0, dots)
                    .Select(i => new Dot((float)(x0 + (x1 - x0) * i / (dots - 1)), (float)(y0 + (y1 - y0) * i / (dots - 1)), i / (dots - 1f), i * 8)),
            ]
        );

    public static TextItem Text(string words, double x = 50, double y = 80) =>
        new() { Text = Passage.Of(words, Look.Usual), Place = new(x, y, x + 100, y + 20) };
}

/// <summary>The library is one for the whole app, so tests that use it run one after the other.</summary>
[CollectionDefinition(Name)]
public sealed class OneLibrary
{
    public const string Name = "library";
}
