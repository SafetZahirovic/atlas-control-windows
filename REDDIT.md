# Reddit post draft

For r/AcerPredatorAtlas. Windows only — no Linux plugin news here.

## Title

Atlas Control for Windows: optional Discord and Steam tabs, one-time QR sign-in and game installs inside the panel (v0.1.5)

## Post

Hi! A while ago I posted the first beta of **Atlas Control for Windows**, a free side panel for the Predator Atlas 8 that can replace PredatorSense. Since then I've been fixing bugs and adding the two things people asked for most. This post is only about the Windows version.

You still press the Predator button and the panel slides in over your game or desktop. It works with the controller or touch, and Windows stays as stock as possible. You don't need PredatorSense: you can turn it off in the panel, and on again.

Here's what is new since the first beta:

- **Discord, optional.** Turn on **Discord** in **Y → Tabs**. Atlas explains that it uses Vesktop, a separate Discord client, and asks before installing it; turning Discord off again removes Vesktop and its data. Scan one QR code with the Discord mobile app to sign in — Atlas also stops Discord's background passkey prompt from asking Windows to choose a passkey. Inside the panel you can browse servers and channels, read and send messages, join voice channels, mute, deafen and leave calls. There's an audio balance card for Discord volume and other Windows audio, and calls keep running when you close the panel.
- **Steam, optional.** Turn on **Steam** in **Y → Tabs** to browse the games already in your local Steam library. Games are grouped into **Downloading**, **Installed** and **To download**, so installed games don't clutter the install list. The search icon at the top opens a centered search modal and uses the Windows keyboard. Each game page now shows its **DLC** list too.
  - Install a missing game to the drive you choose, without opening Steam. Sign in once by scanning a QR code with the Steam Mobile App — Atlas saves the Steam login on the device and reuses it, so you don't scan every time. If Steam rejects the login, it asks for a QR code again.
  - Downloads keep running when you leave the progress page, and the Steam front page shows a live progress bar and percentage. Owned DLC content downloads with the base game; unowned extras are skipped. If Steam blocks an optional shared depot, Atlas retries without it and finishes the game.
  - Installed games can be uninstalled from their page. Atlas removes the game files, Steam's install record and caches, but leaves your saves and screenshots in Steam. Games that need the Steam client to launch still need Steam running.
- **Controller fixes.** On some Atlas 8 units the Buttons, Vibration, Sticks and Triggers pages said the controller didn't answer or showed "unknown layout of the controller's settings". That should be fixed in v0.1.5, and the test report now says which section is wrong if a future firmware really changes the layout.
- **Other fixes since the first beta:**
  - The taskbar no longer covers the bottom of the panel when it opens.
  - The left Guide button opens Game Bar even when PredatorSense is off or not installed.
  - Desktop mode cursor movement now works in Xbox mode, when Windows reports no stick movement from the controller.
  - The download now includes the license, and the documentation has pictures from a real Atlas.
  - Tabs can be shown or hidden under **Y → Tabs**, with **System** last.

Download and install steps: https://github.com/SafetZahirovic/atlas-control-windows/releases/latest

**Things to know before trying it:**

- It's still a beta. I only have one Atlas 8 (PA08-I51) to test on, and power/fans only work on BIOS 1.03 and 1.05.
- The app isn't signed, so Windows may warn about it.
- Discord downloads Vesktop from its official release only after you approve it. Steam installs download DepotDownloader on first use and check its SHA-256. Both keep working only for games your Steam account owns; nothing bypasses licenses or DRM.
- Your own fan speeds and the FPS limit still need their small setup steps (the fan service and RivaTuner Statistics Server).
- "Back to stock" puts back what Atlas changed. A test report can be saved from **App settings (Y)**; read it before sharing, because it includes your model, BIOS and some program names.

If you try the new tabs or controller pages, I'd like to know what works and what doesn't — especially if a Steam install or a Discord call gets stuck, or if your controller profile still shows the unknown layout message. Reports on GitHub or comments here are both fine.

It's free, open source and unofficial, not connected to Acer, and made with help from AI.

## Pictures to attach

Prefer new screenshots from the Windows app on an Atlas:

1. Discord tab signed in, ideally with a call or server list
2. Steam tab showing Downloading / Installed / To download groups
3. The centered Search games modal over the Steam tab
4. A game page showing its DLC list and Install button
5. The new Tabs page with Discord and Steam enabled
