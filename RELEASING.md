# Publishing a MultiSeat update

Use PowerShell 7 on Windows. The official feed is the latest published GitHub release in neezie1/MultiSeat. Only publish a build intended for all beta users on this feed.

1. Increment the three-part version in Studio.csproj and Installer.wxs together. Update the displayed diagnostics version and release notes. Use a fresh checkout, .NET 10 and WiX 5.0.2.
2. Run ./Studio/Build.ps1. Check both self-tests, inspect the MSI payload and verify the shortcuts. Keep unrelated executables, profiles and personal data out of the repository.
3. Copy the finished MSI into a separate release directory as MultiSeat-X.Y.Z-beta-x64.msi. Place the identical published MultiSeat.exe under Portable/ beside the MSI. Finalise all changes to the installer before signing the manifest.
4. From the maintainer account run ./New-ReleaseManifest.ps1 -Installer <path-to-msi>. It reads the existing Windows CNG signing key and writes MultiSeat.json and MultiSeat-X.Y.Z.update beside the MSI. Only the public key belongs in this repository. The manifest signature is separate from Windows Authenticode signing.
5. Before uploading, run the offline validation below with both the previous public client and the new client. Use trusted builds only.
6. Push the reviewed source. Create a GitHub draft release targeting the exact commit with the tag vX.Y.Z. Upload the MSI, MultiSeat.json and MultiSeat-X.Y.Z.update before publishing. Compare uploaded file digests against the local files. Publish the draft as Latest. GitHub prereleases are excluded from the latest download route.
7. Run the published MultiSeat.exe --verify-release and check the process exit code. Zero confirms the app downloaded and verified its public release without executing the installer.

Run from the repository root. Use the unpackaged client DLL for each version. The release folder must also contain the matching Portable/MultiSeat.exe. This check uses each client’s own public key, verifies the MSI, unpacks the signed app into a temporary file and checks that it matches the published executable.

~~~powershell
dotnet run --project tests/SetupChecks -c Release -- <built-client-dll> --release <release-folder>
~~~

Keep a secure, encrypted backup of the signing key outside Git. Changing the public key prevents older clients from accepting new manifests unless a transition build was distributed first. Forks must replace both the repository address and the verification key, and use their own installer identity.

## Automatic app updates from 1.11.6

The installed version remains the bootstrap and Windows feature helper. Preserve argument, mutex and wake-event compatibility. The update file contains a four-byte little-endian header length, a signed JSON header and one gzip stream. Sign the uncompressed executable using the MultiSeat.App.v1 domain. Keep shipping the legacy MSI manifest. Changes requiring machine-wide installation need a separate installer upgrade.

Run --verify-release from the published executable. It verifies the public MSI and compares the signed app payload with the running binary. Run --check to cover incorrect signatures, corrupted app content, oversized output, truncation and version mismatch.

## Release checks for 1.11.8

- Build with warnings as errors. Run --check-headless and --stress for background checks. Use --check separately when testing viewer and window activation.
- Check the first-run flow with neither, one and both apps. Verify that changing accounts defers detection to the target user. Test the compact layout and dark theme.
- Verify both publisher downloads in an empty test folder without starting either file. Confirm reuse, integrity checks and Internet zone marking. Keep third-party downloads outside source and release assets.
- On publisher signing changes, verify the new certificate against an official release before updating AppInstall.cs. For Revolution update the URL version, displayed version and SHA-256 together. Never disable Windows signature verification as a fallback.

## Release checks for 1.11.7

- Run --check for missing and installed apps, rescan, cancelled edits, saved choices, process identity and eligible windows.
- Open **Settings → Viewer → Choose apps**. Compare results with the Windows account's installed and running apps. Check that Codex is excluded even when the executable name is ChatGPT.exe.
- Confirm the installed 1.11.6 dashboard can stage the signed update from Latest. Restart only with Desktop 2 idle and verify the active version in Settings.

## Release checks for 1.11.5

- Built with warnings treated as errors and rendered 35 preview states. Checked the compact and wide cleanup settings.
- Covered empty, invalid and changed selections, cancel, save, clear, protected processes, owner and session filters, activation and disposal of the Macro mode signal.
- Exercised a real window close in an isolated test build with two disposable windows and a simulated Desktop 2 connection. No personal apps were targeted.
- Verified all eight MSI payload files and both Bee Swarm shortcuts. Ran standard and stress checks twice on the extracted executable.
- No live child-session sign-in, in-place upgrade, third-party app close or game performance testing in this release.

## Release checks for 1.11.4

- Built with warnings treated as errors. Rendered 33 preview states.
- Tested the launch and reopen paths with a simulated update feed. Covered the opt-out, manual checks, overlapping requests, a failed request, recovery and the Desktop 2 settings page.
- Checked the eight MSI payload files and both Bee Swarm shortcuts. Ran the standard and stress checks twice each on the extracted executable.
- Offscreen viewer checks covered size, DPI requests, remote audio, performance flags, mini view, resize completion, fallback polling and hidden frames. An isolated launcher with two sample windows exited after both appeared and left them running.
- Tested close eligibility with simulated owners and session IDs. No third-party user app was closed.
- No live Windows sign-in, in-place upgrade or gameplay testing for this patch. The periodic schedule was not left running for 12 hours.

## Release checks for 1.11.3

- Clean preview build, zero compiler warnings or errors, 32 UI renders and selected light and dark visual checks.
- Tested keyboard-focusable controls, compact and full sidebar states, CPU sample selection after resizing, CPU range selection, settings categories, profile filtering, setup changes, app discovery and path disclosure in the offline harness.
- Verified signed test data and rejected an unrelated signing key, altered metadata, malformed versions, untrusted destinations, truncated files and hash mismatches.
- Eight MSI payload files matched the release build. Verified the Start and desktop launch shortcuts.
- Portable preflight passed. Two runs each of --check and --stress on the extracted MSI executable returned zero.
- Clean installation, upgrade from an earlier installed version, Windows sign-in and live game operation have not been tested for this beta.
