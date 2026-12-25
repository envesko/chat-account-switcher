# Publish a Windows release

Each published GitHub release, including a pre-release, triggers [Windows release](../.github/workflows/release.yml). GitHub Actions builds **ProfileSetup.exe** for Windows x64 and attaches the unsigned installer, the complete ZIP and two SHA-256 files to that release.

## Prepare the release

1. Review the feature branch against `development`, verify the integrated build and compare the release diff. Promote through an approved pull request from `development` to `main`. Check the [Windows acceptance matrix](Acceptance.md) and document unresolved limits.
2. Confirm the GitHub owner, public download address, reporting channel and release maintainers. Protect version tags. Permit the pinned checkout and artifact actions. The build job reads contents. The publish job needs contents write access to attach files.
3. Confirm published assets can be added to this repository. [Immutable releases](https://docs.github.com/en/code-security/concepts/supply-chain-security/immutable-releases) lock assets at publication. If this policy applies, use a separately reviewed draft-first workflow before release. Keep existing protections in place.
4. Create a draft release for the approved commit on `main`. For this preview use **Chat Account Switcher 0.3.0-preview.5** and tag `v0.3.0-preview.5`. Mark it as a pre-release. The tag must match the informational version in [AssemblyInfo.cs](../src/AssemblyInfo.cs).
5. Lead the notes with the unsigned installer warning, link the [quick start](../QUICKSTART.md), describe the known limitations and state that the assets will appear after verification. Publish the release only after distribution approval.

## What runs automatically

The [published release event](https://docs.github.com/en/actions/reference/workflows-and-actions/events-that-trigger-workflows#release) starts the workflow. Creating a draft, editing notes or pushing a tag alone does not start it. Ordinary Windows checks remain read-only.

The build job verifies that the release tag and checkout resolve to the same commit in the history of `main`. It runs `.\release.ps1` on Windows, checks the package manifest and both demo archives, then creates and extracts the full ZIP. The [packaging helper](../release_assets.py) reruns the release verifier and compares the archived installer with the standalone executable byte for byte.

The publish job retrieves those same four files, checks both SHA-256 files and confirms the release ID, tag and commit. It [uploads missing files](https://docs.github.com/en/rest/releases/assets#upload-a-release-asset) to the original release ID, then checks the asset digests GitHub reports. The job summary includes both download hashes.

| Asset | Purpose |
| --- | --- |
| `ProfileSetup.exe` | Unsigned Windows x64 installer for the current user. |
| `ProfileSetup.exe.sha256` | Installer checksum. |
| `ChatAccountSwitcher-0.3.0-preview.5-win-x64.zip` | Installer, guides, screenshots and two offline demo packages. |
| `ChatAccountSwitcher-0.3.0-preview.5-win-x64.zip.sha256` | Full ZIP checksum. |

## Confirm delivery

The release page appears before the downloads. Check the completed run and verify all four attachments before announcing the release. Download both packages, compare their hashes with the job summary and share the two full hashes through a separate trusted channel. A matching hash alone cannot identify the publisher. Only use evidence from the exact files distributed.

## Recover a failed run

If upload stops partway, rerun the failed publish job while the original artifact is retained. Identical uploads are skipped. If GitHub left an incomplete asset, stop for maintainer review. The workflow never deletes files. A changed tag, wrong release, mismatched digest or unexpected file stops publication. Never overwrite an existing installer. If the original artifact cannot be recovered or a different build is needed, assign a new version and review a new release. Follow the [stop conditions](Roadmap.md) if a profile, browser connection or sign-in is affected.
