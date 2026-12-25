"""Build the self-contained gallery and a portable offline bundle. Never include local profile data."""
import base64
import hashlib
import html
import sys
from pathlib import Path
import re
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED

ROOT = Path(__file__).resolve().parent
# Pair related windows in the same order as the walkthrough.
PAIRS = [
    (
        ("manager", "Dark mode", "Select a sample to mark it as running."),
        ("light", "Light mode", "Open the three-dot menu to edit a profile or close a running sample."),
    ),
    (
        ("guide-dark", "Set up Chat Account Switcher", "Try a profile template or choose another name."),
        ("check-light", "Connection check", "See the Store package and Thread Guard with sample results."),
    ),
    (
        ("import", "Import profiles", "Choose either sample or both. Skipped profiles stay available in Settings."),
        ("empty", "Start fresh", "Skip the samples and add your first profile from an empty list."),
    ),
    (
        ("add", "Name and appearance", "Pick an icon and accent color to recognize a profile at a glance."),
        ("options", "Shortcuts and startup", "Choose where shortcuts appear and whether the profile opens after setup."),
    ),
    (
        ("import-none", "Skip both samples", "Select Skip to start with an empty list."),
        ("add-dark", "Missing name", "Enter a name before choosing Next. Use a fictional name in this preview."),
    ),
    (
        ("callback", "Return to a profile", "Choose a running sample. Closed profiles can’t receive the simulated connection."),
        ("closed", "No open profiles", "Select a sample in the main window before trying the reconnect demo."),
    ),
    (
        ("settings", "Manager settings", "Set when the manager opens or preview an update."),
        ("recovery", "Update recovery", "The demo shows the order that profiles would reopen after an update."),
    ),
    (
        ("archive", "Archive and restore", "Restore a profile with its original folder and shortcut preferences."),
        ("remove", "Remove from the list", "Removal keeps the profile folder on disk. Use Archive for an easy way back."),
    ),
    (
        ("all-archived", "All profiles archived", "Use the archive icon beside Settings to find profiles you’ve put away."),
        ("has-archive", "Active and archived profiles", "Restored profiles reappear in the active list."),
    ),
    (
        ("scroll", "Longer lists", "Scroll through more profiles while the main actions stay in reach."),
        ("contrast", "High contrast", "Check profile names and window status at larger text sizes with system colors."),
    ),
]

HEADER = """<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'; img-src data:">
<title>Chat Account Switcher demo for Windows</title>
<style>
* { box-sizing:border-box }
html { background:#0c1121; color-scheme:dark }
body {
    margin:0; color:#f4f6ff; font:16px/1.55 "Segoe UI Variable", "Segoe UI", sans-serif;
    background:
        radial-gradient(ellipse 58% 630px at 92% 230px, #9877ef33, transparent),
        radial-gradient(ellipse 68% 710px at 4% 345px, #3b89ff40, transparent),
        linear-gradient(180deg,#10172e,#0c1121 1120px);
}
main {
    --edge:clamp(22px,3vw,42px);
    --gap:clamp(26px,4vw,64px);
    max-width:1260px; margin:auto; padding:clamp(32px,6vw,84px) clamp(18px,3vw,48px);
}
header {
    display:flex; justify-content:space-between; align-items:flex-end; gap:18px 32px;
    flex-wrap:wrap; margin:0 var(--edge) clamp(28px,4vw,48px);
}
h1,h2,p,figure { margin:0 }
h1 { font-size:clamp(32px,4.4vw,58px); line-height:1.12; letter-spacing:-.045em; font-weight:600 }
header small {
    display:block; color:#b2c8ff; font-weight:600; letter-spacing:.12em;
    font-size:12px; text-transform:uppercase; margin-bottom:12px;
}
header p { max-width:38ch; padding-bottom:2px; color:#c5cde3 }
section {
    display:grid; grid-template-columns:repeat(2,minmax(0,1fr)); gap:var(--gap);
    padding:clamp(40px,5vw,68px) var(--edge);
}
section + section { border-top:1px solid #c0ceff1e }
section:first-of-type {
    padding-block:var(--edge); border-radius:30px;
    background:
        radial-gradient(ellipse at 95% 2%,#dfcaff20,transparent 60%),
        linear-gradient(119deg,#e1ecff21,#ced6ff0d 67%,#c5caff14);
    box-shadow:inset 0 1px 0 #ffffff30,inset 0 0 0 1px #c9d7ff20,0 24px 60px #02091c33;
}
section:nth-of-type(2) { border-top:none }
figure { display:flex; flex-direction:column; gap:22px; min-width:0 }
.capture { display:grid; grid-template-columns:minmax(0,1fr); flex:1; place-items:center; min-width:0 }
img {
    display:block; max-width:100%; height:auto; border-radius:14px;
    box-shadow:0 3px 8px #02071226,0 20px 44px -12px #0006147a;
    outline:1px solid #ffffff17;
}
figcaption { text-align:center }
h2 { font-size:clamp(19px,1.7vw,22px); font-weight:600; letter-spacing:-.024em; line-height:1.35 }
figcaption p { max-width:43ch; margin:6px auto 0; font-size:15px; color:#b8c3dc }
section:first-of-type p { color:#cdd6ec }
@supports (grid-template-rows:subgrid) {
    section { row-gap:24px }
    figure { display:grid; grid-row:span 2; grid-template-rows:subgrid }
}
@media (max-width:820px) {
    main { max-width:620px; --edge:clamp(12px,4vw,26px) }
    header { display:block }
    header p { margin-top:14px }
    section { grid-template-columns:minmax(0,1fr); row-gap:38px; padding-block:36px }
    section:first-of-type { border-radius:24px; padding-bottom:28px }
    figure { display:flex; gap:18px; grid-row:auto }
}
@media (forced-colors:active) {
    img,section:first-of-type { outline:1px solid CanvasText }
}
</style>
</head>
<body>
<main>
<header>
<div><small>Windows offline demo by Envesko</small><h1>Chat Account Switcher Preview</h1></div>
<p>This demo uses fictional profiles. It doesn’t open ChatGPT or change Windows settings.</p>
</header>"""


