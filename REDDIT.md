# Reddit post draft

Not posted. Suggested place: r/AcerPredatorAtlas. Check the subreddit's rules on own projects first.

## Title

Atlas Control for Windows: a free side panel for the Predator Atlas 8 that can replace PredatorSense (first beta)

## Post

Hi! I make [Atlas Control](https://github.com/SafetZahirovic/atlas-control), a plugin for the Atlas 8 on Linux. I understand that many of you don't want to switch from Windows to Linux, so I made a Windows version. The first beta is out.

You press the Predator button, and a panel slides in from the right, over your game or the desktop. It works with the controller or touch. Press again and you're back in the game. In there:

- **Power and fans:** modes from 12 to 40 W or your own watts, your own fan curve, and a battery charge limit
- **Intel graphics:** low latency, frame generation, sharpness, and new drivers
- **Performance overlay** with four levels, like the one on SteamOS, and an FPS limit
- **Lights,** which can also follow the colours on the screen
- **Controls:** M1 and M2 as buttons, keys or shortcuts, plus vibration, sticks and triggers
- **Desktop mode:** the controller works as a mouse, with a shortcut for the Windows gamepad keyboard
- **Windows settings:** Wi-Fi, Bluetooth, sound, updates, sleep and more, without leaving the panel
- **Windows services:** what each one does, how risky it is to turn off, and how much memory it uses
- **OptiScaler:** add it to a game, and take it out again

Windows stays as stock as possible. It isn't a launcher, and it uses about 100 MB of RAM on my Atlas. You don't need PredatorSense: you can turn it off in the panel, and on again. "Back to stock" undoes what the app changed.

**Before you try it:**

- It's a beta, and so far it has only been tried on my own Atlas 8 (PA08-I51). Power and fans only work on BIOS 1.03 and 1.05.
- The app isn't signed, so Windows may warn about it.
- Your own fan speeds need a small Windows service, which asks for administrator rights. At 95 °C the fans always run at full speed.
- The FPS limit uses RivaTuner Statistics Server. The panel can set it up for you.
- I haven't tried everything on the device yet, for example pairing Bluetooth, or adding OptiScaler to a real game. The [changelog](https://github.com/SafetZahirovic/atlas-control-windows/blob/main/CHANGELOG.md) has the list.

Download and install steps: https://github.com/SafetZahirovic/atlas-control-windows

If you try it, I'd like to know what doesn't work, and what you miss from PredatorSense. App settings (Y) can save a test report. Read it before you share it, because it has your model, BIOS and the names of some programs in it.

It's free, open source and unofficial, not connected to Acer, and made with help from AI (Claude), like the Linux plugin.

## Pictures to attach

Best are photos or screenshots of the real app on your Atlas:

1. The panel open over a game, on the Power tab
2. The fan curve, under Power → Fans → Your own curve
3. The performance overlay in a game
4. The Lights or Controls tab

The pictures in `mockups` are drawings from before the app was built. If you use one, say so in the post.
