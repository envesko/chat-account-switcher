# Where Chat Account Switcher keeps data

Chat Account Switcher separates ChatGPT Desktop profiles inside one Windows user account. Anyone with access to that Windows account may be able to open signed-in profiles or read local files. For different people, use separate Windows accounts.

## Stored on this PC

- The profile list, appearance, shortcut preferences, setup records and application files live in `%LOCALAPPDATA%\Envesko\ChatGPT Launchers`. Migration backups contain earlier application files.
- Each new profile uses a separate folder under `%LOCALAPPDATA%\Envesko\Profiles`. Earlier profiles can also use `Codex Desktop` and `ChatGPT Second` under the Envesko folder. ChatGPT stores local data, including sign-in state and settings, in these folders. Treat their contents as private.
- Chat Account Switcher records launcher status, package checks and process information locally. The recovery helper appends operational events to a local log. Thread Guard replaces its previous status with the latest time, link category and decision. Its status record omits callback URLs and sign-in codes.
- Chat Account Switcher uses Windows shortcuts, the Installed apps list and optional handler registration. Only the user selects a Windows default.

When checking for running apps, the switcher asks Windows for process owners. It uses these in memory to distinguish Windows accounts. It checks executable paths and launch arguments against the selected profiles. It does not save account identifiers or command lines in its status files or reports.

## Connections and reports

Chat Account Switcher has no analytics or automatic diagnostic upload. ChatGPT and your browser communicate with their services under those services' own policies. Thread Guard receives browser links when selected as the handler. Choose the running profile where you started the reconnect and leave it open. Desktop routes the return by profile folder. If the window closes during the handoff, Desktop may reopen that profile. Cancel if you cannot identify the right window.

**View report** shows the entire diagnostic report. It includes app and Windows versions, the Store package result, Thread Guard status, update recovery preference and active profile count. It excludes paths, profile names, callback links, credentials and logs. **Save report** writes a new text file to a location you choose. Use a local folder if you do not want a sync service to copy the file. You decide whether to share it.

## Retention

Archiving keeps the profile available for restoration. Removing or forgetting a profile can leave data behind without a way to reimport that custom profile. Uninstall keeps the catalog, profile data, sign-ins and diagnostic files. Reinstalling can make retained profiles available again.

To end a session, sign out in each ChatGPT profile before removing it. Keep any files you need. Never attach a profile directory, setup journal, migration backup or browser return link to a bug report.
