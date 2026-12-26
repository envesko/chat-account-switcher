"""Run after build.ps1 -Package. Use a disposable preview folder with extra files."""
from hashlib import sha256
from pathlib import Path
import shutil
import sys
from tempfile import TemporaryDirectory
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
import package


def check(version):
    with TemporaryDirectory(dir=ROOT / "artifacts") as temp:
        target = Path(temp)
        for folder in ("preview/PreviewData", "artifacts", "docs"):
            (target / folder).mkdir(parents=True)
        expected = {"ProfileManagerPreview.exe", "Gallery.html", "README.md"}
        for pair in package.PAIRS:
            for key, _, _ in pair:
                image = Path("artifacts") / f"{key}.png"
                shutil.copyfile(ROOT / image, target / image)
        shutil.copyfile(ROOT / "docs/Preview.md", target / "docs/Preview.md")
        demo = target / "preview/ProfileManagerPreview.exe"
        shutil.copyfile(ROOT / "preview" / demo.name, demo)
        for name in ("PreviewData/profiles.json", "handoff-status.txt", "recovery.log", "ThreadGuard.exe", ".env"):
            (demo.parent / name).write_text("synthetic test data", encoding="ascii")

        package.ROOT = target
        digest = sha256(demo.read_bytes()).hexdigest()
        archive = package.package(version, digest)
        if archive.name != f"ChatAccountSwitcher-ManagerDemo-{version}-win-x64.zip":
            raise AssertionError("The sample download must be labelled as a manager demo")
        with ZipFile(archive) as bundle:
            if len(bundle.infolist()) != len(expected) or set(bundle.namelist()) != expected:
                raise AssertionError("Extra preview-folder files reached the download")
        if archive.read_bytes() != (ROOT / "dist" / archive.name).read_bytes():
            raise AssertionError("Unexpected difference when rebuilding the demo")
        demo.write_text("different build", encoding="ascii")
        try:
            package.package(version, digest)
        except ValueError as exc:
            if "changed after compilation" not in str(exc):
                raise
        else:
            raise AssertionError("A changed program was packaged")
        print("Sample residue excluded, archive reproduced, changed executable rejected.")


if __name__ == "__main__":
    check(sys.argv[1])
