[Back to the README](../README.md) · Previous: [Screen](screen.md) · Next: [Overlay](overlay.md)

# Graphics

- [FPS limit](#fps-limit)
- [Intel graphics](#intel-graphics)
- [Settings for one game](#settings-for-one-game)
- [OptiScaler](#optiscaler)
- [Graphics driver](#graphics-driver)

## FPS limit

<img src="../images/docs/graphics.jpg" width="280" align="top" alt="FPS limit, low latency, frame generation and Endurance Gaming">

One limit for all games. It uses [RivaTuner Statistics Server (RTSS)](https://www.guru3d.com/download/rtss-rivatuner-statistics-server-download/). Choose **Set up**, and the app gets it from Guru3D. Windows asks for administrator rights once.

- A new limit counts at once. Just after a game starts, it can take 20 seconds.
- Under **RTSS** you can leave a game out, or take the setup away again. RTSS itself then stays installed.

> [!WARNING]
> RTSS puts a file of its own into games. It stays out of games where anti-cheat is found, but not every anti-cheat can be found. Leave out your other online games yourself.

## Intel graphics

<img src="../images/docs/image-quality.jpg" width="280" align="top" alt="Sharpness, smooth edges, OptiScaler and the graphics driver">

| Setting | What it does |
|---|---|
| Low latency | Buttons react faster. Boost uses more power |
| XeSS frame generation | Only in games that have it, and only with [settings for one game](#settings-for-one-game). Counts after the game restarts |
| Frame sync | How the frames are shown. Smooth hides torn pictures without VSync's delay |
| Endurance Gaming | Saves battery, only without the charger. Counts after the game restarts |
| Sharpness | For the whole screen |
| Smooth edges | Intel calls this CMAA |

Intel's driver keeps these settings, so Intel's own app shows the same, and they stay without Atlas Control.

## Settings for one game

Open the panel over the game, and turn on **Own settings** in the Graphics tab. It starts with the same values as all games, and what you change then only counts for this game. Turning it off gives the game the same values as all games again.

## OptiScaler

[OptiScaler](https://github.com/optiscaler/OptiScaler) lets games with DLSS, FSR or XeSS use another upscaler, and frame generation. The app gets it from its page on GitHub, and compares it with a known checksum.

1. Close the game, and open **Graphics → OptiScaler**.
2. Choose the game. Games from Steam are listed.
3. Choose the upscaler and frame generation, then **Add to this game**.
4. Start the game, and turn on DLSS, FSR or XeSS in it. The Insert key opens OptiScaler's own menu. Under [M1 and M2](controls.md#m1-and-m2) you can put that key on a button.

**Remove** puts the original files back. If the game doesn't start, try another file name under **If something doesn't work**.

> [!WARNING]
> **Not for online games.** It changes game files, and anti-cheat can ban your account. Games with known anti-cheat are refused, but not every one can be found.

Adding OptiScaler to a real game on the Atlas has not been tried yet with this app.

## Graphics driver

<img src="../images/docs/driver.jpg" width="280" align="top" alt="The driver in use and Intel's page">

1. Choose **Intel's page**, and download the newest driver there. It is about 1 GB.
2. Open the panel again. It finds the file in Downloads, and checks that Intel signed it.
3. Choose **Install**. Windows makes a restore point first, and then Intel's own installer opens.

It doesn't install while a game is open, or below 40 % battery without the charger. This is Intel's own driver, not Acer's, so it can lack something Acer changed.
