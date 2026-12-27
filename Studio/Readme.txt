MultiSeat 1.11.17 beta  |  Bee Swarm Simulator  |  Windows x64

Start here

1. Install MultiSeat once. Open Set up and keep your current Windows
   account, or use Change account to choose a separate app sign-in.
2. Review the detected apps. Get Roblox downloads the signed installer.
   Confirm before running it. Install beside Revolution saves the verified
   app for this account. No reinstall is needed for detected apps.
   Have the 1.11.8 Windows Setup Kit? Choose Use setup ZIP and select the
   original ZIP in Downloads. This adds missing apps for the current user.
   For Roblox, choose Run installer and finish the online setup.
3. Select Save and continue. Enable and open Desktop 2 if prompted.
   Windows may ask for your current Windows sign-in.
4. In Desktop 2, double-click MultiSeat - Bee Swarm. If you chose another
   Windows user, sign in as that user in the launcher. Use Get, Browse
   or Use setup ZIP for apps missing from that account. The ZIP must
   be readable by that user. After Browse, choose Remember location to
   reuse a file on this Windows account. Forget location restores automatic
   detection without deleting the app. Use it if Roblox changes folders.
5. Choose Launch both apps. Check your Roblox login. Once Bee Swarm
   loads, press Start in Revolution. Close any idle copy on Desktop 1 first.
   When launching both, MultiSeat waits for a visible Roblox window.
   If Roblox takes longer, choose Check again, then Launch Revolution.

Roblox setup stays in %LOCALAPPDATA%\MultiSeat\Installers and can be
reused for 24 hours. Revolution is installed in a separate folder under
%LOCALAPPDATA%\Programs\RevolutionMacro. Setup never runs Revolution.
If verification fails, use the publisher page and check again.

Use the profile menu in Next launch to switch saved settings. The panel
shows your choices as you go through setup. Open apps stay signed in.

Viewer controls

Ctrl+1 to Ctrl+4 switch pages outside editing and sign-in. F1 opens Help.
Settings > Privacy on the main desktop has two separate sign-ins.
Desktop 2 sign-in is optional. If Windows prompts on each connection,
choose Save password and use the current Windows account password (not a
PIN). The password is used on the next local connection. Windows may
still ask you to sign in. Replace or forget it here if it stops working.
If a connection does not finish, automatic sign-in pauses. Replace the
password in Privacy to enable it again. Forget removes it.
Saved app sign-ins apply to alternate users inside Desktop 2 only.
Windows DPAPI protects passwords for the current user. Anyone using your
unlocked account can reuse them. Forget them before uninstalling.
With Macro mode, Background mode and minimise to tray enabled, hiding the
viewer also hides the idle Overview. Other dashboard pages stay open.
Frame saving leaves the display stream active for Revolution. If an app
starts after hiding, detection runs on the next session health check.

Help > Performance compares the viewer open and hidden. Click Compare both
during a steady activity. The viewer opens, then hides and stays connected.
Each sample runs for 15 seconds after a short settling period. You can also
measure either view separately. Switching pages or views stops a test.
CPU percentages are shares of the entire PC. App rows cover the Roblox
player and Revolution processes in Desktop 2. Memory shows private bytes at
the end of each sample. Stream FPS measures the Windows display stream, not
game FPS. Save results writes a local text table without account names.
Sampling stops when the test ends. Use Show viewer to return to the game.
The system tray and Desktop 2 menu also have a Viewer performance shortcut.
The page flags app changes, a large drop in display delivery and low free
RAM. Repeat with the same apps running if a comparison is inconclusive.

Mini view keeps Desktop 2 above your other windows. Drag its title bar
to move it. Full view restores the previous size. The game keeps the
same resolution. Hide to tray or X hides the viewer while connected.
Click the tray icon to return. Right-click to open the dashboard.
Disconnect and Quit can interrupt the game. Shut down Desktop 2
signs out that Windows session and closes its apps. Save work first.

Profiles and accounts

Windows allows one connected local child session. Profiles select
how apps launch in that shared desktop. Changing profiles cannot move
a running game to another account. Close the old apps, choose the new
profile and open MultiSeat - Bee Swarm inside Desktop 2 again.
The Windows account, Roblox sign-in and Revolution preset are separate.

+ Create New Desktop Account opens Other users in Windows Settings.
Create a standard local user with a password. Return to MultiSeat and
select it. Sign in to that user once to install missing apps if needed.
Both Start and desktop shortcuts respect your selected profile.

Display and resources

