"""Package and attach a Windows release. The check and stage commands are offline."""
from http.client import HTTPSConnection
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
from tempfile import TemporaryDirectory
from urllib.parse import urlencode
from zipfile import ZIP_DEFLATED, ZipFile

import release_package
import release_privacy

ROOT = Path(__file__).resolve().parent
OUT = ROOT / "release-assets"
INSTALLER = "ProfileSetup.exe"


def require(ok, message):
    if not ok:
        raise ValueError(message)


def version_for(tag):
    text = (ROOT / "src" / "AssemblyInfo.cs").read_text(encoding="utf-8-sig")
    versions = re.findall(r'AssemblyInformationalVersion\("([^"]+)"\)', text)
    require(len(versions) == 1 and re.fullmatch(r"v\d+\.\d+\.\d+(?:-preview\.\d+)?", tag)
            and tag == "v" + versions[0], "The release tag must match the application version.")
    return versions[0]


def check_source(tag, commit):
    version_for(tag)
    for ref in ("HEAD", f"refs/tags/{tag}^{{commit}}"):
        actual = subprocess.check_output(["git", "rev-parse", "--verify", ref], cwd=ROOT, text=True)
        require(actual.strip() == commit, f"Release commit differs from {ref}.")
    subprocess.run(["git", "merge-base", "--is-ancestor", commit, "refs/remotes/origin/main"],
                   cwd=ROOT, check=True)


def archive_name(version):
    return f"ChatAccountSwitcher-{version}-win-x64.zip"


def check_files(folder, version):
    archive = archive_name(version)
    # Upload the installer last, after the ZIP and both checksums are available.
    names = [archive + ".sha256", archive, INSTALLER + ".sha256", INSTALLER]
    require({p.name for p in folder.iterdir()} == set(names), "Unexpected release file set.")
    for name in names:
        release_package.require_regular(folder / name)
        release_privacy.check_bytes((folder / name).read_bytes(), name)
    for name in (archive, INSTALLER):
        actual = (folder / (name + ".sha256")).read_text(encoding="ascii")
        expected = release_package.digest(folder / name) + "  " + name + "\n"
        require(actual == expected, f"Checksum mismatch for {name}.")
    return {name: release_package.digest(folder / name) for name in names}


def stage(version):
    prefix = archive_name(version)[:-4] + "-"
    candidates = list((ROOT / "dist").glob(prefix + "*"))
    require(len(candidates) == 1, "Expected one fresh Windows release folder.")
    source = candidates[0]
    manifest = release_package.verify(source, version)
    require(source.name == prefix + manifest[:12], "Release folder and manifest disagree.")
    require(not OUT.exists(), "Use a clean workspace to prepare a release.")
    with TemporaryDirectory(dir=ROOT) as temp:
        work = Path(temp)
        staged = work / "assets"
        staged.mkdir()
        for name in (INSTALLER, INSTALLER + ".sha256"):
            shutil.copyfile(source / name, staged / name)
        archive = staged / archive_name(version)
        with ZipFile(archive, "x", ZIP_DEFLATED) as z:
            for path in sorted(source.rglob("*")):
                if path.is_file():
                    z.write(path, path.relative_to(source).as_posix())
        archive.with_suffix(".zip.sha256").write_bytes(
            (release_package.digest(archive) + "  " + archive.name + "\n").encode("ascii"))
        extracted = work / "unpacked"
        with ZipFile(archive) as z:
            z.extractall(extracted)
        subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-File",
                        str(ROOT / "release.ps1"), "-Verify", str(extracted)], check=True)
        require(release_package.digest(extracted / "SHA256SUMS") == manifest,
                "Extracted manifest differs from the build.")
        require((extracted / INSTALLER).read_bytes() == (staged / INSTALLER).read_bytes(),
                "ZIP and standalone installers differ.")
        hashes = check_files(staged, version)
        staged.rename(OUT)
    return hashes


def github(path, asset=None):
    repository = os.environ["GITHUB_REPOSITORY"]
    headers = {"Authorization": "Bearer " + os.environ["GH_TOKEN"],
               "Accept": "application/vnd.github+json", "User-Agent": "chat-account-switcher-release"}
    url = f"/repos/{repository}/{path}"
    host, method, status, body = "api.github.com", "GET", 200, None
    if asset is not None:
        host, method, status = "uploads.github.com", "POST", 201
        url += "?" + urlencode({"name": asset.name})
        headers["Content-Type"] = "application/octet-stream"
        body = asset.read_bytes()
    connection = HTTPSConnection(host, timeout=90)
    try:
        connection.request(method, url, body=body, headers=headers)
        response = connection.getresponse()
        require(response.status == status, f"GitHub returned HTTP {response.status} for {path}.")
        return json.loads(response.read())
    finally:
        connection.close()


def publish(tag, release_id, commit):
    version = version_for(tag)
    hashes = check_files(OUT, version)

    def pending():
        release = github("releases/tags/" + tag)
        require(not release["draft"] and str(release["id"]) == release_id and release["tag_name"] == tag,
                "The published release changed.")
        require(github("commits/" + tag)["sha"] == commit, "Release tag changed.")
        assets = {asset["name"]: asset for asset in release["assets"]}
        for name in hashes.keys() & assets.keys():
            asset = assets[name]
            require(asset["state"] == "uploaded" and asset.get("digest") == "sha256:" + hashes[name],
                    f"Existing {name} differs or has no verified digest. Refusing to overwrite it.")
        missing = [name for name in hashes if name not in assets]
        require(not missing or not release.get("immutable"), "Published release is immutable.")
        return missing

    missing = pending()
    for name in missing:
        # A replacement release with the same tag must never receive this run's files.
        uploaded = github(f"releases/{release_id}/assets", OUT / name)
        require(uploaded["name"] == name and uploaded.get("digest") == "sha256:" + hashes[name],
                f"GitHub did not confirm the expected digest for {name}.")
    if missing:
        require(not pending(), "Not all release files were verified on GitHub.")
    return hashes


if __name__ == "__main__":
    tag = os.environ["RELEASE_TAG"]
    commit = os.environ["GITHUB_SHA"]
    command = sys.argv[1]
    if command == "check":
        check_source(tag, commit)
    elif command == "stage":
        for name, value in stage(version_for(tag)).items():
            print(value, name)
    elif command == "publish":
        hashes = publish(tag, os.environ["RELEASE_ID"], commit)
        with open(os.environ["GITHUB_STEP_SUMMARY"], "a", encoding="utf-8") as summary:
            print("### Verified release files\n", file=summary)
            for name in (INSTALLER, archive_name(version_for(tag))):
                print(f"- {name} SHA-256 **{hashes[name]}**", file=summary)
    else:
        raise SystemExit("Expected check, stage or publish.")
