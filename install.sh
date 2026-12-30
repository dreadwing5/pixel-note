#!/bin/bash
set -euo pipefail

id=dev.dreadwing5.PixelNote
here=$(cd "$(dirname "$0")" && pwd)
share=${XDG_DATA_HOME:-$HOME/.local/share}
program=$HOME/.local/lib/pixel-note
command=$HOME/.local/bin/pixel-note
entry=$share/applications/$id.desktop
icon=$share/icons/hicolor/scalable/apps/$id.svg

refresh() {
    update-desktop-database -q "$share/applications" || true
    gtk4-update-icon-cache -qtf "$share/icons/hicolor" 2>/dev/null || true
}

if [ "${1:-}" = --remove ]; then
    rm -rf "$program"
    rm -f "$command" "$entry" "$icon"
    refresh
    echo "Pixel Note is removed. Your notes and ~/.config/pixel-note are left as they are."
    exit
fi

# NOTE: built beside the old one and swapped in, so a failed build leaves a working program.
rm -rf "$program.new"
dotnet publish "$here/src/PixelNote" -c Release -o "$program.new" --nologo -v quiet
rm -f "$program.new"/*.dbg
rm -rf "$program"
mv "$program.new" "$program"

mkdir -p "$(dirname "$command")" "$(dirname "$entry")" "$(dirname "$icon")"
ln -sf "$program/pixel-note" "$command"
# NOTE: the full path, because the desktop does not always look in ~/.local/bin. No quotes: xdg-open cannot read them.
sed "s|^Exec=pixel-note|Exec=$command|" "$here/install/$id.desktop" > "$entry"
cp "$here/install/$id.svg" "$icon"
refresh
echo "Pixel Note is installed: $(du -sh "$program" | cut -f1). Start it from the app menu, or with: pixel-note"
