# Release plan

## Developer preview

Use a clean Windows x64 account, a compatible Store installation of ChatGPT and the exact installer recorded for the test. Start with the [offline demos](../QUICKSTART.md). Check the [acceptance matrix](Acceptance.md) before inviting testers to install the native build.

## Small beta

Invite developers who can test two separate accounts on a spare Windows login. Record the installer digest, operating system, Desktop version, browser and pass or failure for each scenario. Ask for reproducible steps with fictional account names. Use the [private reporting procedure](../SECURITY.md) for account, routing or data problems.

Pause distribution if an account crosses profiles, a callback goes to the wrong window, an unexpected window opens, a sign-in disappears or restoration fails. Keep the tested installer available for repair. Reproduce with isolated data and repeat affected checks before inviting more testers.

## Wider release

Check Windows taskbar resource use over repeated launches and exits. The launcher avoids rewriting unchanged window properties. ChatGPT owns the window and can close it after the launcher exits, so the switcher cannot reliably clear the properties before close. Windows may retain resources for those properties.

Review installation failures and usability feedback. Record supported configurations and unresolved limits against the candidate people will download. Recheck package detection and recovery whenever ChatGPT Desktop changes its Windows package.

Code signing and general upgrades between switcher releases remain deferred. The first developer preview requires neither an update service nor telemetry.
