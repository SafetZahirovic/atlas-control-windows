# Reddit post draft

For r/AcerPredatorAtlas. Windows only — no Linux plugin news here.

## Title

Atlas Control for Windows v0.1.6: Download Mode, Steam through the real Steam client, Discord, and fixed M1/M2 mappings

## Post

Since [my last post](https://www.reddit.com/r/AcerPredatorAtlas/comments/1yuoot1/whats_new_in_atlas_control_fans_documentation_and/) announcing the first Windows beta of **Atlas Control for Windows**, I’ve been fixing bugs and adding the things people asked for most. This post is only about the Windows version.

You still press the Predator button and the panel slides in over your game or desktop. It works with the controller or touch, and Windows stays as stock as possible. You don’t need PredatorSense: you can turn it off in the panel, and on again.

Here’s what’s new since that post:

- **Download Mode.** Turn on **Power → Download mode** to keep the Atlas awake at 8 W while a game downloads.
  - When the screen would normally time out or the power button is pressed, Atlas shows a 5-second progress splash with Steam artwork, progress, the download queue, and a system strip with time, battery, watts, temperature, fan and network speed.
  - It then turns the screen dark, lowers brightness to its darkest setting, and turns the controller lights off, while the device keeps downloading.
  - Power, Guide, A, or any normal input wakes the splash again. Stick drift and triggers don’t.
  - Four quick presses on the splash leave Download Mode for that download, restoring brightness, lights, sleep and the power button while the download keeps running.
  - When the download finishes while dark, a short completion screen appears, then Atlas restores its settings and puts the device to sleep automatically. Pressing a button on the completion screen cancels the sleep.
  - Closing Atlas doesn’t stop a Steam download, and opening Atlas again picks it back up.
  - It works with Steam client downloads and also watches other launchers such as Epic Games, EA app, Battle.net, Ubisoft Connect, GOG Galaxy, Riot Client, Rockstar Games, Microsoft Store and Amazon Games.
  - False Download Mode triggers from opening Game Bar, the Xbox app or Steam, or from controller input while downloading, are fixed.
- **Steam, optional, now through the real Steam client.**
  - Turn on **Steam** in **Y → Tabs**. If Steam isn’t running, the tab shows a **Start Steam** button and an in-app loading screen, then opens your library once Steam is signed in.
  - Browse your Steam library grouped into **Downloading**, **Installed** and **To download**, with search, filters, sorts and each game’s **DLC** list.
  - Install a missing game to the Steam library you choose. Installs and uninstalls go through the running Steam client **without opening or focusing Steam’s window**.
  - The Downloading section shows Steam’s live percentage, speed and ETA. Cancel is available on the game’s progress page, and downloads keep running after leaving the page or closing Atlas.
  - Steam handles licenses, DLC and depots itself. If you tried the earlier v0.1.5 build with DepotDownloader and the QR code, that flow has been removed.
- **Discord, optional.** Turn on **Discord** in **Y → Tabs**. Atlas explains that it uses Vesktop, a separate Discord client, and asks before installing it; turning Discord off again removes Vesktop and its data. Scan one QR code with the Discord mobile app to sign in. Inside the panel you can browse servers and channels, read and send messages, join voice channels, mute, deafen and leave calls. There’s an audio balance card for Discord volume and other Windows audio, and calls keep running when you close the panel.
- **M1 and M2 mappings now work in games (#2).** Mapping M1 or M2 to another controller button or key was being ignored — many games still saw them as A/B. Atlas now writes the controller’s mapping mode explicitly, clears residual turbo settings and any leftover M1/M2 macro, and keeps the controller in buttons mode when **Use them as shortcuts** is off. Verified in **Gears of War: E-Day**.
- **Controller fixes and smaller changes:**
  - On some Atlas 8 units the Buttons, Vibration, Sticks and Triggers pages said the controller didn’t answer or showed “unknown layout of the controller’s settings”. That is fixed, and the test report now says which section is wrong if a future firmware really changes the layout.
  - Desktop mode cursor movement now works in Xbox mode, when Windows reports no stick movement from the controller.
  - The left Guide button opens Game Bar even when PredatorSense is off or not installed.
  - The taskbar no longer covers the bottom of the panel when it opens.
  - Atlas now restarts itself if the app crashes or its window hangs.
  - Tabs can be shown or hidden under **Y → Tabs**, with **System** last. The download now includes the license, and the documentation has pictures from a real Atlas.

Download and install steps: https://github.com/SafetZahirovic/atlas-control-windows/releases/latest

**Things to know before trying it:**

- It’s still a beta. I only have one Atlas 8 (PA08-I51) to test on, and power/fans only work on BIOS 1.03 and 1.05.
- The app isn’t signed, so Windows may warn about it.
- Discord downloads Vesktop from its official release only after you approve it. Steam uses your signed-in desktop Steam client; installations still require owning the game, and nothing bypasses licenses or DRM. Steam must keep running for games that need Steam to launch.
- Your own fan speeds and the FPS limit still need their small setup steps (the fan service and RivaTuner Statistics Server).
- Download Mode lowers the screen to its darkest setting rather than turning the hardware backlight completely off.
- “Back to stock” puts back what Atlas changed. A test report can be saved from **App settings (Y)**; read it before sharing, because it includes your model, BIOS and some program names.

If you try Download Mode, the Steam tab or M1/M2 mapping, I’d like to know what works and what doesn’t. Reports on GitHub or comments here are both fine.

It’s free, open source and unofficial, not connected to Acer, and made with help from AI.

## Pictures to attach

Captured from the Windows app on an Atlas. Full-size copies are in [`images/reddit`](images/reddit).

1. [Download Mode splash](images/reddit/download-mode.jpg) — game artwork, progress and system strip
2. [Download Mode complete](images/reddit/download-complete.jpg) — completion screen
3. [Steam tab](images/reddit/steam.jpg) — live Steam download, installed games and games to download
4. [Discord tab](images/reddit/discord.jpg) — signed in with servers and calls
5. [Controls → Buttons](images/reddit/buttons.jpg) — M1 and M2 mapped to other buttons
6. [Power → Download mode](images/reddit/power-download.jpg) — Download Mode active while a game downloads
