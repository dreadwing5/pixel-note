using System.Runtime.InteropServices;

namespace PixelNote.Ui;

/// <summary>Pictures from the clipboard. GirCore does not offer the call that reads one.</summary>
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
