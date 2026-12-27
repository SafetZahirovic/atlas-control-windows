# Changelog

Each version's section is shown as "What's new" on its GitHub release.

## 0.1.3

- **Fixed the desktop mode cursor in Xbox mode.** When Windows reports no stick movement, Atlas Control reads the Atlas 8 controller directly. Tested with Steam in front. Press M1 + M2, release both buttons and move the right stick.
- The panel can use the same controller input in Xbox mode. When reading the controller directly, pressing both triggers together can cancel them out.
- Also included since the last download (0.1.1) are the Guide button fix for Game Bar and the illustrated documentation.

## 0.1.2

- **Fixed: the left button (Guide) did nothing without PredatorSense.** It isn't a normal Xbox button in Windows, only Acer's software heard it. While that is turned off, or not installed, Atlas Control opens Game Bar with it, and closes it again.
- Documentation with pictures from a real Atlas.

## 0.1.1

- **Fixed: the taskbar covered the bottom of the panel** when it was on the screen as the panel opened. Windows keeps a tablet's taskbar above all other windows, so it now goes away while the panel is open, and comes back after.
- The download now has the license in it (BSD 3-Clause).

## 0.1.0

The first version, for the **Acer Predator Atlas 8 (PA08-I51)** with Windows 11. It is tried on one Atlas.

- **A panel over your game:** press the Predator button, and it slides in from the right. Everything in it works with the controller, and with touch.
- **Power:** the same power modes as Atlas Control for Linux, from 12 to 40 W, your own watts, CPU boost and the charge limit.
- **Fans, the same as in Linux:** automatic, quiet, balance, or your own curve with nine temperatures. This needs a small Windows service, which the panel sets up when you choose it. At 95 °C the fans always run at full speed.
- **Screen:** brightness, resolution, refresh rate, variable refresh rate and colours, and an FPS limit for all games through RivaTuner Statistics Server.
- **Intel graphics:** low latency, frame generation and more, for all games or for one. It also finds and installs new graphics drivers.
- **Performance overlay** with four levels, like on SteamOS.
- **Lights,** also following the colours on the screen (Ambilight).
- **Controls:** M1 and M2 as buttons, keyboard keys or shortcuts, vibration, sticks and triggers. Shortcuts open the panel, the gamepad keyboard and desktop mode.
- **Windows settings in the panel:** Wi-Fi, Bluetooth, sound, updates, startup programs, sleep and more. Also a list of Windows services, with what is safe to turn off.
- **OptiScaler:** add it to a game, and take it out again.
- **PredatorSense isn't needed.** You can turn it off in the panel, and on again.

**Not tried on an Atlas yet:** connecting to a new Wi-Fi network, pairing Bluetooth, installing Windows updates, adding OptiScaler to a real game, and hibernation from the panel.
