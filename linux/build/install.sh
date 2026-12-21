#!/bin/bash
# Installs Halo for your user only (no administrator rights), from the folder this script is in.
#   ./install.sh              install or update
#   ./install.sh --remove     remove it (your rings in ~/.config/halo are kept)
set -euo pipefail

DATA="${XDG_DATA_HOME:-$HOME/.local/share}"
APP="$DATA/halo"
BIN="$HOME/.local/bin"
LAUNCHER="$DATA/applications/io.github.srinidhibhat45.Halo.desktop"
ICON="$DATA/icons/hicolor/256x256/apps/halo.png"

[ -x "$APP/halo" ] && "$APP/halo" --quit >/dev/null 2>&1 || true

if [ "${1:-}" = "--remove" ]; then
    rm -rf "$APP"
    rm -f "$BIN/halo" "$LAUNCHER" "$ICON" "${XDG_CONFIG_HOME:-$HOME/.config}/autostart/halo.desktop"
    echo "Halo is removed. Your rings are still in ~/.config/halo."
    exit 0
fi

cd "$(dirname "$0")"
missing="$(LD_LIBRARY_PATH=app ldd app/libSkiaSharp.so app/libHarfBuzzSharp.so 2>/dev/null | awk '/not found/ {print $1}' | sort -u | tr '\n' ' ')"
for lib in libX11.so.6 libXext.so.6 libXrandr.so.2 libXtst.so.6 libXi.so.6 libXcursor.so.1 libICE.so.6 libSM.so.6; do
    ldconfig -p 2>/dev/null | grep -q "$lib" || missing="$missing$lib "
done
[ -z "$missing" ] || echo "Note: install these libraries with your package manager if Halo doesn't start: $missing" >&2

rm -rf "$APP"
mkdir -p "$APP" "$BIN" "$(dirname "$LAUNCHER")" "$(dirname "$ICON")"
cp -r app/. "$APP/"
ln -sf "$APP/halo" "$BIN/halo"
sed "s|^Exec=halo|Exec=\"$APP/halo\"|" halo.desktop > "$LAUNCHER"
cp halo.png "$ICON"
command -v update-desktop-database >/dev/null && update-desktop-database "$DATA/applications" >/dev/null 2>&1 || true
echo "Halo is installed. Open it from your apps, or run: $BIN/halo"
