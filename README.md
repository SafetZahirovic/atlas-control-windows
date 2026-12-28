<img src="images/splash.png" alt="Atlas Control: power, lights, buttons and downloads for the Acer Predator Atlas 8">

# Atlas Control for Windows

A small panel for the **Acer Predator Atlas 8 (PA08-I51)** in Windows 11: power, fans, screen, graphics, lights, buttons and Windows' own settings. Press the Predator button, and it slides in from the right, over your game or the desktop.

**[Download the latest version](https://github.com/SafetZahirovic/atlas-control-windows/releases/latest)** · [Changelog](CHANGELOG.md) · [Report a problem](docs/help.md#report-a-problem)

<img src="images/docs/power.jpg" width="250" align="top" alt="Power tab"> <img src="images/docs/graphics.jpg" width="250" align="top" alt="Graphics tab"> <img src="images/docs/lights.jpg" width="250" align="top" alt="Lights tab">

Windows stays as it is. This isn't a launcher, and it uses about 120 MB of memory. It can replace PredatorSense: you can turn that off in the panel, and on again.

> [!NOTE]
> **This is a beta.** Until version 1.0, things can still change or break. So far it has only been tried on one Atlas 8.

## Contents

- [Install](#install)
- [First steps](#first-steps)
- [Features](#features)
  - [Power](#power)
  - [Screen](#screen)
  - [Graphics](#graphics)
  - [Performance overlay](#performance-overlay)
  - [Lights](#lights)
  - [Controls](#controls)
  - [Windows](#windows)
- [Good to know](#good-to-know)
- [Help and feedback](#help-and-feedback)
- [Development](#development)
- [Use of AI](#use-of-ai)
- [Thanks](#thanks)

## Install

1. Download the zip from the [latest release](https://github.com/SafetZahirovic/atlas-control-windows/releases/latest), and unpack all of it into a folder where it can stay.
2. Start `AtlasControl.exe`. The app isn't signed, so Windows may warn about it.
3. Press the Predator button.

How to [update](docs/help.md#update) or [remove](docs/help.md#remove-the-app) it.

## First steps

1. Close other handheld tools, like Winhanced or Handheld Companion. Only one program should control power, fans and lights.
2. If PredatorSense opens too, turn on **Controls → PredatorSense → Use Atlas Control without it**.
3. Choose a power mode. Under **Fans**, choose **Turn on** to set the fans too.
4. Press **Y** for the app settings, and turn on **Start with Windows**.

## Features

Choose which tabs to show under **Y → Tabs**. The [Discord and Steam tabs](docs/optional-apps.md) start hidden. Sign in to Discord once, then browse servers, join voice channels and read or write messages inside Atlas. Browse Steam’s local cache grouped into downloading, installed and to-download sections; filter by install status, sort by play history or release date, watch live download progress, install missing titles through the signed-in Steam client without touching Steam’s window, and uninstall installed games. Games launch from Steam.

### Power

<img src="images/docs/custom-power.jpg" width="250" align="top" alt="Custom power"> <img src="images/docs/fan-curve.jpg" width="250" align="top" alt="Your own fan curve"> <img src="images/docs/fan-choices.jpg" width="250" align="top" alt="Choices for the fans">

- Power modes from 12 W to 40 W, and a custom one with your own limits
- Fans: automatic, quiet, balance, or your own curve
- CPU boost on or off
- Battery charge limit
- **Download mode:** while a game downloads (Steam, Epic, EA and other launchers), keep the Atlas awake at 8 W and darken the screen instead of sleeping, with a short progress splash first; close Atlas and the Steam download keeps going

<img src="images/docs/download-mode.jpg" width="640" alt="Download Mode splash with game progress and system status">

**[Read more about Power](docs/power.md)**

### Screen

<img src="images/docs/screen.jpg" width="250" align="top" alt="Brightness, resolution and refresh rate"> <img src="images/docs/picture.jpg" width="250" align="top" alt="Picture presets, night light and docked">

- Brightness, resolution, refresh rate and VRR
- Picture presets and night light
- Another power mode while docked

**[Read more about Screen](docs/screen.md)**

### Graphics

<img src="images/docs/graphics.jpg" width="250" align="top" alt="FPS limit and Intel graphics"> <img src="images/docs/image-quality.jpg" width="250" align="top" alt="Image quality, OptiScaler and driver">

- An FPS limit for all games
- Intel's low latency, frame generation, sharpness and more, for all games or for one
- OptiScaler for games with DLSS, FSR or XeSS
- New graphics drivers from Intel

**[Read more about Graphics](docs/graphics.md)**

### Performance overlay

<img src="images/docs/overlay.jpg" width="250" align="top" alt="Overlay tab"> <img src="images/docs/overlay-4.jpg" width="250" align="top" alt="Level 4 of the overlay">

- Four levels, like on SteamOS
- FPS, frame times, load, watts, heat, fans, battery and more
- M1 + LB goes to the next level

**[Read more about the overlay](docs/overlay.md)**

### Lights

<img src="images/docs/lights.jpg" width="250" align="top" alt="Light effects"> <img src="images/docs/light-colours.jpg" width="250" align="top" alt="Colours and brightness">

- Ten effects, own colours and brightness for the joystick rings and the logo on the back
- **Ambilight:** the rings follow the colours on the screen

**[Read more about Lights](docs/lights.md)**

### Controls

<img src="images/docs/controls.jpg" width="250" align="top" alt="Controls tab"> <img src="images/docs/m1-m2.jpg" width="250" align="top" alt="Shortcuts for M1 and M2"> <img src="images/docs/sticks.jpg" width="250" align="top" alt="Sticks and triggers">

- **Desktop mode:** the controller works as a mouse
- M1 and M2 as shortcuts, keyboard keys or buttons
- Change what the buttons do, the strength of the vibration, and the sticks and triggers
- Pause the game while the panel is open

**[Read more about Controls](docs/controls.md)**

### Windows

<img src="images/docs/windows.jpg" width="250" align="top" alt="Wi-Fi, Bluetooth and sound"> <img src="images/docs/windows-system.jpg" width="250" align="top" alt="Sleep, updates and startup"> <img src="images/docs/services.jpg" width="250" align="top" alt="Windows services">

- Wi-Fi, Bluetooth, sound, sleep, updates and startup apps, without leaving the panel
- Windows services: what each one does, how risky it is to turn off, and how much memory it uses

**[Read more about Windows](docs/windows.md)**

## Good to know

- The app itself runs without administrator rights. Windows asks when something needs them, like the fans or a service.
- Power and fans only work on an Atlas 8 with BIOS 1.03 or 1.05.
- Lights, buttons and vibration are written to the controller's working memory only. Its stored settings are left alone.
- **Back to stock** in the app settings puts back what the app changed. It also says what stays.
- OptiScaler changes game files, and the FPS limit puts a file into games. **Do not use them in online games with anti-cheat.**
- Some things have not been tried on an Atlas yet. The [changelog](CHANGELOG.md) and the pages above say which.

## Help and feedback

Something doesn't work? Look at **[Help](docs/help.md)**. Ideas are welcome too.

## Development

How to build and release the app: **[Development](docs/development.md)**

## Use of AI

This app was made with help from AI ([Claude](https://claude.com/claude-code)). The app itself contains no AI. Found something wrong? Please open an issue.

## Thanks

- LibHandheld and WSGM by Killer Pixel Crew: how the Atlas buttons, lights and controller settings work
- [kbrgb](https://github.com/shwetankg07/kbrgb): the effect numbers of the light behind the logo
- Avalonia, RivaTuner Statistics Server and OptiScaler. See [all work by others](THIRD_PARTY_NOTICES.md)

The version for Linux: **[Atlas Control](https://github.com/SafetZahirovic/atlas-control)**

This is an unofficial project, not affiliated with or endorsed by Acer. It has the [BSD 3-Clause license](LICENSE). Use it at your own risk.
