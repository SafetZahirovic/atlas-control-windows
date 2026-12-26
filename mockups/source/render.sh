#!/bin/bash
# Makes the PNGs (1920 x 1200). Set CHROME to any Chrome, Edge or Chromium program.
cd "$(dirname "$0")" || exit 1
n=1
for s in power custom screen lights controls optiscaler system; do
  case $s in power) f=power-over-game;; custom) f=custom-power-over-desktop;; *) f=$s;; esac
  u="file://${PWD// /%20}/mockup.html?shot=$s"
  "${CHROME:?Set CHROME to your browser}" --headless --disable-gpu --hide-scrollbars --window-size=1280,800 --force-device-scale-factor=1.5 --screenshot="../0$n-$f.png" "$u" 2>/dev/null
  "$CHROME" --headless --disable-gpu --window-size=1280,800 --dump-dom "$u" 2>/dev/null | grep -o '<title>[^<]*' | sed "s/<title>/$f: /"
  n=$((n+1))
done
