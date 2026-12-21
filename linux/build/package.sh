#!/bin/bash
# Builds Halo for Linux and packages it into linux/dist/:
#   Halo-linux-amd64.deb        for Ubuntu, Debian, Mint, Pop!_OS…; the name has no version, so
#                               releases/latest/download/Halo-linux-amd64.deb always works
#   Halo-linux-x64.tar.gz       for other distributions: unpack it and run ./install.sh
#   SHA256SUMS-linux.txt
#
#   linux/build/package.sh                 uses the version in ../VERSION
#   ARCH=arm64 linux/build/package.sh      for 64-bit ARM
#
# Needs the .NET 10 SDK and dpkg-deb. Both packages carry their own .NET, so users don't need it.
set -euo pipefail

cd "$(dirname "$0")/.."
ROOT="$(pwd)"
VERSION="${VERSION:-$(tr -d '[:space:]' < ../VERSION)}"
ARCH="${ARCH:-x64}"
case "$ARCH" in
    x64) DEB_ARCH=amd64 ;;
    arm64) DEB_ARCH=arm64 ;;
    *) echo "✗ ARCH must be x64 or arm64." >&2; exit 1 ;;
esac
APP_ID="io.github.srinidhibhat45.Halo"
DIST="$ROOT/dist"
WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT

echo "▸ Building Halo $VERSION ($ARCH)…"
dotnet publish src/Halo.Linux -c Release -r "linux-$ARCH" --self-contained true \
    -p:Version="$VERSION" -p:DebugType=none -p:PublishReadyToRun=true -o "$WORK/app" --nologo -v quiet
chmod 755 "$WORK/app/halo"
find "$WORK/app" -type f ! -name halo -exec chmod 644 {} +

mkdir -p "$DIST"

echo "▸ .deb…"
DEB="$WORK/deb"
install -d "$DEB/DEBIAN" "$DEB/usr/lib" "$DEB/usr/bin" "$DEB/usr/share/doc/halo"
cp -r "$WORK/app" "$DEB/usr/lib/halo"
ln -s ../lib/halo/halo "$DEB/usr/bin/halo"
install -Dm644 build/halo.desktop "$DEB/usr/share/applications/$APP_ID.desktop"
install -Dm644 src/Halo.Linux/Assets/HaloLogo.png "$DEB/usr/share/icons/hicolor/256x256/apps/halo.png"
{
    echo "Halo is free software under the GNU General Public License v3.0."
    echo "Source: https://github.com/srinidhibhat45/Halo"
    echo "On Debian systems the licence is in /usr/share/common-licenses/GPL-3."
    echo
    cat THIRD-PARTY-NOTICES.md
} > "$DEB/usr/share/doc/halo/copyright"
cat > "$DEB/DEBIAN/control" <<CONTROL
Package: halo
Version: $VERSION
Architecture: $DEB_ARCH
Maintainer: Srinidhi Bhat <60350682+srinidhibhat45@users.noreply.github.com>
Installed-Size: $(du -sk "$DEB/usr" | cut -f1)
Depends: libc6, libgcc-s1, libstdc++6, libicu78 | libicu76 | libicu74 | libicu72 | libicu70 | libicu67, libssl3t64 | libssl3 | libssl1.1, libfontconfig1, fontconfig, libx11-6, libxext6, libxrandr2, libxi6, libxcursor1, libxtst6, libice6, libsm6
Recommends: xdg-utils, xdg-desktop-portal, libglib2.0-bin, xwayland, pulseaudio-utils | wireplumber, librsvg2-2
Section: utils
Priority: optional
Homepage: https://github.com/srinidhibhat45/Halo
Description: ring of actions around your pointer
 Press a shortcut, or a mouse button mapped to it, and Halo opens a ring of
 actions around the pointer: open an app, take a screenshot, pause the music,
 move a window, paste a snippet, ask an AI about the text you selected.
 .
 Each app can have its own ring, and rings can hold folders of more actions.
 Halo needs no account and sends nothing anywhere.
CONTROL
dpkg-deb --root-owner-group -Zxz --build "$DEB" "$DIST/Halo-linux-$DEB_ARCH.deb" >/dev/null

echo "▸ .tar.gz…"
install -d "$WORK/tar/halo"
cp -r "$WORK/app" "$WORK/tar/halo/app"
install -m755 build/install.sh "$WORK/tar/halo/install.sh"
install -m644 src/Halo.Linux/Assets/HaloLogo.png "$WORK/tar/halo/halo.png"
install -m644 build/halo.desktop THIRD-PARTY-NOTICES.md ../LICENSE "$WORK/tar/halo/"
tar -C "$WORK/tar" --owner=0 --group=0 -czf "$DIST/Halo-linux-$ARCH.tar.gz" halo

(cd "$DIST" && sha256sum Halo-linux-*.deb Halo-linux-*.tar.gz > SHA256SUMS-linux.txt)
echo "✓ Packages in $DIST:"
ls -lh "$DIST" | awk 'NR>1 {print "   " $9 "  " $5}'
