using System.Text.Json;
using System.Text.Json.Serialization;
using PixelNote.Notes;

namespace PixelNote.Data;

public enum PenCursor
{
    Cross,
    Arrow,
}

/// <summary>The colour and width a pen was last used with.</summary>
public sealed class PenChoice
{
    public uint Colour { get; set; } = 0x1a4fd6;
    public double Width { get; set; } = 1.6;
}

/// <summary>Where the user was in a notebook, so it opens there again.</summary>
public sealed class Place
{
    public string Section { get; set; } = "";
    public string Page { get; set; } = "";
    public double Zoom { get; set; }
    public DateTime Opened { get; set; }
}

/// <summary>Choices of the user, in ~/.config/pixel-note/settings.json.</summary>
public sealed class Settings
{
    /// <summary>"dusk", "lofi", or empty to follow the desktop.</summary>
    public string Theme { get; set; } = "";

    /// <summary>The folder with the notebooks. Empty means Notes in the home folder.</summary>
    public string Folder { get; set; } = "";

    /// <summary>The notebook that was open when the app was closed. It opens again at the next start.</summary>
    public string LastNotebook { get; set; } = "";
    public Dictionary<string, Place> Places { get; set; } = [];

    /// <summary>The paper of the next notebook.</summary>
    public Paper Paper { get; set; } = new() { Endless = true };

    /// <summary>The size of the sheets that infinite pages are cut into for a PDF or the printer.</summary>
    public string SheetSize { get; set; } = Notes.Paper.Sizes[0].Name;
    public PenKind Pen { get; set; } = PenKind.Fountain;
    public Dictionary<PenKind, PenChoice> Pens { get; set; } = [];
    public bool StraightMarker { get; set; }
    public ShapeKind Shape { get; set; } = ShapeKind.Square;
    public uint ShapeColour { get; set; } = 0x1a4fd6;
    public double ShapeWidth { get; set; } = 1.6;

    /// <summary>Whether the eraser takes whole strokes, or only what it touches.</summary>
    public bool EraseWhole { get; set; } = true;
    public double EraserSize { get; set; } = 7;
    public Look Look { get; set; } = Look.Usual;
    public bool Sidebar { get; set; } = true;

    /// <summary>Whether the pages on the side are a list of names, and not small pictures.</summary>
    public bool PagesAsList { get; set; }

    /// <summary>Whether the colours and sizes of a tool go away when they are not used.</summary>
    public bool HideTools { get; set; } = true;

    /// <summary>What the mouse looks like while it writes or draws.</summary>
    public PenCursor PenCursor { get; set; }
    public int Width { get; set; } = 1280;
    public int Height { get; set; } = 900;
    public bool Maximized { get; set; }

    [JsonIgnore]
    public string Root => Folder != "" ? Folder : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Notes");

    /// <summary>What a pen was last used with.</summary>
    public PenChoice Of(PenKind pen)
    {
        if (!Pens.TryGetValue(pen, out var choice))
            Pens[pen] = choice = pen switch
            {
                PenKind.Marker => new() { Colour = 0xffe45c, Width = 14 },
                PenKind.Pencil => new() { Colour = 0x1e1e1e, Width = 1.6 },
                _ => new(),
            };
        return choice;
    }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    WriteIndented = true,
    UseStringEnumConverter = true,
    Converters = [typeof(HexColour)]
)]
[JsonSerializable(typeof(Settings))]
sealed partial class SettingShapes : JsonSerializerContext;

/// <summary>The app's own file. Notes are not in it.</summary>
public static class Store
{
    static readonly string SettingsFile = Path.Combine(
        Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } set
            ? set
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config"),
        "pixel-note",
        "settings.json"
    );

    public static Settings Settings { get; } = ReadSettings();

    static Settings ReadSettings()
    {
        try
        {
            return File.Exists(SettingsFile) ? Files.Read(SettingsFile, SettingShapes.Default.Settings) : new();
        }
        // NOTE: a damaged file is put aside, not overwritten, so the choices can still be looked up by hand.
        catch (Exception e) when (e is JsonException or InvalidDataException)
        {
            File.Move(SettingsFile, SettingsFile + ".damaged", true);
            return new();
        }
    }

    public static void SaveSettings() => Files.Write(SettingsFile, Settings, SettingShapes.Default.Settings);
}
