#!/bin/bash
# Runs the installed Halo's self-test on a virtual X11 screen and leaves screenshots and report.txt
# in a folder (default: linux/dist/self-test). CI does this after installing the .deb.
#   linux/build/self-test.sh [folder] [halo command]
# Needs xvfb, openbox (a window manager), picom (a compositor) and dbus.
set -euo pipefail

OUT="$(realpath -m "${1:-"$(dirname "$0")/../dist/self-test"}")"
HALO="${2:-halo}"
mkdir -p "$OUT"
rm -f "$OUT"/*.png "$OUT/report.txt"

HOME="$(mktemp -d)" XDG_RUNTIME_DIR="$(mktemp -d)"
export HOME XDG_RUNTIME_DIR XDG_SESSION_TYPE=x11 XDG_CURRENT_DESKTOP=openbox LIBGL_ALWAYS_SOFTWARE=1
unset WAYLAND_DISPLAY XDG_CONFIG_HOME XDG_DATA_HOME XDG_STATE_HOME
chmod 700 "$XDG_RUNTIME_DIR"

status=0
timeout 90 xvfb-run -a -s "-screen 0 1600x900x24" dbus-run-session -- bash -c '
    openbox & picom --backend xrender & sleep 1
    "$1" --self-test "$2"; status=$?
    kill %1 %2 2>/dev/null; exit $status
' _ "$HALO" "$OUT" > "$OUT/log.txt" 2>&1 || status=$?

cat "$OUT/report.txt" 2>/dev/null || { echo "Halo never wrote its report:"; tail -40 "$OUT/log.txt"; }
exit $status
