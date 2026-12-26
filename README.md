# MultiSeat for Bee Swarm Simulator

Run **Bee Swarm Simulator (BSS)** and **Revolution Macro** on a second local Windows desktop while you use your main desktop. Open the viewer to check your hive, pin a small window above other apps, or hide it in the system tray.

**[Download MultiSeat for Windows x64](https://github.com/neezie1/MultiSeat/releases/latest)** · [Quick setup](#quick-setup) · [Dark mode preview](docs/dark.png) · [Report an issue](https://github.com/neezie1/MultiSeat/issues)

![MultiSeat overview showing the Pine Tree profile](docs/overview.png)

*Preview with sample readings. The app indicators detect running processes. They cannot tell whether your bees are gathering.*

## Quick setup

1. Download the **.msi** from Releases. Save your work, sign out of Desktop 2 and quit any previous MultiSeat installation before upgrading.
2. Open **Set up**. Keep your current Windows account or select a local standard account to run your apps. A second account is optional.
3. Select **Roblox Player** and **Revolution Macro**. Use the download buttons for missing apps, install them separately and select **Check again**. Save your profile.
4. Enable Desktop 2 if prompted. Open it using your current Windows sign-in. Inside Desktop 2, open **MultiSeat - Bee Swarm** from the desktop or Start menu.
5. Check **Run as**. Choose **Launch both apps**, verify your Roblox login and press **Start** in Revolution once Bee Swarm loads. Close any idle copy of Revolution on your main desktop first.

**Going AFK?** Use **Hide to tray**. Click the tray icon to return. Disconnecting, quitting or signing out can interrupt your game. Signing out of the parent Windows session ends Desktop 2.

## Profiles and display

- Save different launch settings for different BSS setups. **Next launch** shows the Windows account, apps, resolution and clipboard choice. Switching a profile leaves open apps signed in.
- Desktop 2 runs under the current Windows user. An alternate account applies to the apps launched inside it. Roblox accounts and Revolution presets are managed inside those apps.
- For AI Gather, start with 1920 × 1080 and check that Desktop 2 uses 100% scaling. Check the game before leaving it unattended.
- Use **Mini view** to keep the viewer on top. In **Settings → Viewer**, choose what minimising does and whether to pause inactive charts. Both desktops share the same CPU, GPU and memory.

## Requirements and limits

Tested for development on Windows 11 Pro x64. Requires Microsoft’s local Remote Desktop client control and Windows child sessions. Administrator approval is needed for setup and changing the child-session setting. Open MultiSeat normally afterwards. The app does not need ASTER or a network RDP server.

Windows supports [one connected child session per PC](https://learn.microsoft.com/en-us/windows/win32/termserv/child-sessions). All profiles share that desktop. MultiSeat does not create simultaneous extra desktops for each profile.

This is a **beta**. The MSI has no Windows publisher signature. Clean installation, in-place upgrade and live gameplay have not been validated for this build. Keep backups of important work.

## Updates and privacy

The main dashboard checks this repository on startup and every 12 hours. To opt out or check manually, open **Settings → Updates**. GitHub receives the network request and app version. Profiles, passwords and clipboard contents stay off the update feed.

When a newer version appears, **Save installer** verifies the signed release information and SHA-256 digest. Save to a local NTFS drive and run the installer when you are ready. MultiSeat never installs in the middle of a game.

Preferences live in %LOCALAPPDATA%\MultiSeat\Studio. Saved launcher passwords use Windows DPAPI. Anyone with access to your unlocked account could reuse a saved sign-in. Clipboard sharing is off by default. When enabled, both desktops can read the clipboard even when the viewer is hidden.

For troubleshooting use **Help → Diagnostics**. Review any report before sharing. Never post login details, private server links or AppData files in issues.

## Build and test

Use Windows, PowerShell 7 and the .NET 10 SDK. Run **./Studio/Build.ps1** as a standard user. It publishes a self-contained x86 client for x64 Windows and runs the offline checks. WiX 5 with its UI and Util extensions is required to build the MSI.

[Testing notes](Studio/Checks.txt) · [Release process](RELEASING.md) · [MIT license](LICENSE)

MultiSeat is an independent project. Roblox, Bee Swarm Simulator and Revolution Macro are separate products and are not bundled. Follow the rules of the services you use.
