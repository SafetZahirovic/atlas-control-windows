# First test on the Atlas 8

**This build can change these things on the device, when you choose them: the power mode with its watts, the charge limit, the speed of the fans, the lights, and the controller's buttons, vibration, sticks and triggers.** All except the back light are read back, and power and fans only change on a BIOS we know (1.03 and 1.05). It turns none of Windows' own services off. Desktop mode does move the mouse and press keys, but only while you have it on. One switch, off by default, changes a Windows setting: see [below](#only-one-panel).

## Before you start

1. Unpack the whole ZIP, then start `AtlasControl.exe`. The app isn't signed, so Windows may warn about it. It asks for no administrator rights.
2. Close other handheld tools, like Winhanced or Handheld Companion. Keep PredatorSense.
3. Under **Controls > M1 and M2**, turn on **Use them as shortcuts**. PredatorSense isn't needed for it.

## What to try

| # | Do this | It should | Why we ask |
|---|---|---|---|
| 1 | Press the **Predator button** on the desktop | Open the panel. Again: close it | PredatorSense opens too, until you turn on [the switch](#only-one-panel) |
| 2 | **Hold** the Predator button | Open the panel | Something else may already use this key |
| 3 | Hold **View + Menu** for one second | Open the panel | This is the way in for other controllers |
| 4 | Move around with the D-pad, A, B, LB, RB and Y | Move the white frame | See if the Xbox bar or Steam reacts too |
| 5 | Open the panel over a game, in **borderless** and then in **fullscreen** | Slide in over the game, and give the game back when it closes | See if the game minimises, or still reacts to the buttons |
| 6 | Press **M1 + M2** | Say that desktop mode is on. Again: off | Our most uncertain shortcut |
| 7 | With desktop mode on: right stick, left stick, RT, LT, A, B | Move, scroll, click, right click, Enter, Escape | See if the speed feels right |
| 7a | In Xbox mode, leave Xbox or Edge in front, close the panel, turn on desktop mode with M1 + M2 and release both. Repeat 7, then turn desktop mode off. | The pointer moves visibly without opening the panel. It stops responding to the stick when desktop mode is off. | If it fails, check the desktop mode lines in the report for Atlas HID, stick movement and pointer position. |
| 8 | Press **M1 + RB**, or X in desktop mode | Open Windows' touch keyboard | See if it is the gamepad layout |
| 9 | Do 3 and 4 with **another controller** | Work the same | |
| 10 | Sleep and wake, then do 1, 3 and 6 again | Still work | |
| 11 | Under **Power**, choose each mode, then **Custom** with your own watts. Play something heavy | **They may use** shows the new watts. **CPU and graphics use now** stays near them after a minute | Are the fans louder than before? The device uses the fans of its Manual mode with these |
| 12 | Under **Power → Fans**, choose **Turn on**, then **Balance (fastest)**, then **Automatic** | The fans get faster within 10 seconds, and quieter again (not in Turbo, which uses Balance) | Does a game stutter while the fans are not on Automatic? |
| 13 | With **Balance (fastest)** on, end Atlas Control in Task Manager | The fans go back within seconds | |
| 14 | With **Balance (fastest)** on, sleep and wake | Automatic while it sleeps, **Cool** again after | |
| 15 | Change the **charge limit**, then set it back | Show the new limit, also after closing the panel | |
| 16 | Turn on **Controls → PredatorSense → Use Atlas Control without it**, then do 1, 3, 6, 11 and 12 again | All work, and the normal controller too | Do the lights stay? |
| 17 | Restart | The app is there, and the power mode, charge limit, M1 and M2 are as before | |
| 18 | Turn PredatorSense on again | It opens and works | |
| 19 | Look at **Windows → Windows services** | Show the list, with memory | |

**App settings (Y) → What the buttons send** shows right away what arrives.

## Only one panel

**Controls → PredatorSense → Predator button opens only Atlas Control** keeps PredatorSense closed when you press the Predator button. Windows asks for administrator rights.

- Windows then runs a small helper from `C:\Program Files\AtlasControl` in place of Acer's launcher. The helper skips the short press, but only while Atlas Control runs. Everything else, like the left button, goes on to Acer's launcher.
- While PredatorSense is turned off, or not installed, the left button opens Game Bar, and closes it again. Atlas Control does that with Windows + G. If the panel is open, it closes first.
- Acer's files and services don't change, and PredatorSense still opens from the Start menu.
- Some malware uses the same Windows setting ("Image File Execution Options"), so a virus scanner may warn about it.
- The same switch turns it off and removes the helper.

## When you are done

1. Open the app settings (Y), and choose **Save**. The report goes to your Documents folder, and nothing is sent. It has your model, BIOS, Windows version, names of some programs, and which buttons were pressed. Read it before you share it.
2. Choose **Exit**. The app starts by itself only with **Start with Windows** on. To remove it, first turn off the switch below and choose **Remove** next to **Fan control** in the app settings (Y), then delete the folder.
3. Before that, turn **Use them as shortcuts** off, and PredatorSense on, if you want them back.

## Power modes

The modes are those of the Linux version: 12, 15, 20, 25 and 30 W (40 W while charging), or your own from 8 to 40 W, with short bursts up to 65 W. The watts go into the device's **Manual** mode, so PredatorSense shows Manual.

- The app keeps your mode while it runs: after sleep, and when you plug in the charger.
- If you choose a mode in PredatorSense, the app lets go and leaves that one.
- **Exit Atlas Control** puts back the mode and the Manual watts from before. Ending it in Task Manager doesn't.
- The device itself names 10 W as the lowest steady limit. 8 W was accepted by another project's test.

## Fans

Until you choose **Turn on**, nothing here changes. Then Windows asks for administrator rights, and the app adds:

- `C:\Program Files\AtlasControl\AtlasControl.Fans.exe`, and a Windows service, **Atlas Control fans**, that starts it. It isn't a driver.
- The service runs only while you use own fan speeds. Without that it stops after 20 seconds.
- It uses the same functions of the firmware as PredatorSense, and only two of them: automatic or manual, and the speed.

| | Up to 30 °C | 40 °C | 50 °C | 60 °C | 70 °C | 80 °C | 90 °C | 95 °C |
|---|---|---|---|---|---|---|---|---|
| Quiet | 15 % | 15 % | 30 % | 50 % | 63 % | 64 % | 80 % | 100 % |
| Balance (fastest) | 15 % | 20 % | 40 % | 65 % | 79 % | 80 % | 90 % | 100 % |
| Own, at the start | 30 % | 30 % | 35 % | 45 % | 60 % | 75 % | 100 % | 100 % |
| The least you can choose | 15 % | 15 % | 15 % | 15 % | 25 % | 30 % | 80 % | 100 % |

**Automatic** is the same as in Linux: Quiet in every power mode, except Turbo, which uses Balance. Without a power mode chosen here, the device decides. Quiet and Balance follow what the device's own modes do under load. When it is cool, the device stops its fans, and here they turn slowly.

For your own curve, drag a point, or choose it with A, move it with up and down, and press A again.

The device decides again:

- when you close the app, or choose Automatic without a power mode
- within 5 seconds when the app stops answering
- before sleep, when the screen goes off, and when Windows shuts down
- when the temperature can't be read, or both fans stand still
- when another program, like PredatorSense, chooses something else. Fans that something left on manual before, like Linux, are put back to automatic first, and then taken over
- after a crash of the service itself: Windows starts it again, and it first gives the fans back

**App settings (Y) → Fan control → Remove** deletes the service and its file.

## Without PredatorSense

**Controls → PredatorSense → Use Atlas Control without it** asks for administrator rights, and then:

- writes down how each part was, stops it, and keeps it from starting: the services `AASHHSvc`, `AcerHandheld.Service`, `AcerLightingServiceHH`, `ALSSvc` and `AcerServiceSvc`, and the task `PredatorHandheldLauncher`
- closes PredatorSense
- sets up M1 and M2, and starts Atlas Control with Windows

Files, drivers, Acer Care Center and the Device Enabling service stay as they are. If one step fails, it puts everything back. The same switch turns it all on again, the way it was. Do that before you remove Atlas Control.

**What you can't do meanwhile:** get BIOS or controller updates through PredatorSense.

**A freshly installed Windows** needs none of Acer's software for the panel, the buttons, power modes, fans and the charge limit. This has not been tried yet.

## Pausing the game

**Controls → Pause the game while this is open** is off until you turn it on. Then the game behind the panel stops completely, so it can't react to the buttons, and goes on when you close the panel and let go of them. Nothing is put into the game, and there is no driver. If Atlas Control crashes, Windows lets the game go on.

- **Save in the game before the first try.** Some games may not like it.
- Leave out online games: open the panel over the game and turn off **Pause (its name)**.
- Never paused: some well-known online games, games with known anti-cheat in their folder, and games that run as administrator. The list can't know every one.
- Only games in the folders of Steam, Xbox, Epic and GOG are found, and other programs that fill the screen and read a controller. Browsers, video players and game streaming are left alone.

| Try | Should happen |
|---|---|
| Open the panel over a game, move around and press A | Picture and sound stop, and nothing happens in the game |
| Close with B | The game goes on, and doesn't get the B |
| Leave the panel open for a minute, then close it | The game goes on, with sound |
| The same with a borderless and a fullscreen game | The same |

## Lights

**Lights → Own lights** is off until you turn it on. Then the app saves how the rings were, and sets them the way you choose. Turning it off puts the rings back.

- Only the controller's working memory is changed. What is stored in it stays, so the lights are the old ones again after it loses power. The app sets yours again at the start and after sleep.
- **Exit Atlas Control** leaves the lights as they are.
- The back light can't be read, so it keeps its last colour when you turn own lights off.
- The effect numbers of the back light come from the [kbrgb](https://github.com/shwetankg07/kbrgb) project.

| Try | Should happen |
|---|---|
| Solid, with red, green and blue | Both rings and the back have that colour |
| Each ring by itself, left red and right blue | Left and right are not swapped |
| Every effect | It moves. The back joins in or is steady |
| Sleep and wake, and restart | Your lights come back within about 15 seconds |
| Turn own lights off | The rings are as before |

**Ambilight** reads the screen with Windows' own screen duplication, 12 times a second and only a few lines. Nothing goes into the game, and nothing is stored. Protected video is black.

| Try | Should happen |
|---|---|
| Choose Ambilight, then move a colourful window around | Each light follows its own part of the screen, softly |
| Play with it on and off, overlay level 2 | About the same FPS. **Not measured yet**, also not if VRR still works |
| Sleep and wake, and a restart | It goes on by itself within about 15 seconds |
| Choose another effect | It stops |

## OptiScaler

**Graphics → OptiScaler.** It is downloaded from its own page on GitHub, compared with a known checksum, and put into the folder of the game you choose. The game's own files are moved aside and put back when you remove it.

- Atlas Control for Linux keeps the same note in the game, so each can change or remove what the other added. The files that only Linux needs stay when you get the files again here.
- OptiPatcher and settings that change while you play are only in the version for Linux.
- FSR 4.1.2 only shows when its files are on this computer already.

| Try | Should happen |
|---|---|
| Choose a game that has it from Linux | Its version and settings show |
| Choose a game with anti-cheat, for example Arc Raiders | It is refused |
| Add it to a game with DLSS, start the game and turn DLSS on | Insert opens OptiScaler's menu, and it says XeSS |
| Change the render resolution, and start the game again | The menu shows the same |
| Remove it, and start the game | The game is as before |

## When a game crashes

The app keeps what happened in `%LOCALAPPDATA%\AtlasControl\events.txt`, also after a restart: when the panel opened, when a game was paused and went on, and which power mode was chosen. It has names of programs, but no accounts or networks, and nothing is sent. When it passes 512 KB, the next start begins a new one and keeps one older.

**26 December 2026, Onimusha: Way of the Sword demo with OptiScaler:** Intel's driver failed (LiveKernelEvent 141, page fault in DirectX 12 compute) about 5 seconds after a pause of 10 seconds in which the power went from 20 to 40 W. Four pauses of 10 seconds without a change of power were fine. The same fault came earlier that day, before the app could pause games. The cause is not known.

## Keyboard keys and shortcuts

- **Controls > Buttons**, a button, **Keyboard or mouse**: the controller sends that key itself, and the game doesn't get the button any more. It goes back by itself after 15 seconds unless you keep it.
- **Controls > M1 and M2**: alone, together, or with another button. The game gets nothing while M1 or M2 is held. This app sends the key, so it doesn't work in a program that runs as administrator.

| Try | Should happen |
|---|---|
| M2 alone as Insert, in a game with OptiScaler | Its menu opens, and closes with the next press |
| M1 + X as Ctrl + C, in a text | It copies |
| M1 + RB as Nothing | The keyboard doesn't open any more |
| Right stick press as F10, under Buttons | The game gets F10, and no stick press |

## FPS limit

**Graphics > FPS limit > Set up** gets what is missing: RTSS from Guru3D (18 MB) and a runtime from Microsoft. Windows asks for administrator rights once. **Graphics > RTSS > Remove** takes the setup away again, and leaves RTSS installed.

| Try | Should happen |
|---|---|
| Limit 40 in a game | The overlay shows about 40, without a restart |
| Choose **Another number**, and move it one step | One FPS more or less |
| A new limit right after RTSS or the game started | It can take 20 seconds, because RTSS waits for Steam's overlay |
| Off, while a game runs | No limit, and RTSS keeps running. It is closed within a minute after the game, if Atlas Control started it |
| A game with anti-cheat, after its panel was opened once | The panel says RTSS stays out of it, from its next start |
| Frame generation on | Not known yet which frames RTSS counts |

**Tried on 26 December 2026** in the Onimusha: Way of the Sword demo (DirectX 12, OptiScaler, no frame generation): about 52 FPS without a limit, and 40.0, 30.0 and 25.0 with one. The game crashed 3 seconds after RTSS was closed and started again while it ran, so that is never done now.

`AtlasControl.exe --limiter-try <file>` limits a small window of its own to 25 and 45 FPS and writes down what it measured.

## Graphics driver

**Graphics > Graphics driver** shows the driver in use, and opens Intel's page in the browser. Intel's page doesn't answer other programs, so the browser downloads the file. The panel finds `gfx_win_….exe` in Downloads by itself when it is newer.

- Windows has to trust the file's signature, and it has to be Intel's. It is checked again right before it starts. The file stays in Downloads, so delete it yourself afterwards.
- **Install** needs administrator rights. It makes a restore point first, and then opens Intel's own installer. If Windows can't make a restore point, it asks before it goes on.
- It doesn't install while a game is open, or below 40 % battery without charging.
- To go back: the restore point, **Roll back driver** in Device Manager, or an older driver from Intel's page.
- `AtlasControl.exe --driver-try <file> [Intel programs]` looks in Downloads and tests the signature check. It installs nothing.


## Windows

- **Wi-Fi, Bluetooth and flight mode** change at once. If a device is connected when Bluetooth goes off, it goes on again after 15 seconds without an answer.
- **Hibernate after sleep** needs administrator rights the first time. Fast Startup stays off, so "Shut down" is still a real one. Never start Linux while Windows hibernates.
- **Windows services** with low or medium risk have a switch. How each one was is written down first, and "Turn all back on" uses that. A service that something important needs is refused.
- **Restart** and **Shut down** ask once more. **Sleep** turns the screen off, and the device then goes to sleep by itself.
- **App settings > Back to stock** undoes what the app changed, and closes it.
- **Wi-Fi networks** needs location, because Windows hides the networks without it. **Allow** turns it on for apps and programs, and Windows asks for administrator rights. Back to stock puts it back. The password goes straight to Windows, and a wrong one isn't kept.
- **Bluetooth devices > Add a device** finds what is in pairing mode. If a code is needed, the panel shows it or asks for it.
- **Windows Update** looks by itself when you open the page, and installs only when you press **Install**. It never restarts by itself. Drivers and previews are left out.
- **Apps that start with Windows** does the same as Task Manager. Nothing is removed.
- **Night light** (in the Screen tab) is our own, so turn Windows' own one off. It stops when Atlas Control closes.
- `AtlasControl.exe --system-try <file>` tries these and puts them back. Wi-Fi is only read, nothing is paired, and no update is installed.
- `AtlasControl.exe --windows-try <file>` tries sound, picture, CPU boost, hibernate time and Bluetooth, and puts them back. Bluetooth is only tried when nothing is connected, and Wi-Fi is only read.

## Screen

**Screen** changes Windows' own settings and Intel's driver, without administrator rights. They stay without Atlas Control.

- **Brightness** counts for battery and charger. The dark part goes away while you change it.
- **Resolution** shows the 16:10 and 16:9 sizes. The built-in screen changes at once. A TV or monitor asks if you see the picture, and goes back after 15 seconds without an answer.
- **VRR** turned off here remembers what the driver had, and gets that back.
- `AtlasControl.exe --screen-try <file>` tries it all and puts it back at once. The screen flickers. Close games first.

| Try | Should happen |
|---|---|
| Brightness with the controller and with a finger | Changes at once, and the game isn't dark meanwhile |
| Another resolution with the panel open | The panel still fills the whole height at the right |
| VRR off and on | **Now 48 to 120 Hz** is back |

## Intel graphics

**Graphics** sets Intel's own driver. The driver keeps the settings, so Intel's app shows the same, and they stay without Atlas Control.

- Each setting says in which games it works. Over a game, the panel looks how that game draws, and says so if a setting isn't for it.
- **Own settings** starts with the same values as all games. The driver can't forget a game, so turning it off gives the game the same values as all games, also when those change later here. Changes in Intel's app are not followed.
- Endurance Gaming and frame generation count after the game restarts.
- `AtlasControl.exe --graphics-try <file>` tries every choice and puts it back at once.

| Try | Should happen |
|---|---|
| Own settings for a game, another limit | Only that game has it |
| XeSS frame generation 2x, in a game that has it | After a restart, FPS is about twice as high |
| Sharpness 5, then off | Letters get sharper at once, and go back |
| Change something in Intel's app, then open the panel | It shows the same |

**Intel's limit in DirectX 12, tried on 26 December 2026** in the Onimusha: Way of the Sword demo (with OptiScaler, its frame generation off): Intel's general limit of 30 did nothing, also when it was on before the game started (60 FPS). Low latency was on Boost at that start. Not tried yet: a start with low latency off, a game without OptiScaler, and a VRR maximum in a scene that runs faster than it.

## Performance overlay

**Overlay** has four levels, like on SteamOS. It is a window of its own that clicks go through. Nothing is put into the game.

- **Off means off.** Then nothing runs. With **Only in games**, nothing is read on the desktop either.
- FPS comes from Windows itself, which tells when a program shows a frame. Windows allows that for administrators and for the group Performance Log Users. Intel's software often puts you in that group. If not, the tab has a switch, **Count frames**, that asks for administrator rights. It works after you sign out and in, and the same switch takes you out of the group again.
- Load, watts and clock of the graphics come from Intel's driver. It doesn't tell the graphics' heat on the Atlas 8, so **Chip** shows the heat and watts of CPU and graphics together.
- The line shows each frame's time in the last three seconds. It scrolls smoothly, 0.15 seconds late, and 15, 20, 30, 60 or 120 times a second. FPS changes four times a second, and the rest twice.
- **low** is the average of the slowest 1 % of frames in the last ten seconds.
- With frame generation, FPS counts the generated frames too.

Measured on 26 December 2026 in a demo, with level 4. Two rounds of 7 seconds each, in opposite order. The same setting differed by up to 2 FPS between the rounds:

| The line moves | FPS at 12 W | Less | FPS at 20 W | Less |
|---|---|---|---|---|
| Overlay off | 79.7 | | 115.8 | |
| Only with the numbers | 79.0 | 1 % | 114.4 | 1 % |
| 15 times a second | | | 114.0 | 2 % |
| 20 times a second | | | 114.1 | 1 % |
| 30 times a second (usual) | 77.5 | 3 % | 112.4 | 3 % |
| 60 times a second | 76.6 | 4 % | | |
| 120 times a second | 72.8 | 9 % | | |

| Try | Should happen |
|---|---|
| Levels 1 to 4 over a game | The numbers show, the line scrolls smoothly, and the game keeps the controller |
| Compare FPS with Steam's or Intel's own overlay | About the same |
| Go to the desktop, with **Only in games** on | It hides, and comes back with the game |
| Play without it, then with it | No stutter, and the same FPS |
| A game in exclusive fullscreen | It probably can't be seen. Choose borderless |
| Bottom right, 150 %, background 0 % | It fits, and can still be read |

## Buttons, vibration and sticks

**Controls → Controller** has a page for each. The controller does all of it by itself, so it works in every game, without a driver.

- Only the controller's working memory is changed, as with the lights. The app sets your choices again at the start and after sleep.
- New buttons go back by themselves after 15 seconds, unless you press **Keep**. So a mistake can't lock you out.
- **Put back** sets things to how they were before this app changed them, which can differ from the factory settings.
- View, Menu, the Predator button and the button on the left can't be changed. Neither can a tap and a hold do different things.
- M1 and M2 only work as buttons while **M1 and M2 as shortcuts** is off.

| Try | Should happen |
|---|---|
| Swap A with B, then wait 15 seconds | The buttons are swapped, then normal again |
| Swap, then Keep | They stay swapped, also in a game |
| M1 works as A, with shortcuts off | M1 is A in a game |
| Vibration at 100 %, then Test | First the left motor, then the right one, and strong |
| Still in the middle at 20 % | Small stick movements do nothing |
| A trigger, Full from 50 % | Half a pull is a full pull |
| Sleep and wake, and restart | Your choices come back within about 15 seconds |

## Optional apps

Use a controller throughout. Follow [the setup guide](docs/optional-apps.md) or OPTIONAL-APPS.md in the test download.

- Start with clean settings. Seven tabs should appear. Enable Discord and Steam separately under Y → Tabs. Hide the current tab, restart and check that LB and RB skip hidden tabs. Leave one visible and check Y still works.
- Discord. Turn it on in Tabs, cancel the install prompt and check nothing was installed; turn it on again, install Vesktop on the Discord tab, sign in and return to Atlas. Turn Discord off in Tabs and check Vesktop is uninstalled; turn it on again and install it before continuing. Browse guilds and text channels with the D-pad. Join a voice channel, check microphone audio, mute, deafen and leave. Read a DM, draft a message, cancel its review, then explicitly send a test message. Close the panel during a call and verify audio continues. Restart Atlas and check the client reconnects. Sign out in the account window and refresh Atlas.
- Discord call controls. Collapse and expand Voice and Text separately with A. Check participant names and mute, deafen and speaking indicators. Toggle your mic, deafen and leave with the controller, including after another participant joins. Keep focus on a call button while the roster updates.
- Discord audio. Compare Discord and Other Windows audio separately. Check zero and full volume, a new game launched after adjusting the sliders, changing the output device, and restarting Atlas. Existing per-app mute switches should remain unchanged. Log out from Atlas, cancel once, then confirm and verify QR login closes the Vesktop window and returns to Atlas.
- Desktop mode. Test in Xbox mode with Steam in front, including after Windows changes the Acer controller interface number. Move both sticks, click and use the on-screen keyboard. Open the panel and confirm controller navigation.
- Download mode. Turn it on under Power and start a Steam or Atlas download. Press the power button / let the screen turn off: verify the 8 W low-power mode, the glance strip and game artwork, the 5-second progress splash, then the screen darkens while the download continues and the device does not sleep. Wake with power, Guide, A, keyboard or mouse and verify the splash returns. On the splash press any button four times quickly — the four dots fill, slow presses reset them — and verify it leaves Download Mode with normal brightness, sleep and power button restored while the download continues. Start another download and verify Download Mode arms again. Close Atlas completely and check that the Steam download keeps running; open Atlas again and verify it shows the same active download. When a download finishes while dark verify the completion screen shows, then brightness/lights/power restore and the device enters sleep automatically. Pressing a button on the completion screen should cancel the sleep and return to the desktop. The Leave Download Mode button in Power should do the same as the four presses.
- Steam. Close Steam and open the Steam tab: verify the **Start Steam** screen and button appear. Press **Start Steam** and verify the in-app loading screen appears, then automatically changes to the normal Steam library when Steam is online and signed in. If signed out, verify it waits for sign-in and **Show Steam** opens the client. Check All, Installed and Not installed against the local Steam library. Select the search icon at the top right of the Steam header, type with the system keyboard in the search modal, verify results filter as you type, and open a result to verify it leads to the same Install page. Press B to close the modal. Open a game and verify its DLC list appears. Installed games are grouped under Installed and excluded from To download; active Steam downloads appear under Downloading with Steam’s live speed, ETA, progress bar and percentage, and keep running after pressing Back or closing Atlas. Check played and unplayed titles, release dates, every sort, the Steam library picker, a pending download, an empty search and multiple pages. Installed titles should show details without install or launch actions. Install a small owned game via **Install** and verify the selected Steam library receives it, the Steam window does not appear or come to the front, Download Mode triggers immediately (even with the panel closed), and progress matches Steam. Start a download from Steam’s own window as well and verify Download Mode triggers there too. Press **Cancel** on a download page and verify Steam removes it. Check a game the account does not own and verify Steam’s error message appears. Uninstall an installed game: cancel once, then confirm and verify Steam removes it while other games and saves stay. Steam must keep running for games that require it to launch; Atlas has no Play action.
- Hide and show both tabs. Check the regular keyboard, desktop mode and app settings still work.
