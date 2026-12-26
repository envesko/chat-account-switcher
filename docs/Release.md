# Publish a Windows release

A new version tag starts the [Windows release workflow](../.github/workflows/release.yml). GitHub Actions builds the unsigned downloads and attaches them to an unpublished draft. A maintainer tests those files and decides when to make them public. The [published event](https://docs.github.com/en/actions/reference/workflows-and-actions/events-that-trigger-workflows#release) starts a read-only check.

## Before creating a tag

1. Review the feature against `development`, check the integrated Windows build and compare the release diff. Promote the reviewed changes from `development` to `main` through an approved pull request.
2. Confirm the repository address, private reporting channel and release maintainers. Protect `main` and restrict creation, changes and deletion of `v*` tags to trusted maintainers. A tag selects the workflow code that gets draft write access. Leave [immutable releases](https://docs.github.com/en/code-security/concepts/supply-chain-security/immutable-releases) enabled where available.
3. Allow the pinned checkout and artifact actions. Ordinary pull request builds need read access only. The release workflow reads Actions metadata. Its draft job also needs contents write access. Keep the build record available through testing and publication.
4. Review the [release notes](../RELEASE-NOTES.md), [acceptance matrix](Acceptance.md) and [stop conditions](Roadmap.md). Check the installer warning and project links before tagging.

## Create and test the draft

Create a new version tag on the approved commit in the history of `main`. The tag must match [AssemblyInfo.cs](../src/AssemblyInfo.cs), for example `v0.3.0-preview.5`. The workflow creates the draft and marks preview versions as pre-releases. Leave the generated notes intact.

On Windows the workflow checks the tag, source privacy, delivery logic and application. It verifies the extracted Windows ZIP, compares the installer inside it with the standalone file and checks nested downloads. The only Actions artifact is a small Markdown build record. Its name includes the SHA-256 of the record, which identifies the tag's versioned ZIP, source commit, run and four file hashes. The Windows downloads stay in the draft.

Before pressing **Publish release**:

1. Confirm the draft job succeeded for the intended tag and commit. Compare the draft with the build record in that run, including the preview setting, commit, run number and all four hashes. Check the four download links point to the exact tag, the guides point to that commit and the private reporting instructions lead to a monitored channel. The public download links become available after publication.
2. Download the four draft assets. Check the hashes of the installer, full ZIP and both checksum files against the original record. Extract the ZIP and check its installer again. Test those exact files using the [Windows acceptance matrix](Acceptance.md). Keep the results with the installer hash.
3. Resolve any release blockers and obtain distribution approval. Publish the existing draft while the build record is still available. Publishing exposes the files immediately. A failing verification job cannot undo publication.

## After publication

The read-only job checks the release ID, tag, source, successful Windows workflow run, independent build record and GitHub asset digests. It never rebuilds or attaches files. Confirm the job passed and verify public downloads before announcing them. Share the installer and ZIP hashes through a separate trusted channel. The build record is evidence of the workflow inputs and outputs. The installer is unsigned and a matching checksum alone cannot identify the publisher.

## Interrupted uploads

Check the draft after a failed upload. **Stop if GitHub reports `starter` or zero bytes for any asset.** The incomplete upload still reserves the filename. Do not retry the upload, replace or delete the asset, or publish the draft. Keep the tag and build record intact for review.

If the original ZIP uploaded successfully and every other file is either verified or absent, rerun the failed job in **the same Actions run**. It downloads that ZIP, checks it against the build record, recovers the other three files and uploads only missing files. It verifies the draft identity and existing digests before continuing. It never replaces or deletes files.

If the ZIP never arrived, the record expired, an upload is incomplete or a tag, draft, file or digest changed, stop and investigate. Keep a failed draft unpublished. Use a new reviewed version and a new matching tag for a replacement build. If verification fails after publication, pause distribution and follow the [release plan](Roadmap.md).
