using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace PixelNote.Notes;

/// <summary>Writes colours as "#1a4fd6", so that a person can read them in the files.</summary>
public sealed class HexColour : JsonConverter<uint>
{
    public override uint Read(ref Utf8JsonReader from, Type type, JsonSerializerOptions options) => Convert.ToUInt32(from.GetString()!.TrimStart('#'), 16);

    public override void Write(Utf8JsonWriter to, uint colour, JsonSerializerOptions options) => to.WriteStringValue($"#{colour:x6}");
}

/// <summary>notebook.json: what a notebook is called and the order of its sections, which are folders beside it.</summary>
public sealed record NotebookFile(string Id, string Name, uint Colour, DateTime Created, string[] Sections);

/// <summary>section.json: what a section is called and the order of its pages, which are folders beside it.</summary>
public sealed record SectionFile(string Id, string Name, uint Colour, string[] Pages);

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    WriteIndented = true,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    Converters = [typeof(HexColour)]
)]
[JsonSerializable(typeof(Leaf)), JsonSerializable(typeof(NotebookFile)), JsonSerializable(typeof(SectionFile)), JsonSerializable(typeof(BinFile))]
public sealed partial class NoteShapes : JsonSerializerContext;

/// <summary>Reading and writing files so that a crash or a full disk never leaves half of one.</summary>
public static class Files
{
    public static T Read<T>(string file, JsonTypeInfo<T> shape)
        where T : class
    {
        using var from = File.OpenRead(file);
        return JsonSerializer.Deserialize(from, shape) ?? throw new InvalidDataException($"{Path.GetFileName(file)} is empty.");
    }

    public static void Write<T>(string file, T value, JsonTypeInfo<T> shape) => Write(file, to => JsonSerializer.Serialize(to, value, shape));

    /// <summary>Writes a new file beside the old one, waits until it is on the disk, and only then puts it in place.</summary>
    public static void Write(string file, Action<Stream> fill)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var fresh = file + ".new";
        using (var to = File.Create(fresh))
        {
            fill(to);
            to.Flush(flushToDisk: true);
        }
        File.Move(fresh, file, true);
    }

    /// <summary>A name for a new folder that is close to what the user typed, and not taken.</summary>
    public static string FolderFor(string parent, string name)
    {
        const int Longest = 60;
        var safe = string.Concat(name.Select(c => char.IsControl(c) || "/\\:*?\"<>|".Contains(c) ? ' ' : c)).Trim(' ', '.');
        safe = safe.Length == 0 ? "Untitled" : safe[..Math.Min(Longest, safe.Length)].Trim(' ', '.');
        var free = safe;
        for (var n = 2; Path.Exists(Path.Combine(parent, free)); n++)
            free = $"{safe} {n}";
        return free;
    }
}

/// <summary>Writes files one after the other, away from the window, so that writing never makes the pen wait.</summary>
public static class Writer
{
    static readonly BlockingCollection<Action> Jobs = [];

    /// <summary>Says why something could not be written. Called on the writer's own thread.</summary>
    public static event Action<string>? Failed;

    static Writer() => new Thread(Run) { IsBackground = true, Name = "Writer" }.Start();

    static void Run()
    {
        foreach (var job in Jobs.GetConsumingEnumerable())
            job();
    }

    public static void Do(Action write, Action undo) =>
        Jobs.Add(() =>
        {
            try
            {
                write();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                undo();
                Failed?.Invoke(e.Message);
            }
        });

    /// <summary>Waits until everything asked for so far is on the disk.</summary>
    public static void Finish()
    {
        using var done = new ManualResetEventSlim();
        Jobs.Add(done.Set);
        done.Wait();
    }
}
