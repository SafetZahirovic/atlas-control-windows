# Discord and Steam

Press **Y → Tabs** to show either tab. Both start hidden. Use LB and RB to switch between visible tabs. You can return to Tabs with Y even with just one tab visible.

## Discord

<img src="../images/docs/discord.jpg" width="280" align="top" alt="Discord tab signed in with servers and call controls">

Turn on **Discord** in **Y → Tabs**. Atlas explains that Discord runs on Vesktop, a separate desktop client, and asks before it is installed; if you cancel, nothing is installed. On the Discord tab, select **Install Vesktop** to download the latest official release. Atlas checks its published checksum and uses a separate profile. Turning Discord off in **Y → Tabs** uninstalls Vesktop and removes its sign-in data. Select **Scan Discord QR code**. Scan with the Discord mobile app and approve the login on your phone. Atlas turns off Discord’s background passkey prompt, so Windows will not ask you to choose a passkey. The Vesktop window closes to the tray after login and Atlas returns automatically when it was in front. You can also return with the Predator button and select **I’m signed in · Refresh**. If the Discord window gets stuck, open the panel and select **Scan Discord QR code** again to reload a fresh sign-in page, or **Close Discord window** to hide it without signing out.

Browse servers and channels inside Atlas with the D-pad and A. B goes back. Servers have separate **Voice channels** and **Text channels** sections. Press A on either heading to expand or collapse it.

Choose a voice channel and confirm **Join voice**. The call panel shows participants and updates their speaking, muted and deafened indicators once a second. **Mute/Unmute**, **Deafen/Undeafen** and **Leave call** use matching icons. Calls continue when the panel closes.

Open **Audio balance** for independent **Discord volume** and **Other Windows audio** sliders. Left and right adjust the focused slider. Other Windows audio changes game, media and system-sound sessions as a group, excluding Atlas’s Discord client. New audio sessions inherit your chosen level while Discord is enabled. Windows master volume and each app’s mute switch still apply.

Choose **Log out** in Atlas and confirm to end the Discord session and any call. The QR login page appears again.

Open **Direct messages** or a server text channel to read the latest 20 messages. **Write a message** opens the controller keyboard. Review the message and select **Send**. Messages are limited to 512 characters.

Use **Account and audio settings** to open the client for microphone selection, login or sign-out. In this window, the right stick moves the pointer, RT clicks, the left stick scrolls, LB/RB cycle focus and X opens the Windows keyboard.

This integration uses Vesktop and Discord’s client interface, following Steamcord’s approach. Discord updates may require an Atlas compatibility update. Stage channels, attachments and screen sharing are not included.

## Steam

<img src="../images/docs/steam.jpg" width="280" align="top" alt="Steam tab with a live download, installed games and games to download">

Sign in to the Steam desktop client once and let the library sync. Open the Steam tab or select **Refresh library** after a download or account change. Atlas reads local Steam files for game names, play history, release dates and install status. No API key is needed.

The Steam tab groups games into **Downloading**, **Installed** and **To download** sections; installed games do not appear in the download list. Active Atlas installs keep running if you leave their progress page, and their progress bar and percentage stay visible at the top of the Steam tab; choose one to reopen its progress page. Search by name or filter by **All**, **Installed** or **Not installed**. Newest and Oldest use Steam release dates. Most played and Least played use total play time. Last played uses the most recent session.

Select the search icon at the top right of the Steam page to open the centered search modal on top of the panel, then type a name with the system keyboard to filter games. Selecting a result opens the game/install page. Open a missing game, choose the Steam library, and select **Install**. Open any game to see its **DLC** list along with play time and release date.

Downloads use the signed-in Steam desktop client itself. If Steam isn’t running, the Steam tab shows a **Start Steam** button; after you press it Atlas shows an in-app loading screen while Steam starts and signs in, then opens your library. Choose **Show Steam** if Steam needs a sign-in. Installs are queued directly inside the running Steam client without opening or focusing Steam’s window, and the Downloading row shows Steam’s own live percentage, speed and ETA. Owned DLC, licenses and depots are handled by Steam. Closing Atlas or the panel does not stop the download, because Steam keeps it running. Choose a download row to see its progress page; **Cancel** asks Steam to remove it from the download list. Open an installed game and select **Uninstall** to ask Steam to remove it, or Atlas removes the files when Steam is closed. Saves and screenshots in Steam stay. Some games still need Steam running to launch, and Atlas has no Play action.

The local cache can include old or shared entries and miss games Steam hasn't cached. Steam checks access when you install.
