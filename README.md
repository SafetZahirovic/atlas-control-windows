# Atlas Control for Windows

A small panel for the **Acer Predator Atlas 8 (PA08-I51)** in Windows 11: power, fans, screen, graphics, lights, buttons and Windows' own settings. Press the Predator button, and it slides in from the right, over your game or the desktop. Windows stays as it is. It replaces PredatorSense: you can turn that off, and on a freshly installed Windows you don't need it.

**[Download the latest version](https://github.com/SafetZahirovic/atlas-control-windows/releases/latest)** · [Changelog](CHANGELOG.md)

> [!NOTE]
> **This is a beta.** Until version 1.0, things can still change or break. It is tried on one Atlas 8.

## Install

1. Download the zip from the [latest release](https://github.com/SafetZahirovic/atlas-control-windows/releases/latest), and unpack all of it into a folder where it can stay.
2. Start `AtlasControl.exe`. The app isn't signed, so Windows may warn about it.
3. Press the Predator button. If PredatorSense opens too, the panel can turn that off: see [Only one panel](TESTING.md#only-one-panel).

Own fan speeds ask for administrator rights once, when you turn them on. To update, close the app, and unpack the new version over the old one. Then the panel may show **Update for fan control**.

To remove it, choose **Back to stock** in the app settings (Y) first. That puts back what the app changed. Then delete the folder.

## Pictures

These are drawings from before the app was built. The app looks much like them, but not in every detail.

![The panel slides in from the right over a game](mockups/08-slide.gif)

| Custom power and fans | Lights | Controls |
|---|---|---|
| ![Custom power](mockups/02-custom-power-over-desktop.png) | ![Lights](mockups/04-lights.png) | ![Controls](mockups/05-controls.png) |

| Intel graphics | Performance overlay | Windows services |
|---|---|---|
| ![Intel graphics](mockups/09-graphics.png) | ![Performance overlay](mockups/11-overlay.png) | ![Windows services](mockups/13-windows-services.png) |

| Overlay levels | Image quality | OptiScaler |
|---|---|---|
| ![The four overlay levels](mockups/12-overlay-levels.png) | ![Image quality](mockups/10-image-quality.png) | ![OptiScaler](mockups/06-optiscaler.png) |

| Desktop mode | Shortcuts | Windows settings |
|---|---|---|
| ![Desktop mode](mockups/14-desktop-mode.png) | ![Shortcuts](mockups/15-shortcuts.png) | ![Windows settings](mockups/16-windows-settings.png) |

| Bluetooth | Screen | App settings |
|---|---|---|
| ![Bluetooth](mockups/17-bluetooth.png) | ![Screen](mockups/03-screen.png) | ![App settings](mockups/07-app-settings.png) |

All numbers in the pictures are examples.

- **[Try it](TESTING.md):** what everything does, and what to try on an Atlas 8
- **[The plan](SPEC.md):** what is possible, what is not known yet, and how it is built
- **[Windows services](SERVICES.md):** which ones can be turned off, and how much it helps
- **[Atlas Control for Linux](https://github.com/SafetZahirovic/atlas-control):** the plugin this comes from

## Build it

With the .NET 10 SDK: `dotnet test tests`, then `dotnet run --project src/App`. On a Mac or Linux it shows the panel with made-up values. GitHub builds the Windows download after every change, under Actions → Build. A pushed tag like `v0.1.0` makes a release, with what [CHANGELOG.md](CHANGELOG.md) says about that version.

## Make the pictures again

Set `CHROME` to a Chrome, Edge or Chromium program, then run `mockups/source/render.sh`. The animation is made by `mockups/source/animate.py`, which needs Pillow.

## Good to know

This is an unofficial project, not affiliated with or endorsed by Acer. It has the [BSD 3-Clause license](LICENSE), and uses work by others: see [the list](THIRD_PARTY_NOTICES.md). Made with help from AI ([Claude](https://claude.com/claude-code)).
