# Chat Account Switcher acceptance matrix

The local build and the Windows acceptance run answer different questions. Keep the SHA-256 of the exact installer with each result. Record the Windows build, account type, ChatGPT Store version and browser version when relevant. Use sample names and avoid screenshots of signed-in accounts, callbacks and consent pages.

See the [release plan](Roadmap.md) and [Windows guest instructions](GuestTesting.md). Keep the [accessibility evidence](Accessibility.md) with the results.

## Check the build

Run the [build procedure](Building.md) from the feature checkout. Keep the output folder, test transcript and manifest together locally. The installer file in the staged release must have the same SHA-256 as the one built and tested. Check the release folder again after copying. Review both offline demos from their ZIPs.

The extracted manager demo tests import, a skipped profile, an independent startup setting, simulated reconnection, guide cancellation and the sample connection check. The setup demo uses inert files. A private desktop can exercise Windows paint and focus without using the owner's profile windows. These checks do not exercise the Windows Store, a real provider or a user-selected link association.

## Check Windows on a disposable standard account

| Scenario | Expected outcome | Current acceptance |
| --- | --- | --- |
| Clean installation | Correct prerequisite, Start entry, Installed apps record, all optional settings off. Cancelling setup leaves no installed files. | Pending |
| Guide | Dismiss with no changes. Return in Settings. Create Personal, Business and a third custom profile. Skipping an import preserves the old folder. | Pending |
| Parallel use | Start both shortcuts at once. Sign in separately and restart. Verify each icon, session and window. Confirm opening a stock window leaves existing profiles and other desktop clients alone. | Pending |
| Browser return | Test the Windows default with the handler absent, registered and selected. Reconnect from each account. Test cancellation, closed windows and a blocked synthetic thread link. | Pending |
| Update recovery | Use a real Store update with two profiles open and one closed. Reopen one manually during recovery. Each previously open profile should return once. Also test cancellation. | Pending |
| Recovery and removal | Repair a missing launcher, recover interrupted setup, change the selected default before removing, uninstall from Settings and reinstall. Verify retained profile data and absence of new temporary executables. | Pending |
| Accessibility | Check keyboard order, Narrator, high contrast, text enlargement and moving windows between differently scaled displays. Try a redirected desktop and shortcut conflicts. | Pending |
| Migration | Use a supported older hand-built installation with its original chooser and default handler. Restore after editing profiles and confirm the original programs and later profile changes survive. | Pending |

A manually deployed Store-signed package can verify package integration in a guest. It cannot confirm actual Store delivery. Record Settings as incomplete if Windows only permits the registered uninstall command. Earlier migration reports refer to other binaries.

## Before external testing

- Choose a canonical project download, verify name availability and confirm the support and private reporting channels. Put the project's verified download and reporting links in the release listing.
- Share the exact installer checksum independently of the download. Do not publish the source staging directory, historical test fixtures, installed copies, Store packages or logs.
- Start with a small developer group. Stop distribution on profile mix-ups, unexpected launches, sign-in loss, a misrouted callback or a failed restoration. Keep the same installer available for repair and document any limitation before resuming.
- Code signing and upgrades between Chat Account Switcher releases remain deferred. Avoid offering this candidate to people who rely on an existing setup-managed preview.
