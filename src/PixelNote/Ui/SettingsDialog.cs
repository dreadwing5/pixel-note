using PixelNote.Data;

namespace PixelNote.Ui;

/// <summary>The few choices there are. Every change counts at once.</summary>
static class SettingsDialog
{
    const int Wide = 480,
        Room = 24;

    public static void Show(Gtk.Window over, Action<string> useFolder)
    {
        var all = Parts.Down(6, Parts.Words("Theme", "section"));
        (all.MarginStart, all.MarginEnd, all.MarginTop, all.MarginBottom) = (Room, Room, 8, Room);
        Gtk.CheckButton? first = null;
        foreach (var (scheme, name) in new[] { (Theme.Dusk, "Dusk"), (Theme.LoFi, "Lo-fi") })
        {
            var button = Gtk.CheckButton.NewWithLabel(name);
            button.SetGroup(first);
            first ??= button;
            button.Active = Theme.Now == scheme;
            button.OnToggled += (_, _) =>
            {
                if (button.Active && Theme.Now != scheme)
                    Theme.Switch();
            };
            all.Append(button.Kept());
        }

        var tools = Parts.Words("Toolbar", "section");
        tools.MarginTop = 14;
        var hide = Gtk.CheckButton.NewWithLabel("Hide the tool options automatically");
        hide.Active = Store.Settings.HideTools;
        hide.OnToggled += (_, _) =>
        {
            Store.Settings.HideTools = hide.Active;
            Store.SaveSettings();
        };
        all.Append(tools);
        all.Append(hide.Kept());
        all.Append(Parts.Wrapped("The colours and sizes under the toolbar. Click the tool again to bring them back.", "quiet", "small"));

        var cursor = Parts.Words("Pen cursor", "section");
        cursor.MarginTop = 14;
        all.Append(cursor);
        Gtk.CheckButton? cross = null;
        foreach (var (kind, name) in new[] { (PenCursor.Cross, "Crosshair"), (PenCursor.Arrow, "Arrow") })
        {
            var button = Gtk.CheckButton.NewWithLabel(name);
            button.SetGroup(cross);
            cross ??= button;
            button.Active = Store.Settings.PenCursor == kind;
            button.OnToggled += (_, _) =>
            {
                if (!button.Active)
                    return;
                Store.Settings.PenCursor = kind;
                Store.SaveSettings();
            };
            all.Append(button.Kept());
        }

        var where = Parts.Words("Notes folder", "section");
        where.MarginTop = 14;
        var path = Parts.Words(Store.Settings.Root);
        (path.Hexpand, path.Ellipsize, path.TooltipText) = (true, Pango.EllipsizeMode.Start, Store.Settings.Root);
        var change = Gtk.Button.NewWithLabel("Change");
        change.OnClicked += (_, _) =>
            Parts.Go(
                async () =>
                {
                    if (await Dialogs.PickFolder(over, "Where your notes are", Store.Settings.Root) is not { } folder || folder == Store.Settings.Root)
                        return;
                    useFolder(folder);
                    path.SetText(Store.Settings.Root);
                    path.TooltipText = Store.Settings.Root;
                },
                _ => { }
            );
        all.Append(where);
        all.Append(Parts.Across(12, path, change.Kept()));
        all.Append(Parts.Wrapped("Your notes are ordinary files on this computer. Notebooks that are in the old folder stay there.", "quiet", "small"));
        Dialogs.Sheet("Settings", all, Wide).Present(over);
    }
}
