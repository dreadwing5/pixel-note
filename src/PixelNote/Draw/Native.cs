using System.Runtime.InteropServices;

namespace PixelNote.Draw;

/// <summary>Calls of Cairo and GDK that GirCore does not offer.</summary>
static partial class Native
{
    const string Cairo = "libcairo.so.2",
        Gdk = "libgtk-4.so.1";

    [LibraryImport(Cairo, StringMarshalling = StringMarshalling.Utf8)]
    public static partial nint cairo_pdf_surface_create(string file, double width, double height);

    [LibraryImport(Cairo)]
    public static partial void cairo_pdf_surface_set_size(nint surface, double width, double height);

    [LibraryImport(Gdk)]
    public static partial void gdk_texture_download(nint texture, Span<byte> data, nuint stride);

    [LibraryImport("libfontconfig.so.1", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int FcConfigAppFontAddFile(nint config, string file);
}
