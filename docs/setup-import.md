# Testing the setup kit importer

The 1.11.10 preview accepts the original [1.11.8 Windows Setup Kit](https://github.com/neezie1/MultiSeat/releases/download/v1.11.8/MultiSeat-1.11.8-Windows-Setup-Kit.zip). Save it to a local fixed drive. An extracted folder, a repacked ZIP or a GitHub source archive will fail verification.

## What changes on the PC

- Under the current account, MultiSeat checks the whole archive against a SHA-256 value built into the app before opening its contents. The file remains open for reading throughout the import.
- MultiSeat checks for existing app installations and reads only the entries for missing apps. Imported files go through the same publisher checks as direct downloads. The MSI inside the archive is ignored.
- Revolution goes under `%LOCALAPPDATA%\Programs\RevolutionMacro\v0.9d-hotfix5`. Roblox setup goes under `%LOCALAPPDATA%\MultiSeat\Installers`. Choose **Run installer** and confirm to install Roblox. Internet is required for Roblox setup and may be needed for Windows publisher checks.
- For a separate Windows account, open the launcher as that user in Desktop 2. The ZIP must be accessible to that user. The launcher imports only missing apps in the selected profile.

## Repeatable checks

Run `MultiSeat.exe --check-headless` and `MultiSeat.exe --stress` as a standard user. A zero exit code means success. These checks use temporary data. They cover cancellation, incomplete archives and ZIP button visibility without downloading apps.

For a full import test use a disposable standard user account. Keep Roblox closed and save the original ZIP in Downloads.

1. Check that a truncated file and a file with the same length but changed bytes are rejected. Neither should create an app.
2. Select the original ZIP. Compare the two files with the [published checksums](https://github.com/neezie1/MultiSeat/releases/download/v1.11.8/Setup-SHA256.txt). Both should have a Zone.Identifier with ZoneId=3. Neither should run automatically.
3. Confirm that the app list reports Revolution installed and offers **Run installer** for Roblox. A repeat import within 24 hours should preserve the cached installer timestamp.
4. Repeat with Roblox already installed. Only Revolution should be added. Check both light and dark themes and resize the setup window.

## Preview results

On one PC we timed 41 scans after three warm-up runs per case. Each folder held a synthetic executable with a distinct timestamp. Every scan had to select the newest valid executable.

| Version folders | 1.11.9 median | 1.11.10 median |
| ---: | ---: | ---: |
| 1 | 1.62 ms | 1.52 ms |
| 10 | 7.32 ms | 2.01 ms |
| 60 | 41.37 ms | 4.85 ms |

The improvement was largest with many old version folders. These measurements cover app discovery only. Game FPS and honey production were outside the test.

The [setup checks](../tests/SetupChecks/Program.cs) run on Windows with the .NET 10 SDK. Build Studio in Release for win-x86. Run the SetupChecks project with the full path to the built MultiSeat.dll as its first argument to benchmark discovery. Supply the original kit ZIP as a second argument to test imports instead. Both checks use temporary files. Neither starts the bundled apps.

The preview uses application version 1.11.10. Future automatic updates must have a higher three-part version.