def demo_name(version, kind):
    if not re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+-preview\.[0-9]+", version):
        raise ValueError("Only a preview build can be bundled here.")
    if kind not in ("Manager", "Setup"):
        raise ValueError("Unknown demo.")
    return f"ChatAccountSwitcher-{kind}Demo-{version}-win-x64.zip"


def write_demo(dest, files):
    with ZipFile(dest, "w") as archive:
        for name, data in files.items():
            archive.writestr(ZipInfo(name), data, compress_type=ZIP_DEFLATED)
    with ZipFile(dest) as archive:
        if archive.namelist() != list(files) or archive.testzip() is not None:
            raise RuntimeError("Unexpected preview contents.")
        for name, data in files.items():
            if archive.read(name) != data:
                raise RuntimeError(f"Package mismatch for {name}")
    digest = hashlib.sha256(dest.read_bytes()).hexdigest()
    dest.with_suffix(".zip.sha256").write_text(f"{digest}  {dest.name}\n", encoding="ascii")
    print(f"Verified {dest.name} with {len(files)} files. SHA-256 {digest}")
    return dest


def package(version, expected_hash):
    name = demo_name(version, "Manager")
    exe = ROOT / "preview/ProfileManagerPreview.exe"
    program = exe.read_bytes()
    if hashlib.sha256(program).hexdigest() != expected_hash.lower():
        raise ValueError("The demo changed after compilation. Run build.ps1 -Package again.")
    gallery = ROOT / "preview/Gallery.html"
    pages = [HEADER]
    originals = []
    for pair in PAIRS:
        pages.append("<section>")
        for key, title, description in pair:
            data = (ROOT / "artifacts" / (key + ".png")).read_bytes()
            originals.append(data)
            src = base64.b64encode(data).decode("ascii")
            label = html.escape(title)
            pages.append(
                f'<figure><div class="capture"><img alt="{label}" src="data:image/png;base64,{src}"></div>'
                f'<figcaption><h2>{label}</h2><p>{html.escape(description)}</p></figcaption></figure>'
            )
        pages.append("</section>")
    pages.append("</main></body></html>")
    gallery.write_text("\n".join(pages),encoding="utf-8")
    embedded = re.findall(r'src="data:image/png;base64,([^"]+)"',gallery.read_text(encoding="utf-8"))
    if [base64.b64decode(payload,validate=True) for payload in embedded] != originals:
        raise RuntimeError("An embedded screenshot does not match its source.")
    print("Verified",len(originals),"embedded screenshots")
    # Keep the demo separate from its writable sample folder and from the four native programs.
    files = {
        exe.name: program,
        gallery.name: gallery.read_bytes(),
        "README.md": (ROOT / "docs/Preview.md").read_bytes(),
    }
    output = ROOT / "dist"
    output.mkdir(exist_ok=True)
    return write_demo(output / name, files)


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit("Run build.ps1 -Package to compile and test the demo before packaging.")
    package(sys.argv[1], sys.argv[2])
