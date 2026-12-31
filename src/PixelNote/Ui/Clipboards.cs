using System.Runtime.InteropServices;

namespace PixelNote.Ui;

/// <summary>Pictures and copied files from the clipboard. GirCore does not offer the calls that read them.</summary>
static partial class Clipboards
{
    [LibraryImport("libgtk-4.so.1")]
    private static unsafe partial void gdk_clipboard_read_texture_async(
        nint clipboard,
        nint cancellable,
        delegate* unmanaged<nint, nint, nint, void> done,
        nint data
    );

    [LibraryImport("libgtk-4.so.1")]
    private static partial nint gdk_clipboard_read_texture_finish(nint clipboard, nint result, nint error);

    public static async Task<Gdk.Texture?> ReadTexture(Gdk.Clipboard clipboard)
    {
        var done = new TaskCompletionSource<nint>(TaskCreationOptions.RunContinuationsAsynchronously);
        unsafe
        {
            gdk_clipboard_read_texture_async(clipboard.Handle.DangerousGetHandle(), 0, &Done, GCHandle.ToIntPtr(GCHandle.Alloc(done)));
        }
        var texture = await done.Task;
        return texture == 0 ? null : Gdk.Texture.NewFromPointer(texture, ownsHandle: true);
    }

    /// <summary>What another program has put on the clipboard.</summary>
    public static (bool Files, bool Picture, bool Text) Look(Gdk.Clipboard clipboard)
    {
        var formats = clipboard.GetFormats().ToString();
        bool Has(params string[] names) => names.Any(n => formats.Contains(n, StringComparison.Ordinal));
        return (Has("GdkFileList", "text/uri-list"), Has("GdkTexture", "image/"), Has("gchararray", "text/plain"));
    }

    [LibraryImport("libgtk-4.so.1")]
    private static unsafe partial void gdk_clipboard_read_value_async(
        nint clipboard,
        nuint type,
        int priority,
        nint cancellable,
        delegate* unmanaged<nint, nint, nint, void> done,
        nint data
    );

    [LibraryImport("libgtk-4.so.1")]
    private static partial nint gdk_clipboard_read_value_finish(nint clipboard, nint result, nint error);

    [LibraryImport("libgtk-4.so.1")]
    private static partial nuint gdk_file_list_get_type();

    [LibraryImport("libgtk-4.so.1")]
    private static partial nint gdk_file_list_get_files(nint list);

    [LibraryImport("libgobject-2.0.so.0")]
    private static partial nint g_value_get_boxed(nint value);

    [LibraryImport("libgio-2.0.so.0")]
    private static partial nint g_file_get_path(nint file);

    [LibraryImport("libglib-2.0.so.0")]
    private static partial void g_slist_free(nint list);

    [LibraryImport("libglib-2.0.so.0")]
    private static partial void g_free(nint memory);

    /// <summary>The paths of files that were copied, as a file manager does. Files that are not on this computer are left out.</summary>
    public static async Task<IReadOnlyList<string>> ReadFiles(Gdk.Clipboard clipboard)
    {
        var done = new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        unsafe
        {
            gdk_clipboard_read_value_async(
                clipboard.Handle.DangerousGetHandle(),
                gdk_file_list_get_type(),
                0,
                0,
                &FilesDone,
                GCHandle.ToIntPtr(GCHandle.Alloc(done))
            );
        }
        return await done.Task;
    }

    [UnmanagedCallersOnly]
    static void FilesDone(nint clipboard, nint result, nint data)
    {
        var waiting = GCHandle.FromIntPtr(data);
        var paths = new List<string>();
        if (gdk_clipboard_read_value_finish(clipboard, result, 0) is not 0 and var value && g_value_get_boxed(value) is not 0 and var list)
        {
            var files = gdk_file_list_get_files(list);
            for (var at = files; at != 0; at = Marshal.ReadIntPtr(at, nint.Size))
            {
                var path = g_file_get_path(Marshal.ReadIntPtr(at));
                if (Marshal.PtrToStringUTF8(path) is { } name)
                    paths.Add(name);
                g_free(path);
            }
            g_slist_free(files);
        }
        ((TaskCompletionSource<IReadOnlyList<string>>)waiting.Target!).SetResult(paths);
        waiting.Free();
    }

    [UnmanagedCallersOnly]
    static void Done(nint clipboard, nint result, nint data)
    {
        var waiting = GCHandle.FromIntPtr(data);
        ((TaskCompletionSource<nint>)waiting.Target!).SetResult(gdk_clipboard_read_texture_finish(clipboard, result, 0));
        waiting.Free();
    }

    public static byte[] Png(Gdk.Texture texture)
    {
        using var png = texture.SaveToPngBytes();
        return png.GetRegionSpan<byte>(0, png.GetSize()).ToArray();
    }
}
