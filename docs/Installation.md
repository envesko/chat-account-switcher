# Install, repair or remove Chat Account Switcher

Chat Account Switcher 0.3.0-preview.6 is an unsigned Windows x64 developer preview. Start and Installed apps both show Chat Account Switcher. See the [quick start](../QUICKSTART.md) for first-run setup and [support](../SUPPORT.md) for the connection check. Use a disposable Windows account for native tests. The [offline demo](SetupPreview.md) uses fictional profiles and simulated settings.

## Unsigned developer preview

This preview supports fresh installation, repair of the same version and migration from recognized older installations. Upgrades between managed preview versions are deferred.

**Download notice.** This developer preview is unsigned. Windows may show an unknown publisher warning or block the file. Use the official project download and compare the SHA-256 value with the one published for that release. If the values differ or your device blocks the installer, stop. Leave Windows protections enabled. See [Microsoft's SmartScreen guidance](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation).

Run this command in the download folder to check the file without launching it.

~~~powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\ProfileSetup.exe
~~~

A matching hash confirms the file matches the reference copy. It does not identify the publisher.

## Install

The native installer applies to the current Windows account. It expects a compatible Microsoft Store installation of ChatGPT. It checks the package family, registration status, Store signature type and files required by the launcher before setup proceeds. It never starts ChatGPT to do this check.

Setup places Chat Account Switcher, the launcher, Thread Guard, the recovery helper and a copy of setup under %LOCALAPPDATA%\Envesko\ChatGPT Launchers. It registers a Windows Installed apps entry and adds Chat Account Switcher to Start. Opening the manager after installation is a separate choice. On a clean first run, use **Set up Chat Account Switcher** to review a template, or close the guide and choose **Add profile**. Import recognized profiles if offered.

For a fresh installation all three options start off.

| Choice | Effect |
| --- | --- |
| Desktop shortcut | Adds a shortcut to the manager. The profile editor controls shortcuts for individual profiles. |
| Reopen profiles after updates | Starts the recovery helper with a profile. It tracks the profiles open before a Store update and attempts to reopen eligible ones afterward. |
| Offer Thread Guard for Codex links | Registers a choice in Windows Default apps. To use it, search for the codex protocol there and select Thread Guard. Reconnect prompts for a profile and browser links to individual threads are blocked when Thread Guard is the handler. Setup never selects a default. |

## Repair or change settings

If a shortcut location is unavailable, leave that option off. Setup still checks the locations it needs to create or remove existing managed shortcuts. Each profile has its own shortcut preferences.

Run the same installer again or use Modify in Windows Installed apps. Choose **Repair** and review the saved choices before confirming. A newer installer may offer **Upgrade**. Upgrading between releases is outside the early preview's support scope. The installer refuses downgrades.

Setup checks its installation record and the recorded launcher and icon for each listed profile. It restores missing managed files and shortcuts. It stops on conflicting programs or shortcuts. It leaves the profile list, profile names, icons selected by the user, startup choices and account folders in place. Archived profiles stay archived.

Setup never stops a running process. If setup says it is busy, wait for open manager windows, callback prompts or background recovery to finish. The recovery monitor usually exits about two minutes after the last profile closes. A pending update can keep it running longer. Defer maintenance if those sessions are still needed.

### Missing profile folders

Restore the original profile folder and its contents if possible. Press F5 in Chat Account Switcher and run Repair. If the folder disappeared while Chat Account Switcher was uninstalled, reinstalling can restore the manager without creating shortcuts for an incomplete custom profile.

If you no longer need a missing custom profile, open its menu and choose **Forget profile**. This permanently removes the list entry and its verified shortcuts. Any remaining files stay on disk. The manager cannot import the forgotten entry again. Cancel is selected by default. Wait for ChatGPT and its launchers to close before confirming.

An inaccessible folder or a busy window alone does not enable this action. The original built-in profile locations require restoration. Setup stops before removing an installation with incomplete listed profiles.

### Opening profiles during an update

Start requests wait for a previous launch to finish. If the wait expires, try the shortcut again after the first window finishes opening. During update recovery, a verified window already running the new version counts as restored. Unrecognized windows and older versions still block recovery.

## Migrate a hand-built installation

Use **Try migration** in the [offline demo](SetupPreview.md) to try this process without changing Windows. The following instructions describe the native candidate for a disposable Windows account.

1. Keep the earlier installation and its profile list together. Run setup from outside the installation folder when the manager, launcher, connection picker and recovery helper are idle. Setup does not close them.
2. Look for **Migrate Chat Account Switcher**, the earlier build and the number of listed profiles. Review the options. Recovery starts on because the earlier launcher reopened profiles after updates. When the existing Thread Guard points to the installed helper, setup leaves that registration and Windows defaults alone.
3. Choose **Migrate** to proceed. **Cancel** leaves the installation unchanged. Setup saves the four original programs in the **Migration backup** folder beside the manager before replacing them. Keep this folder through repairs and upgrades.
4. Verify the chooser, personal and business shortcuts, reconnect and blocking of browser links to individual threads. Keep the downloaded installer available for recovery.

Setup recognizes three earlier builds by matching all four program hashes. They require a compatible profile list, folder markers and matching launcher and icon records. The two built-in profile locations can retain a launcher after removal from the list. Setup keeps those launchers compatible without adding the profiles back. Setup does not copy account contents, rewrite the profile list, change taskbar pins or take ownership of the original chooser.

If programs are mixed or missing, a profile record disagrees, or an old backup is left over, keep the installation intact and restore the matching original files before retrying. Never remove a setup record or backup to force a fresh install. Moving from a setup-managed 0.2.0 installation counts as an upgrade and is deferred.

## Recovery

Keep the downloaded installer. Setup writes a rollback record beside the installed programs before replacing them. A failed change triggers automatic restoration. If setup is interrupted, reopen the downloaded installer and choose **Recover**. This is also the recovery path if the Windows app entry disappeared during removal. Once recovery completes, reopen setup to retry. If a file changed separately after the interruption, recovery stops to preserve that change. Keep the record locally for review.

The rollback record is removed on success. It holds copies of affected application files and shortcut and registration data. It is not a backup of chats or sign-ins.

## Uninstall

Open Windows Installed apps and choose **Chat Account Switcher**, then **Uninstall**. Alternatively, run the current setup program and choose **Uninstall...**. The confirmation defaults to Cancel. If setup registered Thread Guard and it is the current handler, first choose a different app for the codex protocol in Windows Default apps.

**After migration**, uninstall restores the original programs, including the original automatic recovery behavior. The current profile list, renames, additions, startup choices and sign-ins stay in place. The old programs use the current launcher locations. The original Thread Guard registration stays independent. Setup verifies all four backup files before changing the installation. A damaged backup stops removal. The temporary rollback record covers restoration too.

**After a fresh install**, removal unregisters the entries managed by setup and removes its programs and recognized shortcuts. It keeps ChatGPT, the profile list, settings, local account files, sign-ins and diagnostic records. Reinstalling reconnects those retained folders to the manager. Uninstall is unsuitable for erasing account data. Resolve incomplete listed profiles before removing setup. When you uninstall from the installed copy of setup, close the final dialog to let cleanup finish.

### Cleanup after exit

Windows can keep the maintenance executable in use while its last dialog is open. Setup starts a hidden Windows PowerShell helper and waits for it to be ready before moving the executable to a unique temporary name. The helper waits for that setup process to exit. It checks the file against the installation record and removes only that copy. Earlier temporary files are left alone.

If the helper cannot start, setup rolls back. In that case use the downloaded installer of the same version from outside the installation folder to uninstall. If another application holds the temporary file open for more than five seconds after exit, or a policy terminates the helper, the temporary file can remain.

## Verification

Use the [Windows acceptance matrix](Acceptance.md) to check installation, repair, removal and recovery on the exact release you plan to distribute. Test sign-ins, real browser returns and Store updates separately from the offline demos.
