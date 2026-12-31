using System.Text.Json.Serialization;

namespace PixelNote.Notes;

/// <summary>What is printed on a page.</summary>
public enum PaperKind
{
    Blank,
    Lines,
    Grid,
    Dots,
    Cornell,
    Music,

    /// <summary>A leaf out of a real notebook: fibres, uneven edges, holes, blue lines and a red margin.</summary>
    Real,
}

/// <summary>The paper of a page. Sizes are in points, 72 to an inch.</summary>
public sealed record Paper
{
    public const uint White = 0xfffefa;
    public const double Millimetre = 72 / 25.4;

    /// <summary>How much of the width of a Cornell page the questions take.</summary>
    public const double CueShare = 0.28;

    public const string Infinite = "Infinite";

    public static readonly (string Name, double Width, double Height)[] Sizes =
    [
        ("A4", 210 * Millimetre, 297 * Millimetre),
        ("A5", 148 * Millimetre, 210 * Millimetre),
        ("B5", 176 * Millimetre, 250 * Millimetre),
        ("Letter", 612, 792),
        ("Square", 595, 595),
        ("Screen", 960, 540),
    ];
    public static readonly (uint Colour, string Name)[] Colours =
    [
        (White, "White"),
        (0xfaf1dc, "Cream"),
        (0xfff3b0, "Yellow"),
        (0xe6f3e6, "Mint"),
        (0xe4eefb, "Blue"),
        (0xfbe6ec, "Pink"),
        (0x2b2b31, "Charcoal"),
        (0x1b2436, "Night"),
    ];

    /// <summary>The distance between lines: narrow, medium and wide.</summary>
    public static readonly double[] Spacings = [18, 23, 30];

    public PaperKind Kind { get; init; } = PaperKind.Lines;
    public uint Colour { get; init; } = White;
    public double Width { get; init; } = Sizes[0].Width;
    public double Height { get; init; } = Sizes[0].Height;
    public double Spacing { get; init; } = Spacings[1];

    /// <summary>Whether the page is infinite: it grows to the right and downwards as it fills. Its size is then that of what is on it.</summary>
    public bool Endless { get; init; }

    /// <summary>The width that things are measured by. An infinite page has none of its own, so it takes that of A4.</summary>
    [JsonIgnore]
    public double UsualWidth => Endless ? Sizes[0].Width : Width;

    /// <summary>The first line is lower than the others are apart, so that there is room for a title.</summary>
    const double Head = 62,
        RealHead = 78;

    /// <summary>Where the first line to write on is, or null when the paper has none.</summary>
    [JsonIgnore]
    public double? FirstRule =>
        Kind switch
        {
            PaperKind.Lines => Head,
            PaperKind.Cornell => Head + Spacing,
            PaperKind.Real => RealHead,
            _ => null,
        };

    [JsonIgnore]
    public bool IsDark => Tone.Light(Colour) < 0.35;

    /// <summary>The name of the size, whichever way up it lies, or null.</summary>
    [JsonIgnore]
    public string? SizeName =>
        Endless ? Infinite : Sizes.FirstOrDefault(s => Near(s.Width, Width) && Near(s.Height, Height) || Near(s.Width, Height) && Near(s.Height, Width)).Name;

    static bool Near(double a, double b) => Math.Abs(a - b) < 0.5;

    /// <summary>The same paper in the size of another one.</summary>
    public Paper Sized(Paper like) => this with { Width = like.Width, Height = like.Height, Endless = like.Endless };
}

/// <summary>Reckoning with colours, written as 0xRRGGBB.</summary>
public static class Tone
{
    const double LeastContrast = 2.6,
        LeastOnDark = 5,
        OfBlackOnDark = 11,
        Greyest = 24;

    static double Part(uint colour, int shift)
    {
        var part = (colour >> shift & 255) / 255.0;
        return part <= 0.04045 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4);
    }

    /// <summary>How bright a colour looks, from 0 to 1.</summary>
    public static double Light(uint colour) => Math.Sqrt(0.2126 * Part(colour, 16) + 0.7152 * Part(colour, 8) + 0.0722 * Part(colour, 0));

    public static double Contrast(uint a, uint b)
    {
        var (one, other) = (Math.Pow(Light(a), 2) + 0.05, Math.Pow(Light(b), 2) + 0.05);
        return Math.Max(one, other) / Math.Min(one, other);
    }

    public static uint Mix(uint from, uint to, double share)
    {
        uint Blend(int shift) => (uint)Math.Round((from >> shift & 255) * (1 - share) + (to >> shift & 255) * share) << shift;
        return Blend(16) | Blend(8) | Blend(0);
    }

    /// <summary>The colour as it is shown on a paper. Ink that could not be seen there is made lighter or darker until it can, so a page may change its colour without losing what is written on it.</summary>
    public static uint Seen(uint ink, uint paper)
    {
        var isDark = Light(paper) < 0.5;
        var towards = isDark ? 0xffffffu : 0x000000u;
        // NOTE: black is what most people write with, so on dark paper it becomes nearly white, as chalk would be, and not a dull grey.
        var (red, green, blue) = ((int)(ink >> 16 & 255), (int)(ink >> 8 & 255), (int)(ink & 255));
        var isBlack = Math.Max(red, Math.Max(green, blue)) - Math.Min(red, Math.Min(green, blue)) < Greyest && Light(ink) < 0.5;
        var least =
            !isDark ? LeastContrast
            : isBlack ? OfBlackOnDark
            : LeastOnDark;
        for (var share = 0.0; share < 1; share += 0.1)
            if (Mix(ink, towards, share) is var shown && Contrast(shown, paper) >= least)
                return shown;
        return towards;
    }
}
