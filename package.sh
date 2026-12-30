#!/bin/bash
# Builds the program into a package for Ubuntu 24.04 and later: dist/pixel-note_<version>_amd64.deb
set -euo pipefail

id=dev.dreadwing5.PixelNote
here=$(cd "$(dirname "$0")" && pwd)
version=$(sed -n 's|.*<Version>\(.*\)</Version>.*|\1|p' "$here/Directory.Build.props")
package=$here/dist/pixel-note_${version}_amd64.deb
root=$(mktemp -d)
trap 'rm -rf "$root"' EXIT

program=$root/usr/lib/pixel-note
docs=$root/usr/share/doc/pixel-note
dotnet publish "$here/src/PixelNote" -c Release -o "$program" --nologo -v quiet
rm -f "$program"/*.dbg

install -Dm644 "$here/install/$id.desktop" "$root/usr/share/applications/$id.desktop"
install -Dm644 "$here/install/$id.svg" "$root/usr/share/icons/hicolor/scalable/apps/$id.svg"
install -Dm644 "$here/install/copyright" "$docs/copyright"
install -Dm644 "$here/LICENSE" "$docs/licences/pixel-note.txt"
install -Dm644 -t "$docs/licences" "$here"/install/licences/*.txt
mkdir -p "$root/usr/bin" "$root/DEBIAN" "$here/dist"
ln -s ../lib/pixel-note/pixel-note "$root/usr/bin/pixel-note"

chmod -R u=rwX,go=rX "$root"
find "$root/usr" -type f ! -name pixel-note -exec chmod 644 {} +
cat > "$root/DEBIAN/control" <<CONTROL
Package: pixel-note
Version: $version
Architecture: amd64
Maintainer: dreadwing5 <dreadwing5@users.noreply.github.com>
Installed-Size: $(du -sk "$root/usr" | cut -f1)
Depends: libc6 (>= 2.38), libstdc++6, libgcc-s1, libgtk-4-1 (>= 4.14), libadwaita-1-0 (>= 1.5), libfontconfig1
Section: text
Priority: optional
Homepage: https://github.com/dreadwing5/pixel-note
Description: notebooks to write, draw and type in
 Handwriting with pen pressure, shapes, text, tables and pictures on paper of
 your choice. Notes are plain files in a folder. Exports PDF and pictures.
CONTROL
dpkg-deb --build --root-owner-group -Zxz "$root" "$package" > /dev/null
echo "$package: $(du -h "$package" | cut -f1)"
