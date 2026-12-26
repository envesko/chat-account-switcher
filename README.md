# Chat Account Switcher

Developed by **Envesko**

Keep work and personal accounts open side by side in **ChatGPT Desktop for Windows**. Give each profile its own icon and shortcut. Switch windows without signing out.

[Quick start](QUICKSTART.md) · [Release notes](RELEASE-NOTES.md) · [Privacy](PRIVACY.md) · [Troubleshooting](SUPPORT.md)

<p>
  <img src="screenshots/manager.png" width="48%" alt="Personal and Studio are running. Business is closed.">
  <img src="screenshots/callback.png" width="48%" alt="The reconnect picker offers Personal and Studio, with Business disabled.">
</p>

*The offline demo shows three fictional profiles. Only running profiles are available in the reconnect picker.*

## Try the preview

**Windows x64 · Unsigned developer preview · MIT**

Download **ProfileSetup.exe** and **ProfileSetup.exe.sha256** from [GitHub Releases](https://github.com/envesko/chat-account-switcher/releases). Windows may warn that the installer is unsigned. Read the [setup and checksum guide](QUICKSTART.md) first.

To try the interface without installing, download the full Windows x64 ZIP and its checksum from the same release. Verify the ZIP and extract either demo from `demos`. Open `Gallery.html` in ManagerDemo or `Screens.html` in SetupDemo. If you already use preview.5, keep your installation and use the preview.6 ZIP for the corrected galleries.

| Choose | What you can do |
| --- | --- |
| ManagerDemo | Create sample profiles and try the reconnect picker. |
| SetupDemo | Walk through installation, repair and removal with sample files. |
| ProfileSetup.exe | Install for one Windows user. Read the [setup and checksum instructions](QUICKSTART.md) first. |

The installer requires .NET Framework 4.8 and a compatible Microsoft Store installation of ChatGPT Desktop. Use a spare Windows account for testing.

## How profiles work

- **Open a profile** from the switcher or its shortcut. The original ChatGPT shortcut opens the default app.
- **Reconnect a service** by choosing the window where you started. Optional Thread Guard also blocks browser links to individual Codex threads while it is the default handler.
- **Keep local data** when you uninstall. Anyone sharing your Windows login may be able to open signed-in profiles. Use separate Windows accounts for different people.

Save your work before updating ChatGPT. Automatic recovery is optional and still needs testing during a real Store update.

## Network activity

The switcher has no analytics or automatic report upload. During preview.5 testing, Windows reported no TCP or UDP endpoints in 11 paired readings of the interrupted-launch check or in 51 paired readings of earlier window and demo tests. Short connections can fall between readings. ChatGPT Desktop, your browser and connected services use their own network connections. See the [measurement details](https://github.com/envesko/chat-account-switcher/blob/v0.3.0-preview.6/docs/Traffic.md) and [Windows test results](https://github.com/envesko/chat-account-switcher/blob/v0.3.0-preview.6/docs/Acceptance.md).

## Build from source

From the source folder, run Windows PowerShell 5.1 with a .NET SDK and Python 3.9 or later installed.

~~~powershell
.\release.ps1
~~~

Add `-PrivateDesktop` to run the window checks on a separate desktop. Neither command installs the switcher or starts Windows Sandbox. The repository includes build instructions and the Windows test checklist in `docs`.

[Report a private issue](SECURITY.md) · [MIT license](LICENSE)

This project is independent of OpenAI.
