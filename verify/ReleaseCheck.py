"""Exercise the release packager with fictional files. No executable runs."""
from contextlib import contextmanager
from pathlib import Path
import sys
from tempfile import TemporaryDirectory
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
import package
import release_package as release
import setup_package

VERSION = "7.8.9-preview.10"


@contextmanager
def rejected(reason):
    try:
        yield
    except (ValueError, FileNotFoundError):
        return
    raise AssertionError("Accepted " + reason)


def checksum(file):
    file.with_name(file.name + ".sha256").write_text(f"{release.digest(file)}  {file.name}\n", encoding="ascii")


def exercise(base):
    src = base / "build"
    dest = base / "dist"
    for folder in ("preview", "artifacts", "setup-bin", "docs"):
        (src / folder).mkdir(parents=True)
    for name in (*release.GUIDES, "docs/Preview.md", "docs/SetupPreview.md", ".env", "setup-bin/recovery.log"):
        (src / name).write_text("test " + name, encoding="ascii")
    package.ROOT = setup_package.ROOT = src
    for key in [k for pair in package.PAIRS for k, _, _ in pair] + ["setup-" + k for k, _, _ in setup_package.SCREENS]:
        (src / "artifacts" / (key + ".png")).write_bytes(key.encode("ascii"))
    installer = src / "setup-bin/ProfileSetup.exe"
    installer.write_bytes(b"synthetic setup")
    checksum(installer)
    expected = release.digest(installer)
    manager = src / "preview/ProfileManagerPreview.exe"
    manager.write_bytes(b"synthetic manager demo")
    sample = src / "setup-bin/ProfileSetupPreview.exe"
    sample.write_bytes(b"synthetic setup demo")
    checksum(sample)
    package.package(VERSION, release.digest(manager))
    setup = setup_package.package_setup(VERSION)

    folder = release.stage(src, dest, VERSION, expected)
    release.verify(folder, VERSION)
    if release.stage(src, dest, VERSION, expected) != folder:
        raise AssertionError("Identical input produced a different release.")
    if any(p.name in (".env", "recovery.log") for p in folder.rglob("*")):
        raise AssertionError("Unexpected files reached the download.")
    with rejected("a different version"):
        release.verify(folder, "7.8.9-preview.11")
    with rejected("a changed installer with a refreshed checksum"):
        installer.write_bytes(b"other setup")
        checksum(installer)
        release.stage(src, dest, VERSION, expected)
    installer.write_bytes(b"synthetic setup")
    checksum(installer)

    with rejected("an altered sample executable"):
        sample.write_bytes(b"modified sample")
        release.stage(src, dest, VERSION, expected)
    sample.write_bytes(b"synthetic setup demo")
    with rejected("an extra program inside the demo"):
        with ZipFile(setup, "a") as archive:
            archive.writestr("ProfileSetup.exe", b"unexpected")
        checksum(setup)
        release.stage(src, dest, VERSION, expected)
    with rejected("an unexpected file in the release"):
        (folder / "profiles.json").write_bytes(b"unexpected")
        release.verify(folder, VERSION)
    (folder / "profiles.json").unlink()
    with rejected("a stray screenshot"):
        (folder / "screenshots/local.png").write_bytes(b"other")
        release.verify(folder, VERSION)
    (folder / "screenshots/local.png").unlink()
    with rejected("a changed guide"):
        (folder / "SUPPORT.md").write_bytes(b"changed")
        release.verify(folder, VERSION)
    if list(dest.iterdir()) != [folder]:
        raise AssertionError("A failed attempt left partial output.")
    print("Verified repeat builds, file boundaries, wrong version and altered documents, installer and demo.")


if __name__ == "__main__":
    (ROOT / "artifacts").mkdir(exist_ok=True)
    with TemporaryDirectory(dir=ROOT / "artifacts") as work:
        exercise(Path(work))
