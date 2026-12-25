# Troubleshooting Chat Account Switcher

| What happened | What to check |
| --- | --- |
| The original ChatGPT window opened | Open **Chat Account Switcher** from Start and use a profile card. Replace any pin that opens the default app. |
| The Store package is missing or unavailable | Finish any pending Microsoft Store update. Check that ChatGPT Desktop is installed for this Windows account, then use **Check again**. |
| A second profile will not open | Wait for the first launch to finish. Check for a default ChatGPT window outside Chat Account Switcher. Save your work before closing it. |
| The browser skipped the picker | Check the Windows default for `codex` and the browser's permission to open the handler. Choose the profile that started the reconnect. |
| A link to a thread did nothing | Thread Guard deliberately blocks direct browser links to individual threads. Open the thread in the client you use for it. |
| A shortcut disappeared | Use the profile menu to repair its shortcuts or run **Repair** in setup. Restore missing profile folders before removing the manager. |
| Setup says it is busy | Wait until you can close the affected windows normally. Recovery can remain active for up to two minutes after the last profile closes. |
| Setup stopped while changing files | Keep the folder intact. Use **Recover** in the downloaded installer. Never delete the setup record or migration backup to force a reinstall. |

## Report a problem

Open **Settings > Setup guide > Connection check > View report**. Review the report. In the installed application, **Save report** writes a new text file and leaves existing files alone.

For a preview supplied directly by a maintainer, reply through the same private channel. For a public source release, use the project's issue tracker for reproducible, non-sensitive problems. Describe the action, expected result, actual result and whether this was a fresh install, migration or demo. Include only the diagnostic fields you are comfortable sharing.

For privacy or security issues, follow the [private reporting guide](SECURITY.md). Never send a browser callback URL, access code, account screenshot, launcher folder or raw log.
