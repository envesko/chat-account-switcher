<p align="center">
  <img src="../screenshots/cover.svg" width="100%" alt="Chat Account Switcher for Windows x64. Developed by Envesko.">
</p>

**Keep work and personal accounts open side by side in ChatGPT Desktop.** Give each profile its own shortcut and choose which window receives a browser reconnect.

[Download the Windows installer](https://github.com/envesko/chat-account-switcher/releases) · [Quick start](../QUICKSTART.md) · [Network traffic](../docs/Traffic.md) · [Privacy](../PRIVACY.md) · [Support](../SUPPORT.md)

**0.3.0-preview.5** · Windows x64 · [MIT](../LICENSE) · Unsigned developer preview by **Envesko**

In **Releases**, open the version you want and download **ProfileSetup.exe** and **ProfileSetup.exe.sha256** under **Assets**. Check the build details and both download hashes in the release notes. Stop if a file is missing or its checksum differs.

**The installer is unsigned.** Windows may warn that it can’t verify the publisher. Read the [checksum and setup instructions](../QUICKSTART.md) before running it. Use a spare Windows account for this preview.

<p>
  <img src="../screenshots/manager.png" width="48%" alt="The manager lists Personal and Studio as running and Business as closed.">
  <img src="../screenshots/callback.png" width="48%" alt="The reconnect picker offers Personal and Studio. Business is unavailable because it is closed.">
</p>

*The offline demo uses fictional profiles. A reconnect can only go to a running profile.*

## What connects to the internet?

The switcher starts the installed app with separate local folders. The switcher sends no analytics and never uploads a diagnostic report. You download the installer yourself. ChatGPT Desktop, your browser, connected services and the Microsoft Store still use the network. No live network measurement is available for this build.

When you choose Thread Guard as the Windows handler for Codex links, a reconnect can include a private authorization code. The picker checks the running window again before passing the link to Desktop. Thread Guard records the latest time, category and outcome without the full link or code. It blocks direct links to individual Codex threads.

Read [what travels where](../docs/Traffic.md) and [what stays on this PC](../PRIVACY.md) before enabling browser handoffs.

## Try two profiles

1. To explore without installing, download the full Windows x64 ZIP and its checksum from [Releases](https://github.com/envesko/chat-account-switcher/releases). Verify the ZIP, extract it and open the ManagerDemo package in `demos`. It works offline with fictional profiles.
2. In the [manager demo](../docs/Preview.md), import the sample profiles. Select Personal to mark it as running, then choose **Try reconnecting**. Business stays unavailable until you open it.
3. For a real installation, read the [setup and checksum instructions](../QUICKSTART.md) first. You need Windows x64, .NET Framework 4.8 and a compatible Microsoft Store installation of ChatGPT Desktop.
4. Create a profile for each account. Sign in through ChatGPT in each window. Use the profile shortcuts to reopen them. The original ChatGPT shortcut still opens the default app.

Profiles share one Windows login. Anyone who can use that login may be able to open signed-in profiles. **Uninstall keeps local data and sign-ins.** Sign out of each profile first if you want to end those sessions.

## What has been tested?

Check your installation in **Settings > Setup guide > Connection check**. If a Store update interrupts a launch, follow the [recovery guide](../SUPPORT.md#after-a-chatgpt-update).

The offline build checks cover profile creation, simulated reconnects, layout, installer repair, migration and removal. See the [build guide](../docs/Building.md) for instructions to run the window checks on a separate desktop.

Real sign-ins, provider reconnects, standard-user installation, Store update recovery and accessibility checks still need verification on the release build. See the [Windows acceptance matrix](../docs/Acceptance.md) and [release plan](../docs/Roadmap.md).

## Developed by Envesko

Chat Account Switcher is an independent Windows utility. Envesko is unaffiliated with OpenAI. The [MIT license](../LICENSE) and [Windows assembly metadata](../src/AssemblyInfo.cs) identify Envesko. The preview installer is unsigned.

[Release notes](../RELEASE-NOTES.md) · [Build from source](../docs/Building.md) · [Contribute](../CONTRIBUTING.md) · [Troubleshoot](../SUPPORT.md) · [Report a private issue](../SECURITY.md)
