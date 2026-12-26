#!/bin/bash
# Makes the PNGs (1920 x 1200). Set CHROME to any Chrome, Edge or Chromium program.
cd "$(dirname "$0")" || exit 1
n=1
for s in power custom screen lights controls optiscaler system slide graphics quality overlay levels services desktop shortcuts windows bluetooth; do
  if [ $s = slide ]; then n=$((n+1)); continue; fi # 08 is the animation, see animate.py
  case $s in power) f=power-over-game;; custom) f=custom-power-over-desktop;; quality) f=image-quality;; levels) f=overlay-levels;; services) f=windows-services;; desktop) f=desktop-mode;; system) f=app-settings;; windows) f=windows-settings;; *) f=$s;; esac
  u="file://${PWD// /%20}/mockup.html?shot=$s"
  "${CHROME:?Set CHROME to your browser}" --headless --disable-gpu --hide-scrollbars --window-size=1280,800 --force-device-scale-factor=1.5 --screenshot="../$(printf %02d $n)-$f.png" "$u" 2>/dev/null
  "$CHROME" --headless --disable-gpu --window-size=1280,800 --dump-dom "$u" 2>/dev/null | grep -o '<title>[^<]*' | sed "s/<title>/$f: /"
  n=$((n+1))
done
