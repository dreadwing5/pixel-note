namespace PixelNote.Ui.Pixel;

/// <summary>A picture that is drawn anew ten times a second, for as long as it can be seen.</summary>
sealed class Motion
{
    const uint TickMs = 1000 / CatMind.TicksPerSecond;

    readonly Func<Surface> next;
    readonly int scale;
    bool seen;

    public Gtk.Picture Widget { get; } = Gtk.Picture.New();

    public Motion(int scale, Func<Surface> next)
    {
        (this.scale, this.next) = (scale, next);
        Widget.CanShrink = true;
        Widget.OnMap += (_, _) =>
        {
            seen = true;
            Step();
            Parts.Every(TickMs, Step);
        };
        Widget.OnUnmap += (_, _) => seen = false;
    }

    bool Step()
    {
        if (!seen)
            return false;
        var old = Widget.GetPaintable() as IDisposable;
        Widget.SetPaintable(next().Texture(scale));
        old?.Dispose();
        return true;
    }
}
