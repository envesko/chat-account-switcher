# Contributing to Chat Account Switcher

For a reproducible problem, check [Troubleshooting](SUPPORT.md) and use the bug report form. If an action opens the wrong account, exposes data or routes a connection to the wrong window, follow [Private reporting](SECURITY.md).

## Make a change

1. Start a focused branch from `development`. For a larger workflow change, the feature request form is a good place to discuss the problem before you start.
2. Reproduce the problem with fictional profiles. Add a regression check where possible. Keep changes to profile storage, Windows defaults and shortcuts explicit.
3. Run the [Windows build](docs/Building.md) from the repository root in Windows PowerShell 5.1.

```powershell
.\release.ps1
```

The build compiles the native programs, runs isolated manager and setup checks, packages the offline demos and verifies the staged installer and checksums. It uses the .NET SDK and Python on your path. You do not need a ChatGPT account. Tests requiring archived installations report skips in a clean checkout.

For a UI change, run `.\release.ps1 -PrivateDesktop` instead if your session supports private desktops. Check keyboard navigation, focus after cancellation, scaling and contrast. Use the [acceptance matrix](docs/Acceptance.md) for work that needs a disposable Windows account.

## Submit a pull request

Target `development`. Describe the user-visible change, compatibility, checks you actually ran and any gaps. Include only fictional examples. Leave generated executables, archives, signed Store packages, logs and user data out of Git.

Windows checks run the default build on pull requests and pushes to the base branches. Only publishing a [GitHub release](docs/Release.md) triggers the separate workflow that builds and attaches the unsigned installer, full Windows ZIP and checksums. Neither workflow exercises a live sign-in, provider reconnect or Store update. Maintainers review release changes from `development` before promoting them to `main`.
