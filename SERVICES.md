# Windows services on the Atlas 8

Which services can be turned off, and how much it helps. **Nothing here has been tested or measured on an Atlas.**

- **Risk** (low, medium, high) is our own judgement for a gaming handheld.
- **Microsoft** is the advice in [Microsoft's list for Windows IoT Enterprise](https://learn.microsoft.com/en-us/windows/iot/iot-enterprise/optimize/services). It is written for devices with one job, like a kiosk. It also calls sound, Wi-Fi and Windows Update "OK to disable", so don't follow it blindly on a handheld.
- **Impact** is an estimate of what you gain, not a measurement. *Almost none* means the service normally isn't running, or sits idle. *Small* means a few MB up to some tens of MB. *Medium* means you may notice it at times.

This list is meant for the panel, see [the plan](SPEC.md#windows-services) and [the picture](mockups/13-windows-services.png). Don't expect more FPS from this. Startup apps and launchers usually use far more memory than these services.

## Low risk: safe to turn off, if you don't use the feature

| Service | Impact | Starts | You lose | Microsoft |
|---|---|---|---|---|
| **Print Spooler** (`Spooler`) | Small | Automatic | Printing | OK to disable |
| **Connected User Experiences and Telemetry** (`DiagTrack`) | Small | Automatic | Some diagnostics sent to Microsoft | OK to disable |
| **Downloaded Maps Manager** (`MapsBroker`) | Almost none | Automatic | Offline maps | OK to disable |
| **Fax** (`Fax`) | Almost none | Manual | Fax | OK to disable |
| **Retail Demo Service** (`RetailDemo`) | Almost none | Automatic | Shop demo mode | OK to disable |
| **Windows Media Player Network Sharing Service** (`WMPNetworkSvc`) | Almost none | Manual | Sharing Media Player music and video | OK to disable |
| **Remote Procedure Call Locator** (`RpcLocator`) | Almost none | Manual | Nothing in modern Windows | OK to disable |
| **Smart Card** (`SCardSvr`) | Almost none | Manual | Smart cards | OK to disable |
| **WalletService** (`WalletService`) | Almost none | Manual | Wallet apps | OK to disable |
| **Work Folders** (`workfolderssvc`) | Almost none | Automatic | Company Work Folders | OK to disable |
| **Microsoft iSCSI Initiator Service** (`MSiSCSI`) | Almost none | Manual | iSCSI network disks | OK to disable |
| **SNMP Trap** (`SNMPTRAP`) | Almost none | Manual | Network monitoring messages | OK to disable |

## Medium risk: depends on what you use

| Service | Impact | Starts | You lose | Microsoft |
|---|---|---|---|---|
| **Windows Search** (`WSearch`) | Medium while indexing, otherwise small | Manual | Fast search in files and the Start menu | OK to disable |
| **Phone Service** (`PhoneSvc`) | Almost none | Manual | Phone features | OK to disable |
| **Geolocation Service** (`lfsvc`) | Almost none | Manual | Location in apps, Find my device, automatic time zone | OK to disable |
| **Server** (`LanmanServer`) | Small | Automatic | Sharing files from the Atlas | OK to disable |
| **Distributed Link Tracking Client** (`TrkWks`) | Small | Automatic | Repairing shortcuts to moved files | OK to disable |
| **Program Compatibility Assistant Service** (`PcaSvc`) | Small | Automatic | Help with old programs | OK to disable |
| **GameDVR and Broadcast User Service** (`BcastDVRUserService`) | Small, more while recording | Manual | Game Bar recording | OK to disable |
| **Windows Insider Service** (`wisvc`) | Almost none | Manual | Windows Insider builds | OK to disable |
| **Parental Controls** (`WpcMonSvc`) | Almost none | Manual | Parental controls | OK to disable |
| **Windows Mobile Hotspot Service** (`icssvc`) | Almost none | Manual | Mobile hotspot | OK to disable |
| **Remote Access Connection Manager** (`RasMan`) | Small | Manual | VPN connections | OK to disable |
| **Windows Biometric Service** (`WbioSrvc`) | Small | Manual | Fingerprint and face sign-in | OK to disable |
| **Connected Devices Platform Service** (`CDPSvc`) | Small | Automatic | Nearby sharing and linked devices | OK to disable |
| **Windows Image Acquisition** (`stisvc`) | Almost none | Manual | Scanners | OK to disable |

## High risk: keep on

| Service | Why | Microsoft |
|---|---|---|
| **SysMain** (`SysMain`) | Microsoft says not to turn it off. Loads often-used apps faster | Don't disable |
| **Windows Audio** (`Audiosrv`) | Sound | OK to disable |
| **Windows Audio Endpoint Builder** (`AudioEndpointBuilder`) | Sound | OK to disable |
| **WLAN Autoconfig** (`WLANSVC`) | Wi-Fi | OK to disable |
| **Bluetooth Support Service** (`bthserv`) | Bluetooth headphones and controllers | OK to disable |
| **Windows Connection Manager** (`Wcmsvc`) | Network connection | OK to disable |
| **Network Location Awareness** (`NlaSvc`) | Network connection | OK to disable |
| **Windows Update** (`wuauserv`) | Security updates | OK to disable |
| **Background Intelligent Transfer Service** (`BITS`) | Downloads for Windows Update and others | OK to disable |
| **Xbox Live Auth Manager** (`XblAuthManager`) | Xbox sign-in. Microsoft marks it "Should be disabled", but that is for work devices | Should be disabled |
| **Xbox Live Game Save** (`XblGameSave`) | Xbox cloud saves | Should be disabled |
| **Xbox Live Networking Service** (`XboxNetApiSvc`) | Xbox multiplayer | Should be disabled |
| **Xbox Accessory Management Service** (`XboxGipSvc`) | Xbox accessories | Should be disabled |
| **AppX Deployment Service** (`AppXSVC`) | Store and Game Pass apps | OK to disable |
| **Client License Service** (`ClipSVC`) | Licenses for Store games | OK to disable |
| **Windows License Manager Service** (`LicenseManager`) | Licenses for Store games | OK to disable |
| **Microsoft Store Install Service** (`InstallService`) | Installing from the Store | OK to disable |
| **Microsoft Account Sign-in Assistant** (`wlidsvc`) | Microsoft account sign-in | OK to disable |
| **Web Account Manager** (`TokenBroker`) | Microsoft account sign-in in apps | OK to disable |
| **Sensor Service** (`SensorService`) | Screen rotation | OK to disable |
| **Sensor Monitoring Service** (`SensrSvc`) | Light sensor | OK to disable |
| **Touch Keyboard and Handwriting Panel Service** (`TabletInputService`) | Touch keyboard | OK to disable |
| **Optimize drives** (`defragsvc`) | Keeps the SSD in good shape | OK to disable |
| **Volume Shadow Copy** (`VSS`) | Restore points and backup | OK to disable |
| **Capability Access Manager Service** (`camsvc`) | App permissions | OK to disable |
| **Microsoft Passport** (`NgcSvc`) | PIN sign-in | OK to disable |
| **Themes** (`Themes`) | How Windows looks | OK to disable |
| **Gaming Services** (`GamingServices`, `GamingServicesNet`) | Game Pass and some Store games | Not in the list |
| **Defender and the firewall** (`WinDefend`, `mpssvc`) | Security | See Microsoft's list |
| **Everything from Acer and Intel** | Power, fans, buttons and graphics | Not in the list |

A service that is in none of these tables has not been judged. Leave it as it is.

## Measure on your own Atlas

[`tools/list-services.ps1`](tools/list-services.ps1) lists the running services with their risk, memory and processor time. It changes nothing, and has not been run on Windows yet. In PowerShell as administrator, in this folder:

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\list-services.ps1
```

Services that share a process show the same memory. `SharedWith` says how many others are in it, and turning off one of them frees only a part.

## Turn one off, and back on

1. Make a restore point.
2. Open `services.msc`, double-click the service, and write down its **Startup type**.
3. Press **Stop**, and set the startup type to **Disabled**.
4. Do one at a time, restart, and check games, sound, Wi-Fi, buttons and sleep.

To undo it, set the startup type back to what you wrote down, and restart.
