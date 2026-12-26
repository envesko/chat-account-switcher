# Windows acceptance results

## 0.3.0-preview.6

### Offline galleries

On December 26, 2026, the Windows checks used fictional profiles and offscreen child forms on Windows build 26300. A simulated 720-pixel work area reproduced two screenshots from the published preview.5 ZIP byte for byte. The guide lost eight pixels from the bottom of its buttons. The high contrast reconnect example lost the space below Cancel.

| ManagerDemo image | Published preview.5 | Corrected capture |
| --- | --- | --- |
| Setup guide | 534 × 649 | 500 × 685 |
| High contrast reconnect picker | 666 × 637 | 632 × 674 |

The [capture helper](../tests/GalleryCapture.cs) uses the dimensions the form requested before Windows sized the window. It keeps scrolling inside the profile list. A regression check saves a scrolled guide and compares it with the unscrolled image. Another starts the connection screen with its footer focused and a reduced scroll area.

The large-text editor also lost part of its footer when the test capped the reported height at 748 pixels. The corrected capture measured 761 × 843 and kept 42 pixels below the buttons. The [manager tests](../tests/ManagerTests.cs) check this margin, the three sample profiles and the list's response to a change in available height.

To inspect the images without installing, verify the Windows ZIP and extract the demo ZIPs in `demos`. Open `Gallery.html` for 20 manager examples and `Screens.html` for 10 setup examples. The guest, network and accessibility results below apply to earlier builds.

## 0.3.0-preview.5

### Earlier Windows guest run

On December 26, 2026, we tested an earlier unsigned x64 installer built from `a40ccd4f386be1d1af08988df5e4d57daeb21715`. Its SHA-256 is below. The public build includes later changes to process checks, launching and setup. The guest results apply only to this earlier file.

~~~text
b1fa5357495fd90eee44bcc8761e8b958486bc02a8bddd1ef5e36c60fb3afb1e
~~~

The disposable guest ran Windows build 26100. The switcher ran with a limited token on an administrator account. Only Windows package deployment used elevated rights. The test used fictional profiles, signed-out ChatGPT windows and synthetic links. Windows installed Store-signed ChatGPT packages directly with `Add-AppxPackage`, from 26.1215.2850.0 to 26.1218.6710.0.

| Area | Observed in the guest | Still to verify |
| --- | --- | --- |
| Installation | All three options started off. Cancel left no app folder, shortcuts or registrations. Installation created the selected shortcuts and advertised Thread Guard without changing the browser choice. | Repeat on a dedicated standard account and with a redirected desktop. |
| First use | Dismissing the guide created no profiles and opened no app. The manager saved Personal, Business and Studio in separate folders. | Conflicts with existing user shortcuts. |
| Parallel windows | Personal and Business each opened a responsive window with a distinct data path, taskbar ID and icon. Studio and the default instance stayed closed. | Independent sign-ins, restart and deliberate use alongside a stock window. |
| Browser returns | Seven cases with profiles closed and five with windows open passed. Direct and nested thread links were blocked. Cancellation selected nothing. Each synthetic return went only to the chosen running profile. | Live browser defaults, provider consent and completed reconnection for both accounts. |
| Recovery | The update monitor reopened only Personal and Business after deployment. A log reader stopped during the first run. An independent check confirmed the windows, then a corrected driver completed an unattended repeat. Reapplying the older package opened no profiles. | Delivery through Microsoft Store, user cancellation and manually reopening a profile mid-update. |
| Repair and removal | Repair restored a missing Start shortcut and launcher. Uninstall through Windows Settings removed the owned programs, shortcuts, registrations and temporary executable. The catalog, three markers and six sample files kept their hashes. Reinstall retained the profile IDs. | A changed default handler and interrupted setup in a dedicated standard account. |

### Windows installer checks

