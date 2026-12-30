using System.Runtime.InteropServices;
using PixelNote.Notes;

namespace PixelNote.Ui;

/// <summary>Reads from GTK's raw events what its gestures do not tell: how hard a pen presses, which end of it is down, and where it was between two frames.</summary>
sealed partial class Pen
{
    const int Axes = 12,
        AxisX = 1,
        AxisY = 2,
        AxisPressure = 5;

    /// <summary>GdkTimeCoord.</summary>
    [StructLayout(LayoutKind.Sequential)]
    unsafe struct Moment
    {
        public uint Time;
        public uint Flags;
        public fixed double Axis[Axes];
    }

    [LibraryImport("libgtk-4.so.1")]
    private static unsafe partial Moment* gdk_event_get_history(nint of, out uint count);

    [LibraryImport("libgtk-4.so.1")]
    private static partial void gtk_native_get_surface_transform(nint native, out double x, out double y);

    [LibraryImport("libglib-2.0.so.0")]
    private static unsafe partial void g_free(void* memory);

    readonly Gtk.Widget widget;

    /// <summary>Whether the last event came from a pen on a tablet.</summary>
    public bool IsPen { get; private set; }

    /// <summary>Whether the pen is turned round or one of its buttons is held, which both mean erasing.</summary>
    public bool IsErasing { get; private set; }
    public bool IsTouch { get; private set; }

    /// <summary>From 0 to 1. A mouse always presses the same.</summary>
    public float Press { get; private set; } = Stroke.UsualPress;
    public uint Time { get; private set; }

    /// <summary>Where the pen was since the last event, the oldest first, in the widget. Without the place it is at now.</summary>
    public List<(double X, double Y, float Press, uint Time)> Between { get; } = [];

    public Pen(Gtk.Widget widget)
    {
        this.widget = widget;
        var raw = Gtk.EventControllerLegacy.New();
        raw.PropagationPhase = Gtk.PropagationPhase.Capture;
        raw.OnEvent += (from, _) =>
        {
            // NOTE: asked for here, because GirCore cannot unpack the event that comes with the signal.
            if (from.GetCurrentEvent() is { } e)
                Read(e);
            return false;
        };
        widget.AddController(raw);
    }

    void Read(Gdk.Event e)
    {
        const Gdk.ModifierType PenButtons = Gdk.ModifierType.Button2Mask | Gdk.ModifierType.Button3Mask;
        Between.Clear();
        var type = e.GetEventType();
        IsTouch = type is Gdk.EventType.TouchBegin or Gdk.EventType.TouchUpdate or Gdk.EventType.TouchEnd or Gdk.EventType.TouchCancel;
        if (type is not (Gdk.EventType.MotionNotify or Gdk.EventType.ButtonPress or Gdk.EventType.ButtonRelease))
            return;
        Time = e.GetTime();
        var tool = e.GetDeviceTool();
        IsPen = tool is not null;
        if (type != Gdk.EventType.ButtonRelease)
            IsErasing = IsPen && (tool!.GetToolType() == Gdk.DeviceToolType.Eraser || (e.GetModifierState() & PenButtons) != 0);
        // NOTE: when the pen is lifted it reports no pressure, which would end every stroke in a thin tail that nobody drew.
        if (type == Gdk.EventType.ButtonRelease)
            return;
        Press = IsPen && e.GetAxis(Gdk.AxisUse.Pressure, out var press) ? (float)press : Stroke.UsualPress;
        if (type == Gdk.EventType.MotionNotify)
            ReadHistory(e);
    }

    /// <summary>GTK hands over one movement for each frame. A pen moves several times in between, and without those places quick handwriting would have corners.</summary>
    unsafe void ReadHistory(Gdk.Event e)
    {
        var moments = gdk_event_get_history(e.Handle, out var count);
        if (moments == null)
            return;
        if (widget.GetNative() is Gtk.Widget native)
        {
            gtk_native_get_surface_transform(native.Handle.DangerousGetHandle(), out var offX, out var offY);
            for (var i = 0; i < count; i++)
            {
                const uint Place = 1 << AxisX | 1 << AxisY;
                if (
                    (moments[i].Flags & Place) == Place
                    && native.TranslateCoordinates(widget, moments[i].Axis[AxisX] - offX, moments[i].Axis[AxisY] - offY, out var x, out var y)
                )
                    Between.Add((x, y, IsPen && (moments[i].Flags & 1 << AxisPressure) != 0 ? (float)moments[i].Axis[AxisPressure] : Press, moments[i].Time));
            }
        }
        g_free(moments);
    }
}
