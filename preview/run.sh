#!/bin/bash
# OpenGD77 Companion preview. Copyright (C) 2026 KD7YCX. Under the OpenGD77
# licence: see license.txt. No commercial use.
#
# Builds the preview and saves a picture of every page of the window, on a
# Linux machine with no Windows: docs/development.md, 7.6.
#
#     ./run.sh [folder for the pictures] [scale]
#
#     ./run.sh                    pictures in ./shots, as on an ordinary screen
#     ./run.sh ./shots-150 1.5    as on a screen set to 150% text size
#
# Needs: dotnet (to build), docker (the mono:6.12 image runs the window), Xvfb
# (a screen that is not there), and the first time python3 with fontTools and
# the network (fonts.py fetches the open fonts that stand in for Segoe UI).
set -e
here="$(cd "$(dirname "$0")" && pwd)"
out="${1:-$here/shots}"
scale="${2:-1}"
display="${PREVIEW_DISPLAY:-:99}"

mkdir -p "$out"
out="$(cd "$out" && pwd)"
chmod 777 "$out"                       # the container writes as another user
rm -f "$out"/*.png

[ -f "$here/fonts/SegoeUI.ttf" ] || python3 "$here/fonts.py"

(cd "$here" && dotnet build -c Release -nologo -v q)

started=""
if ! [ -e "/tmp/.X11-unix/X${display#:}" ]; then
    Xvfb "$display" -screen 0 1400x900x24 -ac -nolisten tcp >/dev/null 2>&1 &
    started=$!
    sleep 1
fi
docker run --rm -e DISPLAY="$display" \
    -v /tmp/.X11-unix:/tmp/.X11-unix \
    -v "$here/fonts":/usr/share/fonts/truetype/segoe:ro \
    -v "$here/fonts.conf":/etc/fonts/local.conf:ro \
    -v "$here/bin/Release/net48":/app:ro \
    -v "$out":/shots \
    mono:6.12 mono /app/OpenGD77-Companion-Preview.exe --scale "$scale" ${PREVIEW_ONLY:+--only "$PREVIEW_ONLY"} /shots 2>&1 \
    | grep -v -e "Gtk not found" -e "X locale modifiers" || true

[ -z "$started" ] || kill "$started"
echo "Pictures: $out"
