[Back to the README](../README.md) · Next: [Screen](screen.md)

# Power

- [Power modes](#power-modes)
- [Fans](#fans)
- [CPU boost](#cpu-boost)
- [Battery charge limit](#battery-charge-limit)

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
