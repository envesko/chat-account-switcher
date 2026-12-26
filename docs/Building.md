# Building a Chat Account Switcher developer preview

Run these steps in the source folder on Windows x64. Use Windows PowerShell 5.1, .NET Framework 4.8, a .NET SDK with Roslyn, and Python 3.9 or newer. The scripts use `dotnet` and `python.exe` from PATH. A short checkout path helps keep nested Windows test paths usable.

## Create a local candidate

```powershell
.\release.ps1 -PrivateDesktop
```

For a new preview, update the informational and file versions in `src\AssemblyInfo.cs` together. The offline setup simulator derives its next sample version from that preview. The Windows icon is stored in `assets\App.ico`. To regenerate it after an artwork change, run `.\assets\Build-Icon.ps1`. The generator validates each of the seven sizes before writing the file.

The script reads the preview version from `src\AssemblyInfo.cs`. It copies source, artwork, build scripts, checks and public documents to a fresh folder under `artifacts`. The build runs there, so leftover executables, screenshots and reports in the source folder cannot become release inputs. The terminal prints the build folder at startup. Keep it for local troubleshooting.

Both modes compile the native programs, installer and offline demos. They run the manager and setup suites, verify the embedded programs, check Windows Settings test verdicts, write a scratch shortcut, and test the package boundaries using generated files. Migration checks that require older program files report skips on a clean build.

The `-PrivateDesktop` switch also exercises the extracted manager demo, native dialogs and setup demo on a separate Windows desktop. A session that permits private desktops is required for these checks. Omit the switch for a build without those three UI exercises. Neither mode installs Chat Account Switcher, opens ChatGPT, starts Windows Sandbox, uploads anything or tests a real sign-in. Keep those test results separate.

To repeat the [endpoint measurements](Traffic.md#what-we-measured), run the following in Windows PowerShell.

~~~powershell
.\release.ps1 -PrivateDesktop -MeasureTraffic
~~~

This optional check needs access to the Windows TCP and UDP providers in the StandardCimv2 namespace. It tests the observer with temporary loopback sockets, then queries only the private desktop test process for each scenario. During sampling, the demos pause longer between actions. Look for five socket summaries with nonzero sample counts. Investigate any observed endpoints. The script stops if the controls fail or a scenario has no complete readings.

## Identify the deliverables

The command prints an installer SHA-256 and a verified folder under `dist`. Folder names include the version, Windows x64 target and the first 12 hexadecimal digits of the SHA-256 of `SHA256SUMS`. A second run with identical output checks and reuses that folder. Different output gets its own folder. Existing releases stay intact.

- `ProfileSetup.exe` is the unsigned installer. Its adjacent `.sha256` file covers the installer alone.
- The main directory includes the README, quick start, privacy guide, support and private reporting instructions, release notes and MIT license. The `screenshots` folder contains the two fictional demo renders shown in the README.
- `demos` contains separate ManagerDemo and SetupDemo ZIPs plus their checksums. Each ZIP has one offline preview executable, one HTML gallery and one guide.
- `SHA256SUMS` lists the relative paths and hashes of all other files.

Only the candidate folder contains the intended release files. Keep source staging, reports, archives of previous builds and any account data out of the download. Save the exact Windows, Desktop and toolchain versions alongside acceptance results.

Check both offline galleries in the packaged ZIPs. The [capture helper](../tests/GalleryCapture.cs) expands the outer form for screenshots. The profile list examples use a consistent work area so a short build screen cannot hide a sample account. The app still measures the current display on refresh. Fonts and system colors can vary between Windows environments.

The build also runs the [guest driver preflight](GuestTesting.md) against the staged installer without starting Windows Sandbox. It checks the installer digest, guest scripts and embedded programs. Run guest scenarios separately. The [accessibility checklist](Accessibility.md) separates automated coverage from manual checks.

## Verify an existing candidate

Pass the complete folder path printed by the build. Verification checks the installer metadata, embedded program names, exact download and ZIP contents, and all recorded hashes. It does not run the installer.

```powershell
$folder = Read-Host 'Path to the Chat Account Switcher release folder'
.\release.ps1 -Verify $folder
Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $folder 'ProfileSetup.exe')
```

Compare the installer hash with an independently recorded reference for the tested build. Keep the download and its checksum together. The preview has no signing certificate.

To exercise just the release packager with temporary synthetic data, use `python.exe .\verify\ReleaseCheck.py`.

## Check the files for publication

In a Git checkout, run the following before you publish.

~~~powershell
python.exe release_privacy.py
python.exe verify/PrivacyCheck.py
~~~

Both Windows workflows check the tracked files. Release packaging also checks the installer, ZIP and nested demo files before upload. Review screenshots, text, binary resources and Git history separately. Pattern checks cannot establish authorship, identify every personal detail or clear redistribution rights.


## Rehearse delivery offline

After building in a clean checkout, run the same packaging checks as a pull request. The first command creates `release-assets` from the single staged release in `dist`. The second simulates an interrupted upload, recovery and publication checks using temporary copies of those files. Neither command contacts GitHub.

~~~powershell
python.exe -B release_assets.py stage-local
python.exe -B verify/DeliveryCheck.py release-assets
~~~

Keep earlier downloads intact. Use a fresh checkout for another build. See the [release procedure](Release.md) for tag and publication checks.
