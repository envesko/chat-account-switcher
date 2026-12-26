# Troubleshooting Chat Account Switcher

## After a ChatGPT update

1. **Keep your profiles in place.** Save any work still open. If Windows says a file is in use, let the Microsoft Store finish the update. Avoid repeated launches, forced exits and changes to the profile folders.
2. Open **Chat Account Switcher** from Start. Choose **Settings > Setup guide > Connection check** and select **Check again**. Note the ChatGPT Desktop version and package result. If the version is unavailable, check the Store under the same Windows login.
3. If the package is missing or incompatible, finish installing or updating the official Store app and check again. If the result stays unknown or incompatible, stop here and report the version and result. Repairing the switcher will not replace ChatGPT.
4. If update recovery is enabled, let it finish. If Windows doesn't provide matching update events, recovery may stay silent. Once the new version is ready, open each missing profile once from the switcher. Check the account before posting or reconnecting. A profile you had closed before the update should stay closed.
5. If the wrong account appears, a sign-in is missing or a window opens twice, stop using that window. Cancel any browser handoff. Keep the original folders and installer, and use [private reporting](SECURITY.md). Never merge profile folders to recover a sign-in.

## When a reconnect stops working

Keep the initiating profile open. In **Connection check**, check whether Thread Guard is the default for Codex links. If you want it to handle reconnects, follow the [Windows association steps](QUICKSTART.md#route-browser-reconnects). A registration mismatch needs attention before you retry. Keep any independent handler you rely on until you know which program owns it.

Start a new request in the original window. Allow the browser return only for that request, then select the initiating profile. Cancel if you cannot identify it. Never paste an old callback into a browser or issue. If the wrong profile receives the return, stop and report it privately.

## Other symptoms

| What happened | What to check |
| --- | --- |
| The original ChatGPT window opened | Open **Chat Account Switcher** from Start and use a profile card. Replace any pin that opens the default app. |
| The Store package is missing or unavailable | Finish any pending Microsoft Store update. Check that ChatGPT Desktop is installed for this Windows account, then use **Check again**. |
| A second profile will not open | Wait for the first launch to finish. Check for a default ChatGPT window outside Chat Account Switcher. Save your work before closing it. |
| A profile is unavailable after an interrupted launch | Follow the [interrupted launch steps](#after-an-interrupted-launch). Keep the profile files in place. |
| The browser skipped the picker | Check the Windows default for `codex` and the browser's permission to open the handler. Choose the profile that started the reconnect. |
| A link to a thread did nothing | Thread Guard deliberately blocks direct browser links to individual threads. Open the thread in the client you use for it. |
| A shortcut disappeared | Use the profile menu to repair its shortcuts or run **Repair** in setup. Restore missing profile folders before removing the manager. |
| Setup says it is busy | Close the affected windows normally when you're ready. The recovery monitor usually exits about two minutes after the last profile closes. A pending update can keep it running longer. |
| Setup stopped while changing files | Keep the folder intact. Use **Recover** in the downloaded installer. Never delete the setup record or migration backup to force a reinstall. |

## After an interrupted launch

Save your work and quit ChatGPT Desktop and its launchers in each session of your Windows account. Reopen the switcher and try the profile again.

If the profile stays unavailable, Windows may be unable to identify who owns a running ChatGPT or launcher process. The switcher ignores processes that Windows confirms belong to another account. An unknown owner can still block reopening, archiving or removing the affected profile.

Leave other users' apps and your profile files alone. Retry after the process exits or Windows identifies its owner. If the problem persists, [report it privately](SECURITY.md).

## Report a problem

Open **Settings > Setup guide > Connection check > View report**. Review the report. In the installed application, **Save report** writes a new text file and leaves existing files alone.

For a preview supplied directly by a maintainer, reply through the same private channel. For reproducible, non-sensitive problems, [open a public bug report](https://github.com/envesko/chat-account-switcher/issues/new?template=bug.yml). Describe the action, expected result, actual result and whether this was a fresh install, migration or demo. Include only the diagnostic fields you are comfortable sharing.

For privacy or security issues, follow the [private reporting guide](SECURITY.md). Never send a browser callback URL, access code, account screenshot, launcher folder or raw log.
