"""Check release source and prepare the Windows downloads offline."""
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
from tempfile import TemporaryDirectory
from zipfile import ZIP_DEFLATED, ZipFile

import release_package
import release_privacy

ROOT = Path(__file__).resolve().parent
OUT = ROOT / "release-assets"
INSTALLER = "ProfileSetup.exe"


def require(ok, message):
    if not ok:
        raise ValueError(message)


def source_version():
    text = (ROOT / "src" / "AssemblyInfo.cs").read_text(encoding="utf-8-sig")
    versions = re.findall(r'AssemblyInformationalVersion\("([^"]+)"\)', text)
    require(len(versions) == 1, "Expected one application version.")
    return versions[0]


def version_for(tag):
    version = source_version()
    require(re.fullmatch(r"v\d+\.\d+\.\d+(?:-preview\.\d+)?", tag)
            and tag == "v" + version, "The release tag must match the application version.")
    return version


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


if __name__ == "__main__":
    command = sys.argv[1]
    tag = "v" + source_version() if command == "stage-local" else os.environ["RELEASE_TAG"]
    if command == "check":
        check_source(tag, os.environ["GITHUB_SHA"])
    elif command in ("stage", "stage-local"):
        for name, value in stage(version_for(tag)).items():
            print(value, name)
    else:
        raise SystemExit("Expected check, stage or stage-local.")
