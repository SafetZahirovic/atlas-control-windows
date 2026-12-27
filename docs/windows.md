[Back to the README](../README.md) · Previous: [Controls](controls.md) · Next: [Help](help.md)

# Windows

<img src="../images/docs/windows.jpg" width="280" align="top" alt="Wi-Fi, Bluetooth, flight mode, volume and microphone"> <img src="../images/docs/windows-system.jpg" width="280" align="top" alt="Networks, sleep, updates, startup and services">

- [Wi-Fi and Bluetooth](#wi-fi-and-bluetooth)
- [Sleep and hibernation](#sleep-and-hibernation)
- [Updates and startup](#updates-and-startup)
- [Windows services](#windows-services)

These are Windows' own settings, without leaving the panel. Only accounts, language and printers open in Windows.

## Wi-Fi and Bluetooth

- **Wi-Fi networks** shows the networks near you. Windows hides them while location is off, so the app asks before it turns that on. Your password goes straight to Windows.
- **Bluetooth devices → Add a device** finds what is in pairing mode. If a code is needed, the panel shows it or asks for it.
- If you turn Bluetooth off while something is connected, it goes on again after 15 seconds without an answer. So a Bluetooth controller can't lock you out.

Connecting to a new network and pairing a device have not been tried on the Atlas yet.

## Sleep and hibernation

<img src="../images/docs/sleep.jpg" width="280" align="top" alt="When the screen goes off and the device sleeps">

- **Screen off and sleep** has its own times for battery and charger.
- **Hibernate after sleep** saves the memory to the SSD and switches off, so it uses no battery. It starts slower, and needs several GB on the disk. Windows asks for administrator rights the first time. This has not been tried on the Atlas yet.

> [!WARNING]
> **Never start Linux while Windows hibernates.** That can damage files.

## Updates and startup

- **Windows Update** looks for updates when you open it, and installs them only when you choose **Install**. It never restarts by itself. Drivers and previews are left out.
- **Apps that start with Windows** does the same as in Task Manager. Nothing is removed.

## Windows services

<img src="../images/docs/services.jpg" width="280" align="top" alt="Services with low risk">

The list says what each service is for, how risky it is to turn off, and how much memory it uses. Services with low and medium risk have a switch. Those with high risk don't.

- Windows asks for administrator rights.
- The app writes down how each service was. **Turn all back on** uses that.
- Most of them save very little. Turning them off rarely makes games faster. See [all services and what they do](../SERVICES.md).
