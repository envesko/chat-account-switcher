# Chat Account Switcher 0.3.0-preview.6

Unsigned developer preview for Windows x64. Use a disposable Windows account for evaluation. Keep the installer and its matching checksum for repair.

## Corrected offline galleries

The setup guide now shows the complete **Done** and **Connection check** buttons. The high contrast reconnect example includes the space below **Cancel**. Both galleries capture the entire form even when the Windows build machine has a short display. Long profile lists still show how scrolling works.

If you already use preview.5, keep your installation. Download and verify the Windows x64 ZIP, extract it and open the `demos` folder. Extract the ManagerDemo ZIP for `Gallery.html` or the SetupDemo ZIP for `Screens.html`. Both galleries work offline without running an executable.

The capture change runs only during the build. Profile storage, browser routing, shortcuts and installer behavior are unchanged.

## Changes introduced in preview.5

- The setup guide explains shared Windows access, retained sign-ins and optional browser handoffs before you create a profile.
- **Connection check** shows what the detected ChatGPT package and link settings support. Use the [recovery guide](SUPPORT.md#after-a-chatgpt-update) if a Store update interrupts a launch.
- Optional update recovery now recognizes signed MSIX updates when Windows links the start and completion events. It checks for a newer ChatGPT version before reopening profiles.
- Find **Chat Account Switcher** in Start, Settings and the browser connection picker. New registrations appear as **Chat Account Switcher Thread Guard**.
- Use Tab to reach the icon and color choices. Move between choices with the arrow keys. Refresh with F5 without losing your place in the profile list.
- The editor gives a reason when it rejects a profile name. Keyboard focus and highlighted text are easier to see. The reconnect picker describes which profile will receive the connection.
- The Windows test tools now check the exact release installer before starting a guest. The package includes offline demos, screenshots with fictional profiles and a private reporting guide.
- Launch and update recovery check which Windows account owns each ChatGPT process. Launchers sharing one profile list check again before starting Desktop. Update recovery skips profiles removed mid-run and stops a stalled package query.
- Uninstall keeps shortcuts with edited icons. Setup checks the Windows link handler again during removal and rollback. Recovery can restore a file lost during replacement from its verified backup.

## Compatibility and limits

The program filenames, profile folders and Windows protocol identifier are unchanged. Existing independent link handlers keep their registration. The original ChatGPT shortcut opens the default app. Thread Guard is optional. When selected for Codex links, it blocks direct browser links to threads.

Keep the initiating window open through a reconnect. Thread Guard checks the process again before delivery. Desktop routes by profile folder and may reopen that profile if the original process exits during the handoff. Check the connection before starting another request.

Use a fresh installation for this preview. Upgrades between preview versions are outside the supported test group. If you depend on an earlier setup, keep it. A new Desktop version may change how profiles launch.

## Test coverage

An earlier build ran two signed-out windows side by side in a disposable Windows guest. Both returned after a manually deployed, Store-signed ChatGPT update. The third profile stayed closed. The guest also covered synthetic browser returns, repair, removal through Windows Settings and reinstall with retained sample data. The process and setup changes above came later. See the [gallery checks and earlier Windows results](https://github.com/envesko/chat-account-switcher/blob/v0.3.0-preview.6/docs/Acceptance.md) and [preview.5 network measurements](https://github.com/envesko/chat-account-switcher/blob/v0.3.0-preview.6/docs/Traffic.md).

A dedicated standard account, real sign-ins and provider reconnects, automatic delivery through Microsoft Store, Narrator and mixed-display use still need verification. The [quick start](QUICKSTART.md) covers manual recovery, repair and uninstall. Uninstall preserves local profile data and sign-ins.
