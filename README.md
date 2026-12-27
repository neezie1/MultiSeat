# MultiSeat for Bee Swarm Simulator

Run **Bee Swarm Simulator (BSS)** and **Revolution Macro** on a second local Windows desktop while you use your main desktop. Open the viewer to check your hive, pin a small window above other apps, or hide it in the system tray.

**[Download MultiSeat 1.11.17 for Windows x64 · MSI](https://github.com/neezie1/MultiSeat/releases/download/v1.11.17/MultiSeat-1.11.17-beta-x64.msi)**

Install the MSI once. Open **Set up** and choose the apps you want. MultiSeat can download missing apps. If you already use automatic updates, wait for **Update ready** and restart MultiSeat when Desktop 2 is idle.

**Already have the [1.11.8 setup ZIP](https://github.com/neezie1/MultiSeat/releases/download/v1.11.8/MultiSeat-1.11.8-Windows-Setup-Kit.zip)?** Choose **Use setup ZIP** in Set up or inside Desktop 2. Select the original archive without extracting it. MultiSeat checks the files and skips installed apps. Leave the older MSI inside the archive. Roblox setup still requires internet. [See import details](docs/setup-import.md).

[Roblox installer only](https://github.com/neezie1/MultiSeat/releases/download/v1.11.8/RobloxPlayerInstaller.exe) · [Revolution Macro only](https://github.com/neezie1/MultiSeat/releases/download/v1.11.8/RevolutionMacro.exe) · [Check file hashes](https://github.com/neezie1/MultiSeat/releases/download/v1.11.8/Setup-SHA256.txt)

[Quick setup](#quick-setup) · [Latest release](https://github.com/neezie1/MultiSeat/releases/latest) · [Dark mode preview](docs/dark.png) · [Report an issue](https://github.com/neezie1/MultiSeat/issues)

![MultiSeat overview showing the Pine Tree profile](docs/overview.png)

*Preview with sample readings. The app indicators detect running processes. They cannot tell whether your bees are gathering.*

## Quick setup

1. Install the **.msi** and open **Set up**.
2. **Choose apps.** MultiSeat checks your current Windows account. Keep the apps you want. **Change account** is optional.
   - **Get Roblox** downloads the Roblox Windows installer. Confirm before it runs.
   - **Install** beside Revolution Macro saves a verified copy for this account. It stays closed until you launch it.
   - Already installed somewhere else? Tick the app and use **Browse** inside Desktop 2. Choose **Remember location** to reuse that file across profiles on this Windows account. **Forget location** restores automatic detection. If a saved file disappears, MultiSeat checks the usual folders.
3. Click **Save and continue**, then **Open Desktop 2**. Windows may ask to enable the feature. Use your current Windows sign-in for the desktop.
4. In Desktop 2, double-click **MultiSeat - Bee Swarm**. Check **Run as**. If you chose another Windows account, sign in there and use **Get** for any missing apps.
5. Choose **Launch both apps**. MultiSeat waits for a Roblox window before launching Revolution. If Roblox takes longer, choose **Check again**, then **Launch Revolution**. Check your Roblox login and press **Start** in Revolution once Bee Swarm loads. Close any idle copy of Revolution on your main desktop first.

![Setup with Roblox detected and Revolution ready to install](docs/setup.png)

**Going AFK?** Use **Hide to tray**. Click the tray icon to return. Disconnecting, quitting or signing out can interrupt your game. Signing out of the parent Windows session ends Desktop 2.

## Find your way around

- **Desktop 2** shows the connection state. Once connected, you can see the viewer resolution and elapsed time. Use **Show Desktop 2** to return to the viewer.
- **Desktop apps** shows whether Roblox and Revolution processes are running in the session.
- **Next launch** lets you switch profiles and check the account before launching. A profile change affects future launches.
- **CPU activity** shows system-wide use. Choose 20 or 60 seconds, then hover over the line or focus the chart and use the arrow keys. Escape returns to the current sample.
- Narrow windows use an icon sidebar. Hover over an icon for the label and shortcut.

## Profiles and display

- Save different launch settings for different BSS setups. **Next launch** shows the Windows account, apps, resolution and clipboard choice. Switching a profile leaves open apps signed in.
- Desktop 2 runs under the current Windows user. An alternate account applies to the apps launched inside it. Roblox accounts and Revolution presets are managed inside those apps.
- For AI Gather, start with 1920 × 1080 and check that Desktop 2 uses 100% scaling. Check the game before leaving it unattended.
- Use **Mini view** to keep the viewer on top. In **Settings → Viewer**, choose what minimising does and whether to pause inactive charts. Both desktops share the same CPU, GPU and memory.

## Reducing Desktop 2 overhead

In **Settings → Viewer**, enable **Macro mode** before connecting. It starts a live viewer at up to 960 × 540 while keeping your chosen Desktop 2 resolution. Maximise for a closer look. The viewer requests fewer Windows effects and refits the picture when you finish resizing. With Windows session notifications available it checks the open connection every five seconds and responds to disconnect events. The separate **Mute** option requests no Desktop 2 audio on the next connection.

### Close selected apps in Macro mode

[See the app picker](docs/macro-cleanup.png)

1. Enable **Settings → Viewer → Macro mode** on your main desktop before connecting. Under **Close apps in Macro mode**, click **Choose apps**, tick the apps you want to close and click **Save selection**. Nothing is selected by default. Search by name or folder. Press Esc to clear the search. Filter by **Desktop 2** to see apps there first, ordered by private memory. **Running** includes other sessions. **Selected** shows your current choices. **Browse** can add a portable desktop executable.
2. Open Desktop 2 using the same Windows account and launch Roblox or Revolution through MultiSeat. Save your work and review the matching windows. Uncheck individual apps or choose **Keep all open** to skip cleanup this time. Your saved list stays intact.
3. If the game is already running, use **Clean up now** on **Launch apps** or **Help → Desktop 2 resources** inside Desktop 2. To disable cleanup, choose **Clear selection** and **Save selection**.

[Review a launch in light mode](docs/review-light.png) · [Dark mode](docs/review-dark.png)

Memory figures show private memory at the last scan. Apps may keep background processes running, so the figures are only a guide. A window that changes or restarts after you open the review will be skipped. Use **Clean up now** to review it again.

Each PC builds its own list on demand. MultiSeat checks the Start menu, registered app paths, known install folders and running processes for your account. **Running** can include either desktop. Apps with no accessible desktop executable, some Store apps and protected tools may be missing. If an app moves after an update, scan again and pick its new path. Saved labels and local executable paths stay in your Windows profile.

Cleanup requires a connected Macro mode viewer and a matching Windows user. If you use another Windows account for Roblox, run **Clean up now** from the original Desktop 2 launcher under the viewer account. The list stays in the local Windows profile. Cleanup requests a normal close for one main window per selected app. Apps can show a prompt or stay in the tray. It skips hidden processes, other sessions, other users and Windows components. No force quit, continuous monitoring or changes to startup apps.

When both apps are ready or one is already open, **Close this launcher once both apps open** is checked by default. Launching a single app by itself keeps the launcher open. It closes only the launcher after two visible-window checks for your Windows user. Reopen the shortcut inside Desktop 2 if needed.

**Help → Desktop 2 resources** shows a snapshot of private memory by process group. From inside Desktop 2 you can request a normal window close for selected optional apps owned by your account. Save your work first. Apps may keep running in the tray. Windows components, the viewer and the two game tools have no close button here. No Windows files are removed or startup settings changed.

## Requirements and limits

Tested for development on Windows 11 Pro x64. Requires Microsoft’s local Remote Desktop client control and Windows child sessions. Administrator approval is needed for setup and changing the child-session setting. Open MultiSeat normally afterwards. The app does not need ASTER or a network RDP server.

Windows supports [one connected child session per PC](https://learn.microsoft.com/en-us/windows/win32/termserv/child-sessions). All profiles share that desktop. MultiSeat does not create simultaneous extra desktops for each profile.

This is a **beta**. The MSI has no Windows publisher signature. Clean installation, in-place upgrade and live gameplay have not been validated for this build. Keep backups of important work.

## Where the apps come from

MultiSeat only downloads an app when you ask. It checks Windows signatures and matches the expected signing certificates. It also checks the pinned Revolution file hash. Roblox setup can be reused for 24 hours from %LOCALAPPDATA%\MultiSeat\Installers. Revolution goes into its own version folder under %LOCALAPPDATA%\Programs\RevolutionMacro. Existing Revolution files are never overwritten.

If a publisher changes its signing certificate or the download fails, use the [official Roblox download](https://www.roblox.com/download) or [Revolution Windows guide](https://revolutionmacro.com/docs/getting-started/install-windows/), then select **Check again** or **Browse**. The [Revolution build used in 1.11.8](https://github.com/nosyliam/revolution-macro/releases/tag/v0.9d-hotfix5) comes from its publisher. The optional [setup kit](docs/setup-kit.txt) includes original, signed copies of the Roblox bootstrapper and Revolution executable. The MSI and automatic update only contain MultiSeat.

## Updates and privacy

MultiSeat checks for updates in the background every time you launch it, including through the Bee Swarm shortcut or inside Desktop 2. Opening the dashboard or viewer from the tray also checks. Switching focus does not. If a check is already in progress, MultiSeat uses that request. The main dashboard continues checking every 12 hours. To opt out or check manually, open **Settings → Updates**. GitHub receives the network request and app version. Profiles, passwords and clipboard contents stay off the update feed.

**Install 1.11.6 or later once.** The main dashboard downloads and verifies new builds in the background. Your game keeps running. The update takes effect the next time MultiSeat starts. Hiding the window keeps the current build open. To switch sooner, use **Settings → Updates → Restart MultiSeat** when Desktop 2 is idle. On older builds, quit MultiSeat and run the latest MSI once. Leave the JSON and .update files to the app. **Cancel** stops the current check or download. Use **Check now** to try again.

The launcher in Program Files verifies the signed app and its SHA-256 digest before each handoff. Each Windows account has its own cache in %LOCALAPPDATA%\MultiSeat\Updates. Windows Installed apps shows the original installer version. See Settings for the running version. Turning automatic updates off stops future automatic downloads. Already verified updates still apply.

Use **Help → Performance → Compare both** during steady gameplay. MultiSeat measures the viewer open and hidden for 15 seconds each, then leaves it hidden. The table separates app CPU, private memory and display stream rate. Stream FPS measures screen delivery. Open **Viewer performance** from the system tray to return to this page. MultiSeat flags restarts between tests, low available memory and a drop in stream rate of more than half during active display delivery. You can export a local text table without account names or paths.

Preferences live in %LOCALAPPDATA%\MultiSeat\Studio. Settings → Privacy lets you save the current Windows password for Desktop 2. A separate saved sign-in can launch apps as another local user. Both use Windows DPAPI. An unfinished connection pauses automatic sign-in until you replace the password. Anyone with access to your unlocked account could reuse a saved sign-in. Clipboard sharing is off by default. When enabled, both desktops can read the clipboard even when the viewer is hidden.

For troubleshooting use **Help → Diagnostics**. Review any report before sharing. Never post login details, private server links or AppData files in issues.

## Build and test

Use Windows, PowerShell 7 and the .NET 10 SDK. Run **./Studio/Build.ps1** as a standard user. It publishes a self-contained x86 client for x64 Windows and runs the offline checks. WiX 5 with its UI and Util extensions is required to build the MSI.

[Testing notes](Studio/Checks.txt) · [Release process](RELEASING.md) · [MIT license](LICENSE)

The interface uses [Lucide](https://lucide.dev/) icons under the [included licenses](Studio/Lucide-LICENSE.txt). The navigation and grouping draw on [PowerToys](https://github.com/microsoft/PowerToys/tree/main/src/settings-ui), [WinUI Gallery](https://github.com/microsoft/WinUI-Gallery) and [Linear’s design notes](https://linear.app/now/how-we-redesigned-the-linear-ui).

MultiSeat is an independent project. Roblox, Bee Swarm Simulator and Revolution Macro are separate products. The terms of their respective publishers apply. Follow the rules of the services you use.
