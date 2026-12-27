[Back to the README](../README.md) · Previous: [Windows](windows.md) · Next: [Development](development.md)

# Help

- [Something doesn't work](#something-doesnt-work)
- [Report a problem](#report-a-problem)
- [Update](#update)
- [Remove the app](#remove-the-app)

## Something doesn't work

| Problem | Try this |
|---|---|
| Windows warns about the app | It isn't signed. Get it only from the [releases on GitHub](https://github.com/SafetZahirovic/atlas-control-windows/releases) |
| PredatorSense opens too | See [Without PredatorSense](controls.md#without-predatorsense) |
| The power modes can't be used | They only work on an Atlas 8 (PA08-I51) with BIOS 1.03 or 1.05 |
| Power, fans or lights change by themselves | Use only one program for them. Close Winhanced, Handheld Companion and similar tools |
| The fans say "Needs the update first" | Choose **Update** under Update for fan control, in the Power tab |
| The panel or the overlay doesn't show over a game | Set the game to **borderless** |
| There is no FPS in the overlay | Choose **Count frames** in the Overlay tab, then sign out and in |
| The game reacts to the buttons while the panel is open | See [Pause the game](controls.md#pause-the-game) |
| The taskbar is gone after a crash of the app | Start Atlas Control again |

## Report a problem

<img src="../images/docs/app-settings.jpg" width="280" align="top" alt="App settings with the test report">

1. Make it happen again.
2. Open the app settings with **Y**, and choose **Save**. The report goes to your Documents folder.
3. Read it. It has your model, BIOS, Windows version, names of some programs, and which buttons were pressed.
4. Attach it to a [new issue](https://github.com/SafetZahirovic/atlas-control-windows/issues/new). Everybody can read it there.

The app sends nothing by itself.

## Update

1. Download the new zip from the [latest release](https://github.com/SafetZahirovic/atlas-control-windows/releases/latest).
2. Choose **App settings (Y) → Close the app completely**.
3. Unpack the new version over the old one, and start it.
4. If the Power tab shows **Update for fan control**, choose **Update**.

## Remove the app

<img src="../images/docs/back-to-stock.jpg" width="280" align="top" alt="Back to stock">

1. Choose **App settings (Y) → Back to stock**. It puts back what the app changed, and closes it.
2. Delete the folder of the app.

The page says what stays as it is: the battery charge limit, brightness, resolution, the settings in Intel's driver, RTSS and OptiScaler. You can change or remove those before.
