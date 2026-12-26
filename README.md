# Atlas Control for Windows (early)

**There is a test build for the Predator Atlas 8. It has the panel, the shortcuts, desktop mode, the same power modes and watt limits as the Linux version, own fan speeds, and the charge limit. The pictures are mockups, and most of what they show is not built yet.**

A small panel for the **Acer Predator Atlas 8** in Windows 11. Press the Predator button, and it slides in from the right, over your game or the desktop. Windows stays as it is. The goal is to replace PredatorSense: you can turn it off, and on a freshly installed Windows you don't need it.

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

- **[First test](TESTING.md):** what the test build does, and what to try on an Atlas 8
- **[The plan](SPEC.md):** what is possible, what is not known yet, and how it could be built
- **[Windows services](SERVICES.md):** which ones can be turned off, and how much it helps
- **[Atlas Control for Linux](https://github.com/SafetZahirovic/atlas-control):** the plugin this idea comes from, which does exist

## Build it

With the .NET 10 SDK: `dotnet test tests`, then `dotnet run --project src/App`. On a Mac or Linux it shows the panel with made-up values. GitHub builds the Windows download after every change, under Actions → Build.

## Make the pictures again

Set `CHROME` to a Chrome, Edge or Chromium program, then run `mockups/source/render.sh`. The animation is made by `mockups/source/animate.py`, which needs Pillow.

## Good to know

This is an unofficial project, not affiliated with or endorsed by Acer. It uses work by others: see [the list](THIRD_PARTY_NOTICES.md). Made with help from AI ([Claude](https://claude.com/claude-code)).
