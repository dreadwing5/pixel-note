using System.Runtime.InteropServices;
using PixelNote.Notes;

namespace PixelNote.Ui;

/// <summary>The colours and sizes to choose from.</summary>
static partial class Palette
{
    public static readonly (uint Colour, string Name)[] Inks =
    [
        (0x1e1e1e, "Black"),
        (0x1a4fd6, "Blue"),
        (0xe03131, "Red"),
        (0x2f9e44, "Green"),
        (0xf08c00, "Orange"),
        (0x7048e8, "Purple"),
        (0xd6336c, "Pink"),
        (0x0c8599, "Teal"),
    ];
    public static readonly (uint Colour, string Name)[] Markers =
    [
        (0xffe45c, "Yellow"),
        (0x9ff08a, "Green"),
        (0x8fd8ff, "Blue"),
        (0xffb3d9, "Pink"),
        (0xffb870, "Orange"),
        (0xd0bfff, "Purple"),
        (0x96f2d7, "Mint"),
        (0xffa8a8, "Red"),
    ];

    /// <summary>The colours of notebooks and sections.</summary>
    public static readonly (uint Colour, string Name)[] Covers =
    [
        (0x3a7bd5, "Blue"),
        (0xc8553d, "Brick"),
        (0x5b8c5a, "Green"),
        (0xe0a030, "Gold"),
        (0x7a5ea8, "Violet"),
        (0xc76b8f, "Rose"),
        (0x3b8f8c, "Teal"),
        (0x4a4a55, "Slate"),
    ];
    public static readonly double[] PenWidths = [0.8, 1.6, 2.6, 4.5];
    public static readonly double[] MarkerWidths = [8, 14, 22];
    public static readonly double[] EraserSizes = [4, 7, 14];
    public static readonly double[] TextSizes = [9, 11, 12, 14, 16, 18, 24, 32, 48];

    public static string Style =>
        string.Join('\n', Inks.Concat(Markers).Concat(Covers).Concat(Paper.Colours).Select(c => c.Colour).Distinct().Select(Rule)) + '\n';

    static string Rule(uint colour) => $"button.{Class(colour)} > box, box.{Class(colour)} {{ background: #{colour:x6}; }}";

    static string Class(uint colour) => $"c{colour:x6}";

    static readonly HashSet<uint> Extra = [];

    /// <summary>Makes a colour known that is not one of ours, such as one from the colour window.</summary>
    static string ClassOf(uint colour)
    {
        if (!Inks.Concat(Markers).Concat(Covers).Concat(Paper.Colours).Any(c => c.Colour == colour) && Extra.Add(colour))
            Theme.AddRule(Rule(colour));
        return Class(colour);
    }

    /// <summary>A button with a square of a colour.</summary>
    public static Gtk.Button Square(uint colour, string name, bool on, Action act)
    {
        var button = Parts.Icon("select", name, act);
        button.SetChild(Dot(colour));
        button.AddCssClass("colour");
        button.Look("on", on);
        return button;
    }

    /// <summary>A small square of a colour.</summary>
    public static Gtk.Box Dot(uint colour)
    {
        var square = Parts.Across(0);
        square.Halign = square.Valign = Gtk.Align.Center;
        square.AddCssClass("dot");
        square.AddCssClass(ClassOf(colour));
        return square;
    }

    [LibraryImport("libgtk-4.so.1")]
    private static unsafe partial void gtk_color_dialog_choose_rgba(
        nint dialog,
        nint parent,
        in Rgba initial,
        nint cancellable,
        delegate* unmanaged<nint, nint, nint, void> done,
        nint data
    );

    [LibraryImport("libgtk-4.so.1")]
    private static unsafe partial Rgba* gtk_color_dialog_choose_rgba_finish(nint dialog, nint result, nint error);

    [LibraryImport("libgtk-4.so.1")]
    private static unsafe partial void gdk_rgba_free(Rgba* colour);

    /// <summary>GdkRGBA.</summary>
    [StructLayout(LayoutKind.Sequential)]
    readonly record struct Rgba(float Red, float Green, float Blue, float Alpha);

    /// <summary>Lets the user choose any colour. Null when the window was closed. GirCore does not offer the call.</summary>
    public static async Task<uint?> Pick(Gtk.Window over, uint now)
    {
        using var dialog = Gtk.ColorDialog.New();
        dialog.WithAlpha = false;
        var done = new TaskCompletionSource<uint?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var colour = new Rgba((now >> 16) / 255f, (now >> 8 & 255) / 255f, (now & 255) / 255f, 1);
        unsafe
        {
            gtk_color_dialog_choose_rgba(
                dialog.Handle.DangerousGetHandle(),
                over.Handle.DangerousGetHandle(),
                colour,
                0,
                &Picked,
                GCHandle.ToIntPtr(GCHandle.Alloc(done))
            );
        }
        return await done.Task;
    }

    [UnmanagedCallersOnly]
    static unsafe void Picked(nint dialog, nint result, nint data)
    {
        var waiting = GCHandle.FromIntPtr(data);
        var chosen = gtk_color_dialog_choose_rgba_finish(dialog, result, 0);
        static uint Part(float part) => (uint)Math.Round(Math.Clamp(part, 0, 1) * 255);
        ((TaskCompletionSource<uint?>)waiting.Target!).SetResult(
            chosen == null ? null : Part(chosen->Red) << 16 | Part(chosen->Green) << 8 | Part(chosen->Blue)
        );
        if (chosen != null)
            gdk_rgba_free(chosen);
        waiting.Free();
    }
}
