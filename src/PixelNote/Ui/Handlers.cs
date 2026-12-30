using System.Runtime.CompilerServices;

namespace PixelNote.Ui;

/// <summary>
/// Lets go of the handlers of widgets on the window's own thread. GirCore does it on the thread of the garbage collector, and when GTK
/// takes the same widget apart at that moment, GLib ends the app.
/// </summary>
static class Handlers
{
    static readonly ConditionalWeakTable<GObject.Object, Held> All = [];

    /// <summary>Call this after the last handler was added, on everything that may go away while the app runs.</summary>
    public static T Kept<T>(this T from)
        where T : GObject.Object
    {
        All.GetValue(from, _ => new()).Hold(Closures(from.Handle).Values);
        return from;
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "closures")]
    static extern ref Dictionary<Delegate, GObject.Closure> Closures(GObject.Internal.ObjectHandle of);

    /// <summary>Goes away together with the widget it was made for.</summary>
    sealed class Held
    {
        readonly HashSet<GObject.Closure> closures = [];

        public void Hold(IEnumerable<GObject.Closure> all)
        {
            foreach (var closure in all)
            {
                var isHeld = false;
                if (closures.Add(closure))
                    // NOTE: with this the collector cannot free it by itself, whichever of the two it takes first.
                    closure.Handle.DangerousAddRef(ref isHeld);
            }
        }

        ~Held()
        {
            var all = closures;
            GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_HIGH, () =>
            {
                foreach (var closure in all)
                {
                    closure.Handle.Dispose();
                    closure.Handle.DangerousRelease();
                }
                return false;
            });
        }
    }
}
