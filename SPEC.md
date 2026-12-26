# Atlas Control for Windows: concept

Status: idea only, 26 December 2026. Nothing is built, and nothing here was tried by us on an Atlas in Windows.

## Can it be done?

**Yes, with conditions.** A panel on the right that opens with the Predator button, and controls power, fans, lights and the charge limit, is possible in normal Windows 11. Two other projects already control this hardware in Windows, and one of them has published how.

The conditions:

1. **The Predator button must be tested first.** Its press can be read without Acer's software. What is not known is how to stop PredatorSense from opening too, without turning off more of Acer's software than needed.
2. **It can't be on top of everything.** It works over the desktop and borderless games. A game in true exclusive fullscreen will probably minimise while the panel is open.
3. **Not every feature should come along.** Some are already in Windows, some only make sense on Linux, and remapping every button would need extra drivers.
4. **Only one program may control the hardware at a time.**

**Before building: the gap is small.** [Winhanced](https://www.winhanced.com/faq) 1.0 came out on 30 November 2026. It is free, has an in-game overlay, and lists full support for the Atlas 8: power, fans, charge limit, lighting and all buttons. [WSGM](https://github.com/KillerPixelCrew/WSGM) (open source) supports it too. Both are large programs with a game library or a Steam mode. What is left for us is a *small* panel that keeps Windows and PredatorSense as they are. Ask people if they want that before writing code.

## What "replace PredatorSense" means here

The wish was to replace PredatorSense and also keep the normal Windows 11 experience. This spec reads that as:

> Windows stays as it is. PredatorSense stays installed and can be restored. The new panel is what the Predator button opens.

**Alternative: full replacement.** Turn off all of Acer's services and apps, as WSGM's Full mode does. That gives the fewest conflicts, but there are good reasons not to start there:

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
- **Exception:** while you change the brightness or the picture, the dark part goes away, or you couldn't see what you are changing.
- **Tabs:** Power, Screen, Lights, Controls, OptiScaler, System, as in the Linux plugin.
- **Controller:** LB and RB change tab, D-pad or left stick moves, A selects, B goes back. A white frame shows where you are.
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
| Fans: automatic, quiet, balance | **Different.** The firmware's own fan setting follows the power mode. Ours are separate | V | 1: automatic |
| Own fan curve | **Different, and easier than on Linux:** through Windows' WMI, no driver of our own. Needs administrator rights. Must be sent again every second, and the firmware did not step in at 95 °C in their test, so our own protection must be solid | V | 2 |
| CPU boost on, capped, off | **Different.** Windows power plan settings. The three levels need new measurements | I | 2 |
| Battery charge limit, 60 to 95 % | **Likely the same**, same command. Writing is measured; that charging really stops there is not | V / ? | 1 |
| Temperatures and power use | **Different.** Fan speed from the power controller. Some values may need the PawnIO driver | I | 1, as far as possible without a driver |
| Own settings for each game | **Different.** Follow the program in front instead of Steam | I | 2 |
| Ultra quiet in Steam's menus | **Different.** Could be "quiet when no game is in front" | I | 3 |
| Freeze the game | Risky with anti-cheat, and no official way found | ? | – |
| Download with screen off | **Different.** On this device, turning the screen off can start Modern Standby | V / ? | 3 |
| Watts in Steam's overlay | **Not applicable** (MangoHud). PredatorSense's widget shows FPS and battery | – | – |

### Screen

| Atlas Control | In Windows | Sure? | When |
|---|---|---|---|
| Brightness, resolution, refresh rate | **Already in Windows.** Only shortcuts here | I | 1 |
| Games follow a TV or monitor | **Linux only** (gamescope). Windows changes the desktop itself | I | – |
| Other power mode when docked | **Likely the same**, detected by Windows | I | 2 |
| Picture: contrast, vibrancy, warmth | **Different.** Intel's graphics library has colour functions. Night light and HDR may conflict | V: exists, ?: here | 2 |
| VRR on and off | **Different.** Windows setting and Intel's library | V: exists, ?: here | 2 |
| VRR from 28 Hz | **Different.** Exists for Windows in [Atlas8Tweaks](https://github.com/KillerPixelCrew/Atlas8Tweaks) and WSGM. Changes what Windows knows about the screen, needs a restart and private driver calls. Link to theirs first | V | 3 |
| VRR through a dock | **Already in Windows**, if dock and screen can do it | ? | – |
| New: frame rate limit | Intel's library has one | V: exists, ?: here | 2 |

### Lights

| Atlas Control | In Windows | Sure? | When |
|---|---|---|---|
| Effects, colours, brightness | **Likely the same.** Controller's working memory over HID (`0502:F901`) | V: colours, I: all effects | 1 |
| Back light (logo) | **Likely the same** (`0CF2:5130`). Steady colours worked; other effects not measured | V / ? | 1 |
| Ambilight | **Different.** Windows screen capture instead of PipeWire. Protected video will be black. Power use unknown | I | 2 |

Acer's own light service can overwrite the colours (**?**).

### Controls

| Atlas Control | In Windows | Sure? | When |
|---|---|---|---|
| Predator button | See [below](#the-predator-button) | V / ? | 1 |
| Back buttons M1 and M2 | **Likely possible** in the controller's working memory | V: read back, ?: in games | 2 |
| All other buttons, tap and hold | **Different, large.** Needs a virtual controller and a driver that hides the real one. Steam Input, PredatorSense or Winhanced can do it | V: how WSGM does it | – |
| Vibration strength | **Likely the same** memory setting | I | 2 |
| Softer vibration | **Different** | ? | 3 |
| Turn off the built-in controller | **Different.** No safe way known that also lets you turn it on again without touch | ? | 3 |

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

With all of Acer's software off, PredatorSense no longer opens (**V**). *Which part* opens it is not known (**?**).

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
WinUI 3, no hardware access              power, fans, lights, limits, undo log
                                         HID + WMI, no driver of our own
```

- **Panel:** C# with WinUI 3 for the Windows 11 look. Stays loaded, so it opens at once. That costs memory all the time, and low memory use is a goal: measure panel and service in the first experiment, and choose the framework by that. Moving around with a controller is our own code. If WinUI 3 is too slow or heavy, use WPF.
- **Service:** needed because the fan interface refused normal users (**V**). It accepts only a short list of commands with checked ranges, only from the signed-in user, never "write these bytes".
- **Hardware code:** start from [LibHandheld](https://github.com/KillerPixelCrew/LibHandheld) (MIT, .NET), with credit. It knows this exact model and restores settings. Don't copy code from WSGM (GPL-3.0) unless this project is GPL too.
- **No kernel driver of our own.** Windows only loads new ones [signed by Microsoft](https://learn.microsoft.com/en-us/windows-hardware/drivers/install/kernel-mode-code-signing-requirements--windows-vista-and-later-). If something needs low-level access later, [PawnIO](https://pawnio.eu/) is signed; ask before installing it. Never ask people to turn off Memory Integrity or other Windows protection.
- **No `uiAccess`.** Microsoft says it [should not be used](https://learn.microsoft.com/en-us/windows/win32/winauto/uiauto-securityoverview) just to be above other windows.
- **Signing:** needed from the first public test, or SmartScreen blocks hard. Azure Artifact Signing takes private persons only from the USA and Canada. Elsewhere: a certificate for about $150 to 300 a year, or SignPath Foundation, free for open source projects that qualify ([Microsoft](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options)). New files can still give warnings at first.

## Rules it must follow

1. **Look before writing.** Exact model, known firmware and expected device layout, or no writing at all.
2. **Read back** after every write, and say so when a value can't be read.
3. **Undo log:** save the original before the first change.
4. **Fans go back to automatic** if the panel, the service or the curve stops, and before sleep. The risk is higher than on Linux: there, a small driver does this if the program dies. In Windows a second, independent guard is needed, or no curve.
5. **Never write the controller's ROM**, only its working memory.
6. **Nothing inside games.** No injection, no hooks. OptiScaler is the only thing that touches game files, and only when asked.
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

### 2. Two small experiments

1. **Button:** a small program that only writes down HID reports and F22. Then find what opens PredatorSense, by stopping one Acer service at a time and starting it again.
2. **Window:** an empty panel that slides in from the right over a darkened screen. Is the movement smooth over a heavy game, and what does it do to the frame rate and VRR? Does it get focus? Can the controller move in it, with and without Steam? Does the game stay quiet and come back? Try borderless, exclusive fullscreen and a game run as administrator.

**Continue only if** the button opens the panel reliably, the controller works in it, and the game comes back.

### 3. First version

Power modes and custom limits, automatic fans, charge limit, lights, live values, brightness and refresh rate, system check, "Back to stock". One Atlas, then a few testers.

### 4. Later

Fan curve with its guard, own settings for each game, Ambilight, back buttons, vibration, picture, OptiScaler, hibernation, updates.

## Back to stock

- **System, Put back:** restores power mode, limits, fans, lights, charge limit, buttons and every Acer part that was changed, from the undo log. Shows what could not be restored.
- **Uninstalling** does the same first.
- **If the app doesn't start:** a separate small program in the Start menu does it.
- **If all else fails:** restart, which should clear the controller's working memory (**I**), and reinstall PredatorSense from Acer's support page.

## Still open

1. What opens PredatorSense, and can only that be turned off?
2. Can the panel take focus from a game every time?
3. Does the controller reach the panel while Steam runs?
4. Do Acer's services overwrite our power, fan and light settings, and how fast?
5. How long do power limits hold in a real game?
6. Does Acer treat any of this as a warranty problem?
7. Does anybody want it, now that Winhanced exists?

## Sources

- Our Linux plugin: [Atlas Control](https://github.com/SafetZahirovic/atlas-control)
- LibHandheld, version `c7ad549`: [notes on the Atlas 8](https://github.com/KillerPixelCrew/LibHandheld/blob/c7ad549/src/LibHandheld/Families/Acer/PROVENANCE.md), [buttons](https://github.com/KillerPixelCrew/LibHandheld/blob/c7ad549/src/LibHandheld/Families/Acer/OEM_INPUT_AND_DISABLE.md), [power and fans](https://github.com/KillerPixelCrew/LibHandheld/blob/c7ad549/src/LibHandheld/Families/Acer/POWER_FAN_PROTOCOL.md)
- WSGM, version `3fca5e4`: [overlay and input](https://github.com/KillerPixelCrew/WSGM/blob/3fca5e4/docs/overlay-and-input.md), [Steam Input](https://github.com/KillerPixelCrew/WSGM/blob/3fca5e4/docs/steam-input.md)
- Intel: [Graphics Control Library](https://intel.github.io/drivers.gpu.control-library/Control/INTRO.html)
- Microsoft: [Game Bar widgets](https://learn.microsoft.com/en-us/gaming/game-bar/overview), [powercfg](https://learn.microsoft.com/en-us/windows-hardware/design/device-experiences/powercfg-command-line-options)
- The left and right button in PredatorSense: a search summary of [Tom's Hardware's review](https://www.tomshardware.com/video-games/handheld-gaming/acer-predator-atlas-8-review-the-best-priced-arc-g3-extreme-handheld-yet-but-still-pricey). The page itself could not be read, so check this on the device
