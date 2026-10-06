#!/bin/bash
# Pass C fidelity sheets (C6): builds compare/*.html (make_compare.py) and renders each to
# Docs/Playtest/Screenshots/ui_compare/<screen>.jpg with headless Chrome (window 16 x 95 px larger than the viewport,
# cropped back by crop_renders.py, as in render.sh).
cd "$(dirname "$0")"
CHROME="/c/Program Files/Google/Chrome/Application/chrome.exe"
BLENDER="/c/Program Files/Blender Foundation/Blender 5.2/blender.exe"
PY="/c/Program Files/Blender Foundation/Blender 5.2/5.2/python/bin/python.exe"
"$PY" make_compare.py
PROFILE="$(mktemp -d)"
DIR="$(pwd -W 2>/dev/null || pwd)"
TMP="$DIR/compare/_renders"
OUT="$DIR/../Screenshots/ui_compare"
mkdir -p "$TMP" "$OUT"
W=1800; H=1440
for page in compare/*.html; do
  key=$(basename "$page" .html)
  timeout 60 "$CHROME" --headless=new --disable-gpu --hide-scrollbars --allow-file-access-from-files --user-data-dir="$PROFILE" \
    --force-device-scale-factor=1 --window-size="$((W + 16)),$((H + 95))" --virtual-time-budget=6000 \
    --screenshot="$TMP/${key}_${W}x${H}.png" "file:///$DIR/$page" < /dev/null > /dev/null 2>&1
done
rm -rf "$PROFILE"
"$BLENDER" -b --factory-startup -P "$DIR/crop_renders.py" -- "$TMP" 2>&1 | grep cropped
for f in "$TMP"/*_${W}x${H}.jpg; do
  key=$(basename "$f" "_${W}x${H}.jpg")
  mv "$f" "$OUT/$key.jpg"
done
rm -rf "$TMP"   # Blender's .tmp files and Chrome's scoped_dir folders are left behind here
ls "$OUT"
