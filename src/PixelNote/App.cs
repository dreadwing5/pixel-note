using PixelNote.Data;
using PixelNote.Notes;
using PixelNote.Ui;

namespace PixelNote;

/// <summary>Starts the app. A second start only brings the window of the first one to the front, so that two programs never write the same notes.</summary>
public static class App
{
    public const string Name = "Pixel Note",
        Id = "dev.dreadwing5.PixelNote";

    static Window? window;

    public static int Main(string[] arguments)
    {
        Adw.Module.Initialize();
        Theme.AddFonts();
        // NOTE: a mistake in the app must not cost anyone their notes, so it goes on, saves and says so instead of closing.
        GLib.UnhandledException.SetHandler(e =>
        {
            Console.Error.WriteLine(e);
            if (window is null)
                Environment.Exit(1);
            window.Stumble();
        });
        var app = Adw.Application.New(Id, Gio.ApplicationFlags.DefaultFlags);
        app.OnStartup += (_, _) =>
        {
            Theme.Start();
            Gtk.Window.SetDefaultIconName(Id);
        };
        app.OnActivate += (_, _) =>
        {
            if (window is null)
            {
                Library.Open(Store.Settings.Root);
                window = new(app);
            }
            window.Present();
        };
        return app.RunWithSynchronizationContext([Name, .. arguments]);
    }
}
