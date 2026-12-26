"""Check public source and packaged downloads without echoing matching data."""
from io import BytesIO
from pathlib import Path
import re
from struct import unpack_from
import subprocess
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parent
BINARY_ASSETS = {"assets/App.ico", "screenshots/manager.png", "screenshots/callback.png"}
TEXT_TYPES = {".cs", ".md", ".ps1", ".py", ".yml", ".svg", ".manifest"}
SPECIAL = {".gitignore", ".gitattributes", "LICENSE"}
# Sandbox drivers use the built-in disposable Windows account.
PRIVATE = {
    "user directory": rb"(?:[a-z]:[\\/]+users[\\/]+(?![\\/]|WDAGUtilityAccount\b|Public\b)|/(?:home|users)/[a-z0-9_.-]+/)",
    "email address": rb"(?<![a-z0-9._+-])[a-z0-9._+-]{1,64}@[a-z0-9.-]+\.[a-z]{2,24}\b",
    "Windows account identifier": rb"\bS-1-5-21-(?:\d+-){3}\d+\b",
    "private key": rb"-----BEGIN (?:[A-Z]+ )?PRIVATE KEY-----",
    "embedded credential": rb"(?:https?://[^/\s:@]{1,80}:[^/\s@]{1,128}@|\b(?:gh[pousr]_|github_pat_|glpat-|sk-proj-|sk_live_|xox[baprs]-)[a-z0-9_-]{16,})",
}
PATTERNS = [(name, re.compile(pattern, re.I)) for name, pattern in PRIVATE.items()]


def check_content(data, name):
    # Decode ASCII strings stored as UTF-16 in .NET assemblies as well.
    content = name.encode("utf-8") + b"\n" + data.replace(b"\0", b"")
    for category, pattern in PATTERNS:
        if pattern.search(content):
            raise ValueError(f"Review {category} before distribution. Matched content withheld.")


def check_bytes(data, name, depth=0):
    if not name.lower().endswith(".zip"):
        check_content(data, name)
        return
    if depth >= 2:
        raise ValueError("Unexpected nested archive.")
    # Random compressed bytes can resemble contact details. Check decompressed
    # files plus all bytes outside their payloads, including headers and comments.
    cursor = 0
    with ZipFile(BytesIO(data)) as archive:
        for member in sorted(archive.infolist(), key=lambda item: item.header_offset):
            offset = member.header_offset
            # ZIP local header has 26 fixed bytes followed by two 16-bit lengths.
            filename, extra = unpack_from("<HH", data, offset + 26)
            start = offset + 30 + filename + extra
            end = start + member.compress_size
            if offset < cursor or end > len(data):
                raise ValueError("Unexpected archive layout.")
            check_content(data[cursor:start], name)
            check_bytes(archive.read(member), member.filename, depth + 1)
            cursor = end
    check_content(data[cursor:], name)


def check_tree():
    names = subprocess.check_output(["git", "ls-files", "-z"], cwd=ROOT).decode("utf-8")
    if not names or "release_privacy.py" not in names.split("\0"):
        raise ValueError("Run this check in the tracked source checkout.")
    for number, name in enumerate(names.rstrip("\0").split("\0"), 1):
        path = ROOT / name
        allowed = name in SPECIAL or name in BINARY_ASSETS or path.suffix in TEXT_TYPES
        if (not allowed or name.startswith(("docs/history/", "artifacts/", "dist/", "release-assets/"))
                or path.is_symlink() or not path.is_file()):
            raise ValueError(f"Review unexpected tracked entry {number} before publication.")
        try:
            check_bytes(path.read_bytes(), name)
        except ValueError as error:
            raise ValueError(f"Tracked entry {number}. {error}") from None
    print("Checked tracked source and artwork for private release data.")


if __name__ == "__main__":
    check_tree()
