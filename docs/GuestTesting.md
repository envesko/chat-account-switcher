# Windows guest checks

Use Windows PowerShell 5.1 from the source checkout. The [build procedure](Building.md) produces a staged release folder and prints the installer SHA-256. Keep the original build transcript. The same installer digest must identify the release, the staged guest copy and the installer inside Windows Sandbox.

## Check the candidate without starting Sandbox

The release build runs this check automatically. To check a copy, enter the path to the complete release folder and the SHA-256 recorded during the build.

~~~powershell
$folder = Read-Host 'Staged release folder'
$hash = Read-Host 'Installer SHA-256 from the build transcript'
.\release.ps1 -Verify $folder
.\verify\Sandbox.ps1 -CheckOnly -ReleaseFolder $folder -InstallerSha256 $hash
~~~

`-CheckOnly` checks the installer against the supplied digest, the adjacent checksum and the manifest. It copies the installer to a fresh test directory, verifies the copy, compiles the Windows drivers, parses the guest scripts and runs both installer metadata checks with reflection-only access to the installer. It never opens setup or starts a guest. The migration and fresh installation drivers check visible captions separately when they run inside a guest.

The offline driver check also recognizes the previous preview.4 product metadata. Use the matching source checkout for full release verification and guest runs.

## Run on a dedicated Windows test machine

Use the current build with Windows Sandbox and its CLI available. The following command starts a disposable guest with networking and clipboard sharing disabled. Provide a local, official x64 ChatGPT Store package. Do not put that package, installation data or guest reports in a public download.

~~~powershell
$package = Read-Host 'Path to a signed ChatGPT MSIX'
.\verify\Sandbox.ps1 -Fresh -ReleaseFolder $folder -InstallerSha256 $hash -StorePackage $package
~~~

Add `-PrepareOnly` to stage inputs without launching a guest. For the update scenario, add `-UpdatePackage` followed by the path to a newer signed ChatGPT MSIX. The fresh test requires 2 GiB for the guest, or 3 GiB with an update, plus 2 GiB reserved for the host. Migration tests without `-Fresh` require separate archived development fixtures unavailable in a public checkout.

The fresh test cancels setup after selecting the optional features, checks for changes, then installs. It dismisses the guide and returns through Settings to create Personal and Business from presets. It adds Studio through **Add profile**. It turns off opening ChatGPT during profile creation. It checks repair, Settings removal, retained files, reinstall and synthetic callbacks. If Windows Settings is unavailable, direct removal is recorded separately and the run remains incomplete.

The update test sends both profile shortcuts before waiting for either window. It checks that only the expected windows open, then tests synthetic callbacks and package deployment. This leaves live sign-in, real browser callbacks, automatic Store delivery and the standard Windows account checks in the [acceptance matrix](Acceptance.md) open.

Keep the printed results folder with the build transcript. Compare `results\installer.sha256` with the digest in the guest's `summary.txt` and the original build before assigning a result to the release.

## Optional migration samples

Keep generated samples in the ignored folder `artifacts/legacy`. Never use a signed-in profile, browser history or real account files. The normal release build and the fresh guest path do not need these samples.

The four programs in each matching set are `ProfileManager.exe`, `ChatDual.exe`, `ThreadGuard.exe` and `Recovery.exe`.

- The [isolated migration test](../verify/PrivateMigration.ps1) needs a two-profile sample in `sample`. Put the original `glass` program set in `sample/ChatGPT Launchers` with its fictional catalog. Include markers, launcher records, icons and backups in each sample profile. See the file list in the test script.
- The [migration guest](../verify/Sandbox.ps1) reads the fictional catalog, markers, icons and backups from `sample` and takes all four programs from `patch`.
- For optional compatibility tests with `build-setup.ps1 -Test`, place a complete program set in each build folder you want to test under `artifacts/legacy`. The [tests](../verify/MigrationTests.cs) recognize `glass`, `patch` and `preview1`. An absent folder skips that build. An incomplete set fails the test.

Keep all samples out of Git and the release downloads.