Use 1920 x 1080 for AI Gather. MultiSeat requests 100% scaling inside
Desktop 2. Check Windows display settings if detection fails. Optimise
pauses background charts. Optional frame saving requires a graphics test.
Disable frame saving if detection suffers. Both desktops share CPU,
graphics and RAM. Process status does not measure macro progress.

Privacy and requirements

This unsigned beta includes the .NET Desktop runtime. The x86 app runs
on x64 Windows with child sessions and the Microsoft RDP client control.
Run MultiSeat normally. Changing the PC-wide child-session setting needs
administrator approval. Network Remote Desktop is not required.
Roblox and Revolution are separate downloads. Follow their service rules.

The local session shares files and settings with the parent Windows
user. Clipboard sharing starts off. When enabled, apps on both desktops
can read copied data even when hidden. Avoid copying secrets.
Profiles, remembered app paths and theme preferences stay in %LOCALAPPDATA%\MultiSeat\Studio.
Optional launcher passwords use Windows DPAPI for the signed-in user.
Anyone with access to an unlocked session can reuse a saved sign-in.
Do not share your AppData folder. Share only the installer.

Macro mode

In Settings > Viewer, enable Macro mode before opening Desktop 2. It
starts the local picture at up to 960 x 540, requests fewer Windows
effects and waits until you finish dragging an edge to refit the picture.
Resize or maximise it for a closer look. The selected Desktop 2 resolution
and 100% scale request are unchanged. Mute is separate and optional.
Both apply on your next connection. Use the standard viewer if you
prefer full-size startup. Performance depends on your PC and workload.

In Settings > Viewer > Close apps in Macro mode, choose optional apps
and save the selection. Nothing is selected by default. Each PC checks
its own Start menu, registered apps and running programs for your account.
Search by name or folder path. Press Esc to clear the search. Filter by
Desktop 2, Running or Selected, or use Browse for a portable desktop app.
Your selections survive searches and filter changes. Cancel discards edits. Some Store apps and background-only
tools have no accessible desktop executable or main window.
Selections stay local to your Windows profile. If an app moves after an
update, scan again and select its new location. Remove missing clears
unavailable selections. When launching
Roblox or Revolution in a connected Macro mode viewer, check the open windows
in the launch confirmation. Save work before confirming. You can also
choose Clean up now inside Desktop 2 on the Launch apps page or under
Help > Desktop 2 resources. Use the same Windows user as the viewer.
The Desktop 2 filter shows detected apps there in order of private memory.
Numbers come from the last scan and do not predict how much RAM will be
freed. Uncheck an app to keep it open this time or choose Keep all open
before launching. These changes do not edit your saved choices.
Each request targets one reviewed main window per selected app in Desktop 2.
A replacement process or changed window is skipped. Scan again to review it.
Apps without a window are skipped. Apps may prompt or stay in the tray.
To turn cleanup off, clear the selection and save it.

The launcher can exit after it sees both app windows. Uncheck the box
on the launch screen if you want it to stay open. Use Help > Desktop 2
resources for a memory snapshot. Inside Desktop 2, save your work before
requesting an optional app to close. It may stay open in the tray.

Updates

MultiSeat checks github.com/neezie1/MultiSeat each time you launch it or
reopen it from the tray. The main dashboard also checks every 12 hours.
You can turn this off in Settings > Updates. GitHub
sees your IP address and app version. No profiles or passwords are sent.
Settings > Updates shows download progress. Cancel stops this check or
transfer. Check now retries it. Restart only when Desktop 2 is idle.
Starting with 1.11.6, the installed dashboard downloads signed app updates
into %LOCALAPPDATA%\MultiSeat\Updates. Each Windows user has their own cache.
Updates take effect on the next full start. Hiding to tray keeps your game
running on the current build. Use Restart MultiSeat in Updates when idle.
Checks can be turned off. A verified update already downloaded still applies.
The MSI version in Windows may differ from the version shown in the app.
This beta has no Authenticode signature.

Remove saved data via Settings > App data > Reset data before uninstalling. Quit
from the tray and uninstall from Windows Installed apps. Disabling
child sessions is optional and affects other programs on this PC.

https://learn.microsoft.com/windows/win32/termserv/child-sessions
https://www.roblox.com/download
https://revolutionmacro.com/download

Navigation

The sidebar switches to icons in smaller windows. Hover for labels and
shortcuts. Use Tab to focus the CPU chart and the arrow keys to inspect
samples. The theme switch is near the bottom of the sidebar.