The final interrupted-launch checks used an installer with SHA-256 `27b445e77a041f9eefee37d81c974e82f854bff59c09aa2a909e6b55bc2a4c0c`. Compare this value with the `ProfileSetup.exe` row in the SHA-256 table in the [GitHub release description](https://github.com/envesko/chat-account-switcher/releases/tag/v0.3.0-preview.5).

- On December 26, 2026, we tested empty and partial process records with fictional profiles. The manager kept a profile unavailable while a launcher or Desktop could still be running. Once the simulated processes exited, the profile could open again. A failed retry left no incomplete record in place.
- The test used the process status code from the packaged manager with simulated activity. We did not force a disk failure or a failed process termination. The [traffic check](Traffic.md#what-we-measured) measured this code separately from the earlier window tests.
- All three archived builds migrated and restored their files with sample data. The private registry test covered the selected link handler, repair, rollback and removal. Both offline demo programs matched the earlier build byte for byte.

### Earlier offline checks

The tests below ran on December 26, 2026, before the change to incomplete process records. The tested installer SHA-256 was `1d52b3d08dfa6cf6740bffd9734c4768df310d9cea6f06f75185cb704af88609`.

- Three archived builds passed local migration and restoration checks with sample data. Their binaries and private fixtures are excluded from the public source. Test a live legacy default handler separately.
- On Windows build 26300, 935 native window checks passed, including 35 [Windows accessibility and keyboard checks](Accessibility.md). Narrator, real Windows contrast themes and mixed-scale displays still need hands-on checks.
- Windows confirmed the test process owner and executable path. Simulated rows covered two Windows accounts and inaccessible processes. The switcher keeps unknown owners in scope regardless of session. If Windows cannot verify either the owner or the path of a possible helper, setup can report it as busy. A real fast user switch remains untested.
- Two simulated launchers shared a Windows file lock. A queued request saw the first launch and avoided a duplicate. A locked process record stopped the newly started test child. A pending archive or removal kept the profile listed.
- The setup tests restored a missing replacement from the journal and preserved a simulated Windows default selected during removal, disablement or rollback. A private registry hive covered the case where the shell reported a fallback. A real Windows shortcut with an edited icon remained in place.
- A stalled test query exited on timeout. A profile removed during a simulated update did not prevent recovery of the next profile. The guest script distinguished a reused process ID from the original process using synthetic start times.
- The reconnect picker rejected a changed process in simulated delivery checks. Desktop can reopen the selected profile if it exits during the handoff. A live provider return remains untested.
- The [endpoint measurements](Traffic.md#what-we-measured) cover offline demos and native dialogs. They exclude ChatGPT, browsers and live reconnects.

See the [release plan](Roadmap.md) and [Windows guest instructions](GuestTesting.md). Keep the [accessibility evidence](Accessibility.md) with the results.

## Check the build

Run the [build procedure](Building.md) from the feature checkout. Keep the output folder, test transcript and manifest together locally. The installer file in the staged release must have the same SHA-256 as the one built and tested. Check the release folder again after copying. Review both offline demos from their ZIPs.

The extracted manager demo tests import, a skipped profile, an independent startup setting, simulated reconnection, guide cancellation and the sample connection check. The setup demo uses inert files. A private desktop can exercise Windows paint and focus without using the owner's profile windows. These checks do not exercise the Windows Store, a real provider or a user-selected link association.

## Repeat the checks

Test the exact installer from the draft. Record its SHA-256, Windows build, account type, ChatGPT package and browser version when relevant. Repeat the scenarios above on a disposable standard account. Test the link handler absent, registered and selected, and try an older installation with its original chooser. Verify later profile edits survive restoration. Use fictional names and keep account screenshots, callbacks and consent pages out of reports.

## Before external testing

- Choose a canonical project download, verify name availability and confirm the support and private reporting channels. Put the project's verified download and reporting links in the release listing.
- Share the exact installer checksum independently of the download. Do not publish the source staging directory, historical test fixtures, installed copies, Store packages or logs.
- Start with a small developer group. Stop distribution on profile mix-ups, unexpected launches, sign-in loss, a misrouted callback or a failed restoration. Keep the same installer available for repair and document any limitation before resuming.
- Code signing and upgrades between Chat Account Switcher releases remain deferred. Avoid offering this candidate to people who rely on an existing setup-managed preview.
