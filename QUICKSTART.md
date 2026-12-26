# Get started with Chat Account Switcher

Use a spare Windows account for this developer preview. You need Windows x64, .NET Framework 4.8 and a compatible Microsoft Store installation of ChatGPT Desktop. You can try the offline demos without installing ChatGPT.

## Choose the right download

Open [GitHub Releases](https://github.com/envesko/chat-account-switcher/releases) and select the version you want, including pre-releases. Under **Assets**, download **ProfileSetup.exe** and **ProfileSetup.exe.sha256** from that same release. Stop if either file is missing.

For the offline demos, choose the versioned **win-x64.zip** and its **.sha256** file. The automatic source code archives contain source files. They do not include the installer.

| File | What it does |
| --- | --- |
| ProfileSetup.exe | Installs Chat Account Switcher for the current Windows user. |
| ManagerDemo ZIP in demos | Lets you create sample profiles, try a reconnect and view sample diagnostics. |
| SetupDemo ZIP in demos | Simulates installation, migration, repair and removal. |

Each demo includes an illustrated HTML guide. Extract it into its own writable folder and use fictional names. Neither demo installs Chat Account Switcher.

## Check the installer

This preview is unsigned. Windows may warn you that it cannot identify the publisher. Keep Windows protections on. If Windows blocks the download or you cannot establish where it came from, stop.

In the download folder, run the following in PowerShell.

~~~powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\ProfileSetup.exe
~~~

For the full ZIP, use the ZIP filename in the same command. Compare the full result with the matching `.sha256` file. If Envesko provides a checksum through a separate trusted channel, compare that value too. The adjacent checksum file identifies the build. A match alone cannot identify the publisher. If the values differ, do not run the file.

## Set up two profiles

Each new profile has separate ChatGPT settings and sign-in data. Anyone using your Windows login may be able to open both accounts. Uninstalling the switcher keeps those sessions. Sign out in each profile before sharing this Windows account.

1. Run **ProfileSetup.exe**. On a fresh install, the desktop shortcut, update recovery and Thread Guard options start off. Choose the ones you want. Keep this installer for repair and removal.
2. Choose **Open switcher** or find **Chat Account Switcher** in Start.
3. On a new installation, pick **Personal**, **Business** or **Use another name** in the setup guide. Choose a name, icon and accent, then select **Next**. Review the shortcuts and choose whether to open ChatGPT immediately. Nothing is created until you select **Create profile**.
4. Sign in through ChatGPT in the new window. Repeat with your other profile and check the account in each window. Existing sign-ins in the original ChatGPT window stay separate.
5. Select **Done** to return to the list. You can add more profiles with **Add profile**. If Chat Account Switcher found older profiles, review the import screen first. If you skipped an older profile, its row in the guide offers **Import**. The guide is always available under **Settings > Setup guide**.

## Check compatibility

Open **Settings > Setup guide > Connection check** to see the detected ChatGPT Desktop version, the Store package check, the Codex link handler and the update recovery setting. The check stays on this PC. A passing package check does not test your accounts or a real reconnect.

After a ChatGPT update, start with **Check again**. If a profile will not open or an unexpected window appears, follow the [recovery steps](SUPPORT.md#after-a-chatgpt-update) before changing anything.

## Pin the window you want

The original ChatGPT shortcut still opens the default app. Open each profile through Chat Account Switcher or its **ChatGPT [profile name]** shortcut. In Start, right-click the shortcut you want and choose **Pin to taskbar** if Windows offers it under **More**. To keep one entry, pin **Chat Account Switcher** instead. Once the new entry works, you can unpin the original ChatGPT entry. Chat Account Switcher leaves your existing pins alone.

## Route browser reconnects

1. Select **Settings > Setup guide > Connection check**. If Thread Guard is unregistered, close the manager and use **Repair** in setup to enable **Offer Thread Guard for Codex links**.
2. Select **Open Default apps**. In Windows Settings, search for the `codex` link type and select **Chat Account Switcher Thread Guard**. A previous independent registration can appear as **Profile Manager Thread Guard**. Return to the switcher and select **Check again**. The expected result is **Default for Codex**.
3. Start a reconnect in the intended ChatGPT window and leave it open. If the browser asks to open Thread Guard, confirm only a request you started. Pick that same running profile. If uncertain, cancel and start over. If the window closes during the handoff, Desktop may reopen that profile. Check the connection there before trying again.

With Thread Guard selected, links to individual Codex threads from the browser are blocked. A check of the Windows association cannot confirm that a provider accepted a reconnect. To undo the change, choose your previous handler in Default apps.

## Repair or remove

Wait until the manager, connection picker and launchers have finished. If you enabled recovery, its helper can stay active while profiles are open and briefly after they close. Finish your work before maintenance.

- Run the same installer to **Repair** missing files and shortcuts. If interrupted, run the downloaded installer and choose **Recover**.
- To uninstall a fresh installation, change the default handler first if setup registered Thread Guard and it is selected. Use **Settings > Apps > Installed apps > Chat Account Switcher > Uninstall**. Close the last dialog to finish cleanup.
- A migrated installation restores the earlier launchers on removal. Keep its **Migration backup** folder intact. A fresh installation removes the managed programs. Both keep profile data and sign-ins. See [Privacy](PRIVACY.md) before giving another person access to this Windows account.
