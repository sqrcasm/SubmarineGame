#!/bin/bash
# Renders every mockup page to renders/<page>_<W>x<H>.jpg with headless Chrome (a throwaway profile; the local
# OFL fonts load because file access from files is allowed). Usage: render.sh [WxH ...]
# PAGES="s4_helm s7_assist" limits the pages. Default sizes are the Pass C fidelity set: 1280x720, 1920x1080, 2560x1440 and 21:9 2560x1080.
# Headless Chrome's viewport is 16 x 95 px smaller than its window, so the window is opened that much larger and
# crop_renders.py (Blender's Python) crops each capture back to the viewport.
cd "$(dirname "$0")"
CHROME="/c/Program Files/Google/Chrome/Application/chrome.exe"
BLENDER="/c/Program Files/Blender Foundation/Blender 5.2/blender.exe"
PROFILE="$(mktemp -d)"
SIZES="${*:-1280x720 1920x1080 2560x1440 2560x1080}"
DIR="$(pwd -W 2>/dev/null || pwd)"
mkdir -p renders
for page in ${PAGES:-kit s1_onfoot s2_terminal s3_receipt s4_helm s5_pause s6_settings s7_assist}; do
  for size in $SIZES; do
    w=${size%x*}; h=${size#*x}
    [ "$page" = kit ] && [ "$size" != 1920x1080 ] && continue
    timeout 60 "$CHROME" --headless=new --disable-gpu --hide-scrollbars --allow-file-access-from-files --user-data-dir="$PROFILE" \
      --force-device-scale-factor=1 --window-size="$((w + 16)),$((h + 95))" --virtual-time-budget=4000 \
      --screenshot="$DIR/renders/${page}_${w}x${h}.png" "file:///$DIR/$page.html" < /dev/null > /dev/null 2>&1
  done
done
rm -rf "$PROFILE"
"$BLENDER" -b --factory-startup -P "$DIR/crop_renders.py" -- "$DIR/renders" 2>&1 | grep cropped
