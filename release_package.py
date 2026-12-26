"""Stage or inspect a Chat Account Switcher developer preview. No installation or upload."""
from hashlib import sha256
from pathlib import Path
from shutil import copyfile
from tempfile import TemporaryDirectory
from zipfile import ZipFile
import stat
import sys

from package import demo_name

ROOT = Path(__file__).resolve().parent
GUIDES = ("README.md", "QUICKSTART.md", "PRIVACY.md", "SUPPORT.md", "SECURITY.md", "RELEASE-NOTES.md", "LICENSE")
DEMOS = {
    "Manager": ("preview/ProfileManagerPreview.exe", "preview/Gallery.html", "docs/Preview.md"),
    "Setup": ("setup-bin/ProfileSetupPreview.exe", "dist/Screens.html", "docs/SetupPreview.md"),
}
SETUP = "ProfileSetup.exe"
SCREENS = ("manager.png", "callback.png")


def digest(file):
    return sha256(file.read_bytes()).hexdigest()


def inputs(version):
    """List the exact relative download paths and their fresh build sources."""
    files = {name: name for name in GUIDES}
    for name in SCREENS:
        files["screenshots/" + name] = "artifacts/" + name
    files[SETUP] = "setup-bin/" + SETUP
    for kind in DEMOS:
        name = demo_name(version, kind)
        files["demos/" + name] = "dist/" + name
    for path, source in list(files.items()):
        if path.endswith((".exe", ".zip")):
            files[path + ".sha256"] = source + ".sha256"
    return files


def require_regular(file, folder=False):
    info = file.lstat()
    check = stat.S_ISDIR if folder else stat.S_ISREG
    if not check(info.st_mode) or getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT:
        raise ValueError(f"Expected a regular local file or directory at {file.name}")


def manifest(folder, version):
    files = inputs(version)
    require_regular(folder, folder=True)
    entries = {p.name for p in folder.iterdir()}
    for sub in ("demos", "screenshots"):
        require_regular(folder / sub, folder=True)
        entries.update(sub + "/" + p.name for p in (folder / sub).iterdir())
    if entries != set(files) | {"demos", "screenshots", "SHA256SUMS"}:
        raise ValueError("Unexpected or missing files in release.")
    lines = []
    for path in sorted(files):
        file = folder / path
        require_regular(file)
        if not file.stat().st_size:
            raise ValueError(f"Empty release file {path}")
        lines.append(f"{digest(file)}  {path}\n")
    return "".join(lines).encode("ascii")


def verify(folder, version, build=None):
    sums = manifest(folder, version)
    require_regular(folder / "SHA256SUMS")
    if (folder / "SHA256SUMS").read_bytes() != sums:
        raise ValueError("Release contents differ from SHA256SUMS.")
    for path in [folder / SETUP] + [folder / "demos" / demo_name(version, kind) for kind in DEMOS]:
        if path.with_name(path.name + ".sha256").read_text("ascii") != f"{digest(path)}  {path.name}\n":
            raise ValueError(f"Incorrect SHA-256 file for {path.name}")
    for kind, (program, gallery, guide) in DEMOS.items():
        files = {Path(program).name: program, Path(gallery).name: gallery, "README.md": guide}
        with ZipFile(folder / "demos" / demo_name(version, kind)) as demo:
            if demo.namelist() != list(files) or demo.testzip() is not None:
                raise ValueError(f"Unexpected {kind} demo contents.")
            if build and any(demo.read(key) != (build / path).read_bytes() for key, path in files.items()):
                raise ValueError(f"{kind} demo no longer matches its build inputs.")
    return sha256(sums).hexdigest()


def stage(build, output, version, installer_hash):
    if digest(build / "setup-bin" / SETUP) != installer_hash.lower():
        raise ValueError("Installer changed after compilation.")
    output.mkdir(exist_ok=True)
    require_regular(output, folder=True)
    # Never add to, delete or overwrite an existing release.
    with TemporaryDirectory(dir=output, prefix=".stage-") as tmp:
        folder = Path(tmp) / "candidate"
        (folder / "demos").mkdir(parents=True)
        (folder / "screenshots").mkdir()
        for path, source in inputs(version).items():
            require_regular(build / source)
            copyfile(build / source, folder / path)
        if digest(folder / SETUP) != installer_hash.lower():
            raise ValueError("Installer changed during staging.")
        sums = folder / "SHA256SUMS"
        sums.touch()
        sums.write_bytes(manifest(folder, version))
        fingerprint = verify(folder, version, build)
        target = output / f"ChatAccountSwitcher-{version}-win-x64-{fingerprint[:12]}"
        if target.exists():
            if verify(target, version) != fingerprint:
                raise ValueError("Existing release does not match this build.")
        else:
            folder.rename(target)
        return target


if __name__ == "__main__":
    if len(sys.argv) == 5 and sys.argv[1] == "stage":
        # Print only the ASCII directory name for Windows PowerShell.
        print(stage(ROOT, Path(sys.argv[2]), sys.argv[3], sys.argv[4]).name)
    elif len(sys.argv) == 4 and sys.argv[1] == "verify":
        print("Verified installer checksum, guides and both demos. SHA256SUMS digest", verify(Path(sys.argv[2]), sys.argv[3]))
    else:
        sys.exit("Use release.ps1 or release.ps1 -Verify <folder>.")
