[Back to the README](../README.md) · Next: [Screen](screen.md)

# Power

- [Power modes](#power-modes)
- [Fans](#fans)
- [CPU boost](#cpu-boost)
- [Battery charge limit](#battery-charge-limit)
- [Download mode](#download-mode)

## Power modes

<img src="../images/docs/power.jpg" width="280" align="top" alt="Power modes, fans, CPU boost and battery charge limit"> <img src="../images/docs/custom-power.jpg" width="280" align="top" alt="Custom mode with P1 and P2">

| Mode | Power limit |
|---|---|
| Ultra quiet | 12 W |
| Quiet | 15 W |
| Balanced | 20 W |
| Performance | 25 W |
| Turbo | 30 W, or 40 W while charging |
| Custom | Your own |

**Custom** has two sliders: **P1** is the steady limit (8 to 40 W), and **P2** is for short bursts (up to 65 W).

- The app keeps your mode while it runs, also after sleep and when you plug in the charger.
- If you choose a mode in PredatorSense, the app lets go and leaves that one.
- **App settings (Y) → Close the app completely** puts back the mode from before. Ending the app in Task Manager doesn't.
- With a TV or monitor connected, another mode can be used. See [Power when docked](screen.md#tv-or-monitor).

**Right now** shows the power use of CPU and graphics, the battery, the temperature and the speed of both fans.

## Fans

<img src="../images/docs/fan-choices.jpg" width="280" align="top" alt="The four choices for the fans"> <img src="../images/docs/fan-curve.jpg" width="280" align="top" alt="Your own fan curve">

| Choice | What it does |
|---|---|
| Automatic | Quiet in every power mode except Turbo, which uses Balance |
| Quiet | Quiet in every mode |
| Balance (fastest) | The fastest, in every mode |
| Your own curve | You choose the speed for every 10 degrees from 10 to 90 °C, in steps of 1 % |

The first time, choose **Turn on**. Windows then asks for administrator rights, and the app adds a small Windows service. It isn't a driver. It runs only while the app sets the fans. Until you turn it on, the device decides.

**To change the curve,** drag a point with your finger. With the controller, choose a point, press A, move it with up and down, and press A again.

After real heat the fans slow down gently, so for some seconds they can be faster than the temperature you see asks for. The panel then says "slowing down".

It protects the device by itself:

- The fans never go below 15 %, and the least speed rises from 70 °C on.
- At 95 °C the fans always run at full speed, whatever you choose.
- The device takes over within 5 seconds if the app stops. It also does before sleep, and while the screen is off.
- If one fan stops turning, the other one runs faster, and the panel tells you which one stopped. If both stop, the device takes over. This has not been tried with a fan that really stops.

Quiet and Balance follow what the device's own modes do under load. When it is cool, the device can stop its fans. Here they turn slowly instead.

## CPU boost

| Choice | What it does |
|---|---|
| On | Normal |
| Off | Keeps the CPU below about 1.8 GHz. Cooler, but many games run slower |

## Battery charge limit

Stops charging at 60 to 95 %, or not at all. Charging starts again 5 % below your limit.

## Download mode

<img src="../images/docs/power-download.jpg" width="280" align="top" alt="Power page with Download mode active"> <img src="../images/docs/download-mode.jpg" width="360" align="top" alt="Download Mode splash with game progress and system status">

<img src="../images/docs/download-complete.jpg" width="360" align="top" alt="Download Mode completion screen">

While a game is downloading, turn this on to keep the Atlas awake even when Windows would normally sleep. It works for Steam client installs, and downloads from other launchers such as EA app, Epic Games, Battle.net, Ubisoft Connect, GOG Galaxy, Riot Client, Rockstar Games, Microsoft Store and Amazon Games.

When the display would go off or the device would sleep, Atlas intercepts it:

- It drops to the lowest power limit, 8 W.
- While a download runs, the power button is temporarily set to do nothing, the automatic sleep timer is paused, and display sleep is held off. All are restored afterwards.
- Pressing the power button shows a full-screen download splash with the game and its progress for 5 seconds.
- Then Atlas covers the screen in black and lowers the brightness to its darkest setting, but the device does not sleep. The download keeps running.

Pressing the power button, Guide, A or any normal input wakes the screen to the download splash without a lock screen, restores brightness and shows progress again for 5 seconds before the screen goes dark. Stick drift and triggers do not wake it.

The splash shows the game's Steam artwork, progress, the queue, and a system strip with the time, battery, power limit, temperature, fan and network speed. On the splash screen, press any button four times within about 3 seconds — controller, keyboard, mouse or power — to leave Download Mode for this download. The four dots show each press and reset if you pause. Leaving restores normal brightness, sleep and the power button; the download keeps running in the background and Download Mode arms again on the next download (or after turning it off and on).

When the download finishes while the screen is dark, a short completion screen appears, then Atlas restores normal brightness/lights/power and puts the device to sleep automatically. Pressing a button on the completion screen cancels sleep and returns to the desktop. Close Atlas and the Steam download keeps running in the background; open Atlas again and it picks the download back up. When the download finishes, Atlas lets normal sleep work again. You can turn this off in **Power → Download mode**, which also has a **Leave Download Mode** button.
