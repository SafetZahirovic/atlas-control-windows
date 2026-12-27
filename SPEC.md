# Atlas Control for Windows: concept

Status: idea only, 26 December 2026. Nothing is built, and nothing here was tried by us on an Atlas in Windows.

## Can it be done?

**Yes, with conditions.** A panel on the right that opens with the Predator button, and controls power, fans, lights and the charge limit, is possible in normal Windows 11. Two other projects already control this hardware in Windows, and one of them has published how.

The conditions:

1. **The Predator button must be tested first.** Its press can be read without Acer's software. We now know [what opens PredatorSense](#the-predator-button). A switch in the app stops only that, and it works on a real Atlas 8.
2. **It can't be on top of everything.** It works over the desktop and borderless games. A game in true exclusive fullscreen will probably minimise while the panel is open.
3. **Not every feature should come along.** Some are already in Windows, some only make sense on Linux, and different jobs for a tap and a hold of a button would need extra drivers.
4. **Only one program may control the hardware at a time.**

**Before building: the gap is small.** [Winhanced](https://www.winhanced.com/faq) 1.0 came out on 30 November 2026. It is free, has an in-game overlay, and lists full support for the Atlas 8: power, fans, charge limit, lighting and all buttons. [WSGM](https://github.com/KillerPixelCrew/WSGM) (open source) supports it too. Both are large programs with a game library or a Steam mode. What is left for us is a *small* panel that keeps Windows and PredatorSense as they are. Ask people if they want that before writing code.

## What "replace PredatorSense" means here

The wish was to replace PredatorSense and also keep the normal Windows 11 experience. This spec reads that as:

> Windows stays as it is. The app needs nothing from PredatorSense, so it also works on a freshly installed Windows without Acer's software. Where PredatorSense is installed, one switch turns it off, and the same switch brings it back. Nothing is removed.

**Decided on 26 December 2026.** Still missing before it replaces everything: BIOS and controller updates.

**More than that:** Turn off all of Acer's services and apps, as WSGM's Full mode does. That gives the fewest conflicts, but there are good reasons not to start there:

- LibHandheld's notes say Acer delivers some Atlas 8 BIOS and controller updates through PredatorSense.
- One tester's controller stopped working when an Acer service (`AFZsvc`) was off.

It could be an option later, never the default.

## How sure are we?

| Mark | Meaning |
|---|---|
| **V** | Verified: in official documentation, or measured on a real Atlas 8 in Windows by the LibHandheld project and published |
| **I** | Inferred: follows from the above or from our Linux plugin, but nobody showed exactly this |
| **?** | Unknown until tested |

"Measured by LibHandheld" is still somebody else's test, with their BIOS and software versions. We must repeat it.

## What PredatorSense does today

According to reviews, there are already two parts:

- **A small overlay**, a widget in Xbox Game Bar, on a button on the left. It has the power mode, brightness, resolution, refresh rate and frame rate limit. [One review](https://www.canbuyornot.com/reviews/pc/acer-predator-atlas-8-review-price/) says it sometimes doesn't open or feels slow.
- **The full app**, on the Predator button on the right. Fan speeds, manual power limits, buttons and light colours [are only here](https://techdriveplay.com/acer-predator-atlas-8-review/).

So the gain is not "an overlay at last". It is everything in one place, on one button, without leaving the game.

## How it works for the user

Pictures: [`mockups/`](mockups/). They show the goal, not the first version.

- **Open and close:** Predator button. Also close with B, X in the corner, or a tap on the dark part.
- **Place:** slides in from the right edge in about a quarter of a second, and slides out again when it closes. It takes the whole height, taskbar included, and a bit more than a third of the width.
- **The rest of the screen gets darker**, but you can still see the game. The dark part takes touches too, so a tap there closes the panel and doesn't reach the game.
- **Exception:** while you change the brightness, the picture or the overlay, the dark part goes away, or you couldn't see what you are changing.
- **Tabs:** Power, Screen, Graphics, Overlay, Lights, Controls, Windows. OptiScaler is a page in Graphics, Desktop mode is a page in Controls, and Windows services is a page in Windows. The app's own settings are behind the button at the top, or Y.
- **Controller:** LB and RB change tab, D-pad or left stick moves, A selects, B goes back. A white frame shows where you are.
- **Any controller, mouse, keyboard or touch** can reach everything, see [other controllers](#other-controllers).
- **Touch and mouse:** controls are at least 40 units high, 60 real pixels at 150 % scaling.
- **Missing features stay visible** and say why.

### What happens to the game

The panel takes the focus while it is open, and gives it back when it closes. The game is not paused.

- Since Windows 10, XInput input is turned on and off by the system depending on which window has focus (**V**, [Microsoft](https://learn.microsoft.com/en-us/windows/win32/api/xinput/nf-xinput-xinputenable)). GameInput doesn't send input to background programs by default either (**V**, [Microsoft](https://learn.microsoft.com/en-us/gaming/gdk/docs/reference/input/gameinput/enums/gameinputfocuspolicy)). So most games should stop reacting (**I**).
- Games can ask for background input, and some read the controller another way. They could still react (**?**).
- **Steam Input is a known problem.** WSGM found that Steam's desktop layout can take the controller from every other program. They needed a special tool for it (**V**, in their notes). We must test if our panel can be controlled at all while Steam runs.
- A panel that doesn't take focus would let the game react to every press, so that is not the plan.

## Features: Linux to Windows

When: **1** = first version, **2** = later, **3** = maybe, **–** = no.

### Power

| Atlas Control | In Windows | Sure? | When |
|---|---|---|---|
| Power modes, 12 to 40 W | **Likely the same.** Power controller over HID (`1025:174B`). Windows measurements accept 8 to 40 W steady and up to 65 W short. Custom limits use the firmware's Manual mode | V | 1 |
| Limits that hold | **Different.** Intel's power service lowered the limit from 40 to 35 W under load. WSGM works around this. We would first only show the real power use | V | 1: show, 2: fix |
| Fans: automatic, quiet, balance | **Different.** The firmware's own fan setting follows the power mode. Ours are separate | V | Built, with the same choices as Linux. Quiet and Balance are curves measured on the Atlas |
| Own fan curve | **Different, and easier than on Linux:** through Windows' WMI, no driver of our own. Needs administrator rights. Must be sent again every second, and the firmware did not step in at 95 °C in their test, so our own protection must be solid | V | Built, the same nine temperatures as Linux |
| CPU boost on, capped, off | **Different.** Windows power plan settings. The three levels need new measurements | I | 2 |
| Battery charge limit, 60 to 95 % | **Likely the same**, same command. Writing is measured; that charging really stops there is not | V / ? | 1 |
| Temperatures and power use | **Different.** Fan speeds and CPU temperature come from the power controller, without administrator rights or a driver. Other values may need the PawnIO driver | V | 1 |
| Own settings for each game | **Different.** Follow the program in front instead of Steam | I | 2 |
| Ultra quiet in Steam's menus | **Different.** Could be "quiet when no game is in front" | I | 3 |
| Freeze the game | Risky with anti-cheat, and no official way found | ? | – |
| Download with screen off | **Different.** On this device, turning the screen off can start Modern Standby | V / ? | 3 |
| Watts in Steam's overlay | **Different.** Part of our own [performance overlay](#performance-overlay) | I | 2 |

### Screen

| Atlas Control | In Windows | Sure? | When |
|---|---|---|---|
| Brightness, resolution, refresh rate | **Already in Windows**, and set the same way here. A TV or monitor asks if the picture is there | Built | 1 |
| Games follow a TV or monitor | **Linux only** (gamescope). Windows changes the desktop itself | I | – |
| Other power mode when docked | **Likely the same**, detected by Windows | I | 2 |
| Picture: contrast, vibrancy, warmth | **Different.** Intel's graphics library has colour functions. Night light and HDR may conflict | V: exists, ?: here | 2 |
| VRR on and off | **Different.** Intel's library: the profile Off, and back to what it was. The Atlas has 48 to 120 Hz | Built | 2 |
| VRR from 28 Hz | **Different.** Exists for Windows in [Atlas8Tweaks](https://github.com/KillerPixelCrew/Atlas8Tweaks) and WSGM. Changes what Windows knows about the screen, needs a restart and private driver calls. Link to theirs first | V | 3 |
| VRR through a dock | **Already in Windows**, if dock and screen can do it | ? | – |

### Intel graphics

The wish: everything from Intel Graphics Software, inside the panel. **Most of it is possible.** Intel has an official library for this, [IGCL](https://github.com/intel/drivers.gpu.control-library). It comes with the graphics driver, and Intel lets other programs use it on Intel hardware. The functions below are in its public header. The panel asks the library and shows only what it says yes to.

**Built on 26 December 2026.** Tried on the Atlas 8 with driver 32.0.101.8826: frame rate limit, low latency, frame sync, Endurance Gaming, XeSS frame generation for one game, and sharpness can be read, set and put back, without administrator rights. The driver offers **no** anisotropic or texture filtering, MSAA, tessellation or Speed Frame here, and lists CMAA without any choices. **The frame rate limit and low latency are only for DirectX 9 and 11**, by the driver's own words. Measured: a limit of 45 did nothing in a DirectX 12 game.

| Setting | In Intel's library | Sure? | When |
|---|---|---|---|
| Frame rate limit | Yes | V: exists, ?: here | 2 |
| Low latency: off, on, boost | Yes | V: exists, ?: here | 2 |
| XeSS frame generation: game decides, 2x, 3x, 4x | Yes. For games that already have XeSS frame generation | V: exists, ?: here | 2 |
| Frame sync: VSync, Smooth Sync, Speed Frame, limit to the screen | Yes | V: exists, ?: here | 2 |
| Endurance Gaming | Yes. Lower frame rate on battery | V: exists, ?: here | 2 |
| Sharpness, anisotropic and texture filtering, MSAA, CMAA, tessellation | Yes | V: exists, ?: here | 2 |
| Scaling, also with sharp pixels for old games | Yes | V: exists, ?: here | 2 |
| Colour, contrast in bright light, saving power on the screen | Yes | V: exists, ?: here | 2 |
| Different settings for each game | Yes | V: exists, ?: here | 2 |
| Downloading ready-made shaders | Yes | V: exists, ?: here | 3 |
| Graphics clock, voltage and power | Yes, but it can fight with our own power modes and make games crash | V: exists | – |
| Memory for graphics (Shared GPU Memory Override) | **Not found in the library.** Intel's app [has it](https://www.intel.com/content/www/us/en/support/articles/000101789/graphics.html), and it needs a restart. We open Intel's app | V | Link |
| Graphics driver | Opens Intel's page, finds the downloaded installer, checks that Intel signed it, and starts it. Never by itself. Intel's page refuses other programs than browsers, so the panel can't show the newest version. Other drivers stay with Windows, and BIOS updates with Acer | Built, not installed with it yet | 2 |
| Recording, new functions | Stay in Intel's app or Windows | I | Link |

So "full" means: everything you change while gaming is in the panel, and a button opens Intel's app for the rest.

- **The driver is the only memory.** The panel reads the setting from the driver each time, so it never shows something else than Intel's app does.
- **One frame rate limit at a time.** Decided on 26 December 2026: the panel limits with RTSS, because Intel's limit did nothing in a DirectX 12 game. A new limit turns Intel's general limit off, also the one for the game in front. Without RTSS the panel has no limiter.
- **RTSS isn't in our download.** Guru3D says it may not be passed on without the author's permission. So the setup gets it from Guru3D's server, and Microsoft's runtime from Microsoft, and uses them only when their fingerprints are right. An installer for Atlas Control should run the same setup (`--limiter on <user>`). With permission from the author it could be in the download.
- **How it runs:** administrator rights once. They leave two tasks in Windows, to start and to close RTSS, and let this user change the folder with RTSS' settings for games. RTSS starts with the first limit. It is closed when the limit is off and no game is running, because closing it takes its file out of a running game.
- **Frame generation** from Intel and from OptiScaler are never on together for the same game.
- Some changes only count after the game restarts. The library tells which can change live.

### Performance overlay

The wish: basically the same as on SteamOS. **Possible, and we don't have to write the hard part.**

**Does Intel have one? Yes, two:**

- **Intel Graphics Software** got an overlay in May 2026, with driver 32.0.101.8801 (Alt+Shift+O). This is from a search summary of Intel's release notes. The page itself could not be read, so check it on the device.
- **[PresentMon](https://github.com/GameTechDev/PresentMon)**, open source (MIT) and updated this month. It has its own overlay, and a service that gives the numbers to other programs.

Neither was found to have the four simple levels from SteamOS. So we draw our own overlay.

**Built on 26 December 2026,** without PresentMon: Windows tells about every frame by itself (event tracing), and Intel's library and Windows' counters give the rest. No service or driver is needed.

The levels follow [MangoHud](https://github.com/flightlessmango/MangoHud), which makes the overlay on SteamOS:

| Level | Shows |
|---|---|
| 1 | FPS |
| 2 | One line at the top: GPU and CPU with load and watts, memory, battery with watts and time left, FPS, frame times |
| 3 | A box: the same, plus heat and clock speeds |
| 4 | Everything: also each core, fans, network, screen, lowest FPS |

| Value | From | Sure? |
|---|---|---|
| FPS, frame times | Windows' event tracing. Generated frames can't be told apart | V: tried on the device |
| GPU load, watts, clock | IGCL | V: tried on the device |
| GPU heat | IGCL doesn't tell it here | V: empty |
| GPU memory | Windows' counters | V: tried on the device |
| CPU load, clock, memory, network | Windows | V |
| CPU watts, chip watts | Windows' energy meter | V: tried on the device |
| Chip heat | Power controller | V |
| Battery, watts and time left | Windows | I |
| Fans | Power controller | V |

- **No injection.** The overlay is its own see-through window that touches go through. Better with anti-cheat than overlays inside the game, but nobody can promise it.
- **What to test first:** a window over the game can cost delay, and can disturb VRR. Measure with and without it. In exclusive fullscreen it will probably not show.
- **It must be cheap.** New numbers twice a second, and only the ones you see are read. Goal: under 1 % processor time. Off means that nothing runs.
- **Generated frames:** with frame generation on, FPS looks higher than the game feels. The tab says that it counts both.
- Counting frames needs administrator rights or Windows' group Performance Log Users. A switch adds the user to it, and takes them out again.

### Windows services

The wish: a list in the panel that says how risky it is to turn a service off, and how much it affects the system. **Possible.** The marks are in [`SERVICES.md`](SERVICES.md).

| Shown | From | Sure? | When |
|---|---|---|---|
| Name, on or off, memory right now | Windows | V | 1 |
| Risk: low, medium, high | Our own list | I | 1 |
| Impact: almost none, small, medium | Our estimate now. Real measurements from an Atlas later | ? | 1 |
| What you lose | Our own list | I | 1 |
| Turning off and on | **Built.** Windows asks for administrator rights each time | V: GitHub's Windows | 2 |

Rules, because this is the part that can break Windows:

1. **High risk has no switch.** That is sound, network, security, updates, Xbox, the Store, and everything from Acer and Intel. A service that isn't in our list is shown as "not judged", without a switch.
2. **One at a time.** No "optimise everything" button.
3. **The old start type is saved first.** "Turn all back on" and "Back to stock" use it.
4. **Only names from the list are accepted,** also in the part with administrator rights, so no other program can use it to turn off Defender.
5. **No promises.** The page says that it won't give more FPS. Memory that several services share is shown as shared.
6. A Windows update can turn services on again. The panel shows that, and doesn't fight it.

This stretches "Windows stays as it is", so nothing is turned off unless the user does it.

### Lights

| Atlas Control | In Windows | Sure? | When |
|---|---|---|---|
| Effects, colours, brightness | **The same bytes as on Linux.** Controller's working memory over HID (`0502:F901`) | Built, not tried on the device yet | 1 |
| Back light (logo) | **The same** (`0CF2:5130`). It is asked which effects it has | Built, not tried on the device yet | 1 |
| Ambilight | **Different.** Windows screen capture instead of PipeWire. Protected video will be black. Uses Desktop Duplication, a few lines 12 times a second | I | 2 |

Acer's own light service can overwrite the colours (**?**).

### Controls

| Atlas Control | In Windows | Sure? | When |
|---|---|---|---|
| Predator button | See [below](#the-predator-button) | V / ? | 1 |
| Back buttons M1 and M2 in games | **Built,** in the controller's working memory. Not together with [shortcuts](#desktop-mode) | V: read back, ?: in games | 1 |
| D-pad, A, B, X, Y, LB, RB and stick presses work as another button | **Built,** the same way. The controller has a table for it | I: same layout as M1, ?: in games | 1 |
| Sticks and triggers: dead zone, full from | **Built,** the same way | V: read back, ?: in games | 1 |
| View, Menu and the front buttons, and a tap and a hold with different jobs | **Different, large.** Needs a virtual controller and a driver that hides the real one. Steam Input, PredatorSense or Winhanced can do it | V: how WSGM does it | – |
| Vibration strength | **Built,** the same memory setting | V: read back | 1 |
| Softer vibration | **Different** | ? | 3 |
| Turn off the built-in controller | **Different.** No safe way known that also lets you turn it on again without touch | ? | 3 |

### Desktop mode

The wish: use the controller as mouse and keyboard, turn that on and off with M1 and M2, and open Windows' gamepad keyboard. **Possible**, with one choice to make about M1 and M2.

**Windows is getting its own.** Xbox Game Bar has a "Gamepad Cursor": left stick moves, right stick scrolls, A clicks. Reports disagree on who has it: [Insiders first](https://videocardz.com/newz/xbox-app-adds-gamepad-cursor-for-xbox-insiders-on-windows), [later 25H2 with Xbox mode](https://geekrewind.com/how-to-use-the-gamepad-cursor-in-xbox-mode-on-windows-11/). Try it first. What it doesn't seem to have: a shortcut on M1 and M2, your own buttons, and turning itself off in games.

**Buttons** (all can be changed):

| Button | Does | Button | Does |
|---|---|---|---|
| Right stick | Pointer | Left stick | Scroll |
| RT | Click and drag | LT | Right click |
| A | Enter | B | Escape |
| X | Keyboard | Y | Start menu |
| D-pad | Arrow keys | LB, RB | Change tab |

**Shortcuts:** M1 + M2 turns desktop mode on or off, M1 + RB opens the keyboard, M1 + LB changes the overlay level. PredatorSense already uses M1 and M2 with the D-pad, A, B, X and Y in this mode (**V**: M1 + X opened our keyboard and Windows' projection menu), so ours stay away from those. Desktop mode can also turn itself on in the desktop and off in games.

**Built on 26 December 2026:** M1 alone, M2 alone, both together, and each with 13 other buttons can do something of the user's choice: desktop mode, the keyboard, the next overlay level, open the panel, or a keyboard key such as Insert or Ctrl + C. And every button can work as a keyboard key or mouse button by itself. The controller sends those, with the numbers from PredatorSense's own file.

**M1 and M2 are either shortcuts or game buttons, not both:**

- The controller has a mode that Acer calls System Hotkeys. While M1 or M2 is held, the game gets **no** button presses, and our program gets all of them instead (**V**, measured by LibHandheld with firmware 1.05). That is just right for shortcuts: M1 + RB does nothing in the game.
- In that mode the game can't use M1 and M2 (**V**). If they are set to A or a stick press, the shortcuts are off, and desktop mode is turned on from the panel instead.
- One detail to test: a left stick press didn't show up while M1 or M2 was held.

**The gamepad keyboard** is a layout of Windows' touch keyboard. X deletes and Y makes a space ([report](https://www.thurrott.com/windows/311719/windows-11-dev-channel-on-screen-keyboard-optimized-gamepad-use)).

| Question | Answer | Sure? |
|---|---|---|
| Can we open the touch keyboard? | Yes. WSGM does it with a call inside Windows that Microsoft hasn't documented, so an update can break it | V: how WSGM does it |
| Does it open with the *gamepad* layout? | Not known. Maybe it must be chosen once in the keyboard's settings | ? |
| Does it type in every program? | It needs a text field first. Not in exclusive fullscreen | I |

If the gamepad layout can't be opened directly, the panel gets its own small keyboard. The old on-screen keyboard (`osk`) is not used.

**Problems to solve:**

- **Pressing twice.** The Start menu, Settings and the gamepad keyboard read the controller themselves. If desktop mode also sends Enter for A, one press counts twice (**I**). Desktop mode therefore pauses while the keyboard is open. Hiding the controller from Windows would need an extra driver.
- **Steam's desktop layout** does the same job. Only one of the two may be on.
- **Programs run as administrator** refuse clicks from normal programs (**V**, [Microsoft](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput)). Permission windows (UAC) and the lock screen will need touch.
- **In games:** always off unless you turn it on. A program that moves the mouse can look like cheating to anti-cheat.

### Other controllers

The wish: everything can also be controlled with an external controller. **Rule: nothing in the panel may need the Atlas's own buttons, touch or a mouse.**

| | Sure? |
|---|---|
| Xbox controllers move through the panel | I |
| PlayStation, Switch and others, through Microsoft's GameInput | ?: test each |
| Opening the panel without a Predator button: hold View + Menu for a second. Can be changed | I |
| Hearing that shortcut while a game is in front. GameInput has an option for it | V: exists, ?: here |
| Desktop mode and the keyboard | As above, but no M1 and M2 |
| A keyboard shortcut as well | V |

- **The game sees the shortcut too.** Only the Atlas's M1 and M2 can hide presses from the game. That is why it must be held, and why it can be changed.
- The Xbox button is left alone, since Windows and Steam use it.
- The controller that opened the panel is the one that controls it, and the hints at the bottom change to its buttons.
- The panel opens on the screen where the game is, also on a TV.

### Windows settings

The wish: Bluetooth, Wi-Fi and the rest, in the panel, **without going to Windows' own screens.** Only accounts, language and printers still open in Windows.

| Setting | How | Sure? | When |
|---|---|---|---|
| Wi-Fi and Bluetooth on or off | [Official function](https://learn.microsoft.com/en-us/uwp/api/windows.devices.radios.radio). Windows may ask for permission once | V: exists | 1 |
| Choose a Wi-Fi network, type the password | **Built,** with [Windows' own functions](https://learn.microsoft.com/en-us/windows/win32/nativewifi/wi-fi-access-location-changes) and keys in the panel. Windows hides the networks while **location** is off, so the page asks to turn it on. Networks with a work account are not possible | V: hidden on the device | 2 |
| Pair and remove Bluetooth devices | **Built,** with the official functions. Paired devices connect by themselves; there is no button for it | I | 2 |
| Volume and microphone | Official functions | I | 1 |
| Where the sound comes from | No official function known. Other programs use a hidden one | I | 2 |
| Flight mode | **Built.** No official function known, so the panel turns Wi-Fi and Bluetooth off together | I | 2 |
| CPU boost | **Built,** on or off. Off held two busy cores at 1.8 GHz instead of 4.3. A cap like on Linux doesn't work: Windows' limit in MHz changed nothing for the fast cores, and its limit in percent also turns the boost off | V: measured on the device | 1 |
| Filtering, MSAA, tessellation, contrast | **Not offered** by Intel's driver on this device. Only CMAA and sharpness are | V: asked the driver | – |
| HDR | Official function | I | 2 |
| Sleep, restart, shut down, hibernate after sleep | Official functions | I | 1 |
| Size of text and apps | **Built.** The way Windows Settings does it, which Microsoft has not documented | I | 2 |
| Night light | **Built,** our own: the same colours as the picture preset, with less blue. Windows has no function for its own | I | 2 |
| Windows Update | **Built,** with the [official functions](https://learn.microsoft.com/en-us/windows/win32/wua_sdk/portal-client). No drivers, no previews, and never a restart by itself | I | 2 |
| Apps that start with Windows | **Built.** Written down the same way as Task Manager does it | I | 2 |
| Screen off, sleep, dark mode, time zone | **Built** | I | 2 |
| Accounts, language, printers | [Opens the page](https://learn.microsoft.com/en-us/windows/apps/develop/launch/launch-settings) in Windows Settings. Desktop mode then controls it | V | 1 |

- **Don't lock yourself out.** Turning off Bluetooth while the controller uses it asks first, and turns it on again after 15 seconds without an answer.
- **Wi-Fi passwords** go straight to Windows. We never save or log them.
- **Location** is turned on only when the user presses Allow. How it was is written down, and Back to stock puts it back.
- The rest are ordinary settings of Windows. They stay without Atlas Control, and Back to stock leaves them.

### OptiScaler and XeSS

| Atlas Control | In Windows | Sure? | When |
|---|---|---|---|
| Add OptiScaler to a game | **Simpler,** it is made for Windows and no Proton is needed. Finding games and keeping original files works as before. Refuse games with anti-cheat | I | 2 |
| Frame generation 2x to 4x | **Different.** Same settings, but every combination must be tried again | ? | 2 |
| Change settings while you play | **Leave out.** It puts a helper in the game | – | – |
| XeSS XMX driver | **Not applicable.** Intel's Windows driver has this | I | – |
| XeSS badge and collection in Steam | **Not applicable** (Decky). The panel can say if a game has XeSS | I | 2 |

### System

| Atlas Control | In Windows | Sure? | When |
|---|---|---|---|
| Hibernate after sleep | **Already in Windows.** The panel only shows and changes the setting (`powercfg`) | V | 2 |
| Wake with Bluetooth controller | Depends on Windows and Modern Standby | ? | 3 |
| Clock and sound fixes after sleep | **Not applicable**, Linux problems | I | – |
| Updates inside the app | **Different.** Signed installer from GitHub, old version kept | I | 1: notice, 2: install |
| Feedback and system check | **Likely the same** | I | 1 |

**Dual boot:** never start Linux and write to the Windows disk while Windows is hibernated, and never the other way round. The hibernation setting must say this.

## The Predator button

Measured by LibHandheld on a real Atlas 8 in Windows:

| Press | What the hardware sends |
|---|---|
| Short press, right | Its own HID report (usage page `0088`, `37 81 FF`, then `37 00 00`). Also there with Acer's software off (**V**) |
| Hold, right | The key **F22**, from a small keyboard inside the controller (**V**) |
| Short press, left | Its own HID report. With Acer's software running, Win+G follows (**V**) |

With all of Acer's software off, PredatorSense no longer opens (**V**).

**What opens it**, found on an Atlas 8 on 26 December 2026 (PredatorSense 1.0.1563.0, **V**): each short press makes `PredatorHandheldLauncher.exe` run, and that shows or hides PredatorSense. The left button runs the same program with `/launch-widget`. The only Acer program found with this path in it is `AcerHardwareService.exe`, so that most likely starts it. The path is fixed in the program, and that service has other jobs too, such as sound modes, so turning the service off is too much. The best place to step in is the launcher, and only when it runs without extra words. View + Menu does not start it.

**Solved:** a switch in the app makes Windows run our small helper in place of the launcher. It skips the short press while Atlas Control runs, and passes on everything else. On a real Atlas 8 the Predator button then opens only our panel (**V**). See [TESTING.md](TESTING.md#only-one-panel).

Three steps, from safest:

1. **Hold to open.** Listen for F22 and change nothing. A short press still opens PredatorSense. Possible catch: Windows may not let a background program take the focus after a HID report, while a registered hotkey is a clean way (**I**).
2. **Press to open.** Find the one Acer part that opens PredatorSense and turn off only that. Write down its old state first, and offer it as a choice that can be undone.
3. **Full takeover,** as in WSGM. Only if step 2 fails, and only if the user asks for it.

If step 2 fails, "press the Predator button" becomes "hold the Predator button". That changes the promise, so it must be known before anybody builds the rest.

## How it could be built

| | A. Own window + service | B. Xbox Game Bar widget | C. Add it to WSGM |
|---|---|---|---|
| Looks as we want | Yes | Limited to Game Bar | A sheet from the top, their design |
| Over games | Borderless: yes. Exclusive fullscreen: probably not | Made for it; limits not checked | As A |
| Opens with one press | Yes | Opens Game Bar first; opening our widget directly is **?** | Yes |
| Extra | Focus and controller are our work | Older UWP technology, still needs a service | GPL-3.0, much larger program |

**Recommendation: A.** Look at C seriously if few people answer the post: helping an existing project may give Atlas owners more, sooner.

```
Panel (normal user)  ──  named pipe  ──  Service (administrator)
Avalonia, no hardware access             power, fans, lights, limits, undo log
                                         HID + WMI, no driver of our own
```

- **Panel:** C# with [Avalonia](https://avaloniaui.net/), our own look close to Windows 11. We first planned WinUI 3, but Avalonia can also be built, run and tested on a Mac or Linux, so most work needs no Windows device. The panel stays loaded, so it opens at once. That costs memory all the time, and low memory use is a goal: every Windows build measures it. On the Atlas 8 it uses about 114 MB right after the start, drawn by the CPU. Drawn with the graphics card it was about 220 MB, because that loads Intel's driver into the app. Moving around with a controller is our own code.
- **Reading needs no service:** on an Atlas 8 with BIOS 1.05 a normal program can read the power mode, watt limits, fan speeds, CPU temperature and charge limit (**V**). Setting the mode and the charge limit uses the same channel, and the app does it that way, limited to BIOS 1.03 and 1.05 (**V**: a user changed both on the device). Our own watts go into the firmware's Manual mode the same way (**I** until tried).
- **Service:** needed because the fan interface refused normal users (**V**). It accepts only a short list of commands with checked ranges, only from the signed-in user, never "write these bytes".
- **Hardware code:** start from [LibHandheld](https://github.com/KillerPixelCrew/LibHandheld) (MIT, .NET), with credit. It knows this exact model and restores settings. Don't copy code from WSGM (GPL-3.0) unless this project is GPL too.
- **No kernel driver of our own.** Windows only loads new ones [signed by Microsoft](https://learn.microsoft.com/en-us/windows-hardware/drivers/install/kernel-mode-code-signing-requirements--windows-vista-and-later-). If something needs low-level access later, [PawnIO](https://pawnio.eu/) is signed; ask before installing it. Never ask people to turn off Memory Integrity or other Windows protection.
- **No `uiAccess`.** Microsoft says it [should not be used](https://learn.microsoft.com/en-us/windows/win32/winauto/uiauto-securityoverview) just to be above other windows.
- **Signing:** needed from the first public test, or SmartScreen blocks hard. Azure Artifact Signing takes private persons only from the USA and Canada. Elsewhere: a certificate for about $150 to 300 a year, or SignPath Foundation, free for open source projects that qualify ([Microsoft](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options)). New files can still give warnings at first.

## Rules it must follow

1. **Look before writing.** Exact model, known firmware and expected device layout, or no writing at all.
2. **Read back** after every write, and say so when a value can't be read.
3. **Undo log:** save the original before the first change.
4. **Fans go back to automatic** if the panel, the service or the curve stops, and before sleep. On Linux a small driver does this if the program dies. In Windows the service does it if the app dies, and Windows starts the service again if that dies (**I** until tried on the device).
5. **Never write the controller's ROM**, only its working memory.
6. **Nothing inside games, except the FPS limit.** RTSS puts a file of its own into programs, and only while the user has a limit on. It stays out of known online games and of games where the panel finds anti-cheat. Otherwise no injection, no hooks. OptiScaler is the only thing that touches game files, and only when asked. It uses the same note in the game as Atlas Control for Linux, because both can share a drive. The files Linux adds for Wine (`cabinet.dll`) are never added here.
7. **No Acer or Predator logos.** "Unofficial" in the app and the installer.

## Risks

| Risk | What we do |
|---|---|
| PredatorSense, Winhanced, WSGM or Handheld Companion writes at the same time | Look for them at start. If another one is in charge, only show values |
| An update from Acer changes the protocol. Controller firmware 1.05 already broke a check in LibHandheld | Unknown version means read only, and the panel says so |
| Exclusive fullscreen | Say it once, and suggest borderless |
| A game running as administrator | Test if panel and focus still work |
| Anti-cheat | No injection. An open window should be fine, but nobody can promise it |
| The controller doesn't reach the panel because of Steam | Test early. Touch always works |
| Power modes have different numbers in our Linux code and in Acer's app | Measure each number before naming it |
| Time: two systems to support for one device | Decide after the community has answered |

## Plan

### 0. Ask

Post [`REDDIT.md`](REDDIT.md). Try Winhanced for a few days and write down what is still missing. **Stop here if it is good enough.**

### 1. Look only, on a real Atlas in Windows

Changes nothing. For you to run later. In PowerShell as administrator:

```powershell
Get-CimInstance Win32_ComputerSystem | Select-Object Manufacturer, Model
Get-CimInstance Win32_BIOS | Select-Object SMBIOSBIOSVersion, ReleaseDate
```

```powershell
Get-PnpDevice -PresentOnly | Where-Object InstanceId -match 'VID_0502|1025174B|0CF2|VID_1025' | Select-Object Status, Class, FriendlyName
```

```powershell
Get-Service | Where-Object Name -match 'AASHH|Acer|ALS|AFZ|UEIP' | Select-Object Name, Status, StartType
```

```powershell
Get-CimClass -Namespace root/WMI -ClassName AcerGamingFunction | Select-Object -ExpandProperty CimClassMethods | Select-Object Name
```

```powershell
powercfg /a
```

Then by hand:

- [ ] What does each button open: left short, left hold, right short, right hold? In the desktop, in a game and in Xbox mode?
- [ ] Which games use exclusive fullscreen? Does any other overlay show over them?
- [ ] Do the first two commands match what LibHandheld expects?

### 2. Five small experiments

1. **Button:** a small program that only writes down HID reports and F22. Then find what opens PredatorSense, by stopping one Acer service at a time and starting it again.
2. **Window:** an empty panel that slides in from the right over a darkened screen. Is the movement smooth over a heavy game, and what does it do to the frame rate and VRR? Does it get focus? Can the controller move in it, with and without Steam? Does the game stay quiet and come back? Try borderless, exclusive fullscreen and a game run as administrator.

3. **Overlay:** PresentMon's numbers in a see-through window. Which values does the Atlas give, and what does it cost in FPS, delay, VRR and battery?
4. **Desktop mode:** M1 + M2 in the System Hotkeys mode, a pointer on the right stick, and the touch keyboard. Does the gamepad layout come up? Does anything get pressed twice? Try the same with an external controller, in the desktop and in a game.
5. **Graphics:** ask Intel's library what it supports here. Only reading.

**Continue only if** the button opens the panel reliably, the controller works in it, and the game comes back.

### 3. First version

Power modes and custom limits, automatic fans, charge limit, lights, live values, brightness and refresh rate, the list of Windows services (only looking), Wi-Fi and Bluetooth on or off, volume, links to Windows Settings, other controllers, system check, "Back to stock". One Atlas, then a few testers.

### 4. Later

First the performance overlay, desktop mode and the graphics settings, since they were asked for. Then turning services off, fan curve with its guard, own settings for each game, Ambilight, back buttons, vibration, picture, OptiScaler, hibernation, updates.

## Back to stock

- **App settings, Put back:** restores power mode, limits, fans, lights, charge limit, buttons, graphics settings, Windows services and every Acer part that was changed, from the undo log. Shows what could not be restored.
- **Uninstalling** does the same first.
- **If the app doesn't start:** a separate small program in the Start menu does it.
- **If all else fails:** restart, which should clear the controller's working memory (**I**), and reinstall PredatorSense from Acer's support page.

## Still open

1. Does the switch for the Predator button survive updates of PredatorSense and Windows?
2. Can the panel take focus from a game every time?
3. Does the controller reach the panel while Steam runs?
4. Do Acer's services overwrite our power, fan and light settings, and how fast?
5. How long do power limits hold in a real game?
6. Does Acer treat any of this as a warranty problem?
7. Does anybody want it, now that Winhanced exists?
8. Which of Intel's settings does the Atlas's graphics support, and which values does PresentMon give?
9. What does an overlay window do to delay and VRR?
10. Can the gamepad keyboard be opened directly?
11. Does Game Bar's own gamepad cursor make desktop mode unnecessary?
12. The panel grows with every wish. Is it still small, and still light on memory?

## Sources

- Our Linux plugin: [Atlas Control](https://github.com/SafetZahirovic/atlas-control)
- LibHandheld, version `c7ad549`: [notes on the Atlas 8](https://github.com/KillerPixelCrew/LibHandheld/blob/c7ad549/src/LibHandheld/Families/Acer/PROVENANCE.md), [buttons](https://github.com/KillerPixelCrew/LibHandheld/blob/c7ad549/src/LibHandheld/Families/Acer/OEM_INPUT_AND_DISABLE.md), [power and fans](https://github.com/KillerPixelCrew/LibHandheld/blob/c7ad549/src/LibHandheld/Families/Acer/POWER_FAN_PROTOCOL.md)
- WSGM, version `3fca5e4`: [overlay and input](https://github.com/KillerPixelCrew/WSGM/blob/3fca5e4/docs/overlay-and-input.md), [Steam Input](https://github.com/KillerPixelCrew/WSGM/blob/3fca5e4/docs/steam-input.md)
- Intel's library: [public header](https://github.com/intel/drivers.gpu.control-library/blob/master/include/igcl_api.h), [license](https://github.com/intel/drivers.gpu.control-library/blob/master/License.txt)
- PresentMon: [service](https://github.com/GameTechDev/PresentMon/blob/main/README-Service.md), [values](https://github.com/GameTechDev/PresentMon/blob/main/README-CaptureApplication.md)
- Desktop mode: [WSGM and Steam Input](https://github.com/KillerPixelCrew/WSGM/blob/3fca5e4/docs/steam-input.md)
- MangoHud: [the four levels](https://github.com/flightlessmango/MangoHud/blob/master/src/overlay_params.cpp)
- Intel: [Graphics Control Library](https://intel.github.io/drivers.gpu.control-library/Control/INTRO.html)
- Microsoft: [Game Bar widgets](https://learn.microsoft.com/en-us/gaming/game-bar/overview), [powercfg](https://learn.microsoft.com/en-us/windows-hardware/design/device-experiences/powercfg-command-line-options)
- The left and right button in PredatorSense: a search summary of [Tom's Hardware's review](https://www.tomshardware.com/video-games/handheld-gaming/acer-predator-atlas-8-review-the-best-priced-arc-g3-extreme-handheld-yet-but-still-pricey). The page itself could not be read, so check this on the device
