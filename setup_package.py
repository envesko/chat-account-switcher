"""Produce only the offline review package. Keep the native installer separate."""
from base64 import b64encode
from hashlib import sha256
from html import escape
from pathlib import Path
import sys
from package import HEADER, demo_name, write_demo

ROOT = Path(__file__).resolve().parent
SCREENS = [
    ("install-Light", "Install for one Windows account", "Start menu access is included. The desktop shortcut, update recovery and Thread Guard are optional."),
    ("upgrade-Dark", "Simulate an upgrade", "Try the demo with a second sample version. Live upgrades are outside the developer preview."),
    ("migrate-Light", "Migrate a recognized build", "Review the detected installation. Setup keeps existing Thread Guard settings and backs up the original programs."),
    ("restore-Dark", "Restore the original programs", "When you uninstall a migrated version, the original programs return with your current profiles."),
    ("progress-Dark", "Apply changes", "Setup checks the installed files and prepares a rollback record before replacing them."),
    ("done-Light", "Open the manager", "The native installer offers to open the manager. The demo returns to setup."),
    ("recover-Light", "Recover after an interruption", "Rerun the downloaded installer and restore the previous files before trying again."),
    ("older-Dark", "Avoid an accidental downgrade", "Use a matching or newer installer to change an existing installation."),
    ("remove-Dark", "Confirm removal", "Cancel leaves the app installed. Removing it keeps the profile folders and sign-in data."),
    ("error-Light", "Check the Desktop installation", "The native installer checks for a compatible Microsoft Store installation before installing or upgrading."),
]


def package_setup(version):
    name = demo_name(version, "Setup")
    folder = ROOT / "setup-bin"
    exe = folder / "ProfileSetupPreview.exe"
    demo = exe.read_bytes()
    if (folder / (exe.name + ".sha256")).read_text("ascii").split() != [sha256(demo).hexdigest(), exe.name]:
        raise ValueError("Rebuild the preview before packaging.")
    header = HEADER.replace("Chat Account Switcher demo", "Chat Account Switcher setup demo").replace("Chat Account Switcher Preview", "Chat Account Switcher Setup Preview")
    header = header.replace("This demo uses fictional profiles. It doesn’t open ChatGPT or change Windows settings.",
                            "These sample screens show the Windows installer. The included demo uses local sample files and simulated settings.")
    parts = [header]
    for index, (state, title, caption) in enumerate(SCREENS):
        if index % 2 == 0:
            parts.append("<section>")
        sample = (ROOT / "artifacts" / f"setup-{state}.png").read_bytes()
        image = b64encode(sample).decode("ascii")
        parts.append(f'<figure><div class="capture"><img alt="{escape(title)}" src="data:image/png;base64,{image}"></div>'
                     f'<figcaption><h2>{escape(title)}</h2><p>{escape(caption)}</p></figcaption></figure>')
        if index % 2:
            parts.append("</section>")
    parts.append("</main></body></html>")
    gallery = "\n".join(parts).encode("utf-8")
    output = ROOT / "dist"
    output.mkdir(exist_ok=True)
    (output / "Screens.html").write_bytes(gallery)
    files = {
        exe.name: demo,
        "Screens.html": gallery,
        "README.md": (ROOT / "docs/SetupPreview.md").read_bytes(),
    }
    return write_demo(output / name, files)


if __name__ == "__main__":
    package_setup(sys.argv[1])
