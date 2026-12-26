"""Prepare a Windows release draft or verify a published release without modifying it."""
from hashlib import sha256
from http.client import HTTPSConnection
from io import BytesIO
import json
import os
import re
import subprocess
import sys
from urllib.parse import urlencode
from zipfile import ZipFile

from release_assets import INSTALLER, OUT, archive_name, check_files, require, version_for


def github(path, *, draft=None, asset=None):
    url = f"/repos/{os.environ['GITHUB_REPOSITORY']}/{path}"
    headers = {"Authorization": "Bearer " + os.environ["GH_TOKEN"],
               "Accept": "application/vnd.github+json", "User-Agent": "chat-account-switcher-release"}
    host, body = "api.github.com", None
    if draft is not None:
        require(path == "releases" and draft.get("draft") is True, "Only a draft can be created.")
        body = json.dumps(draft).encode("utf-8")
        headers["Content-Type"] = "application/json"
    elif asset is not None:
        host = "uploads.github.com"
        headers["Content-Type"] = "application/octet-stream"
        url += "?" + urlencode({"name": asset.name})
        body = asset.read_bytes()
    connection = HTTPSConnection(host, timeout=90)
    try:
        connection.request("POST" if body is not None else "GET", url, body=body, headers=headers)
        response = connection.getresponse()
        require(response.status == (201 if body is not None else 200),
                f"GitHub returned HTTP {response.status} for {path}.")
        return json.loads(response.read())
    finally:
        connection.close()


def expected_names(tag):
    version = version_for(tag)
    archive = archive_name(version)
    # The complete ZIP is durable recovery input if a later upload stops.
    return [archive, archive + ".sha256", INSTALLER + ".sha256", INSTALLER]


def notes(tag, commit, run, hashes):
    base = "https://github.com/" + os.environ["GITHUB_REPOSITORY"]
    downloads = f"{base}/releases/download/{tag}"
    names = expected_names(tag)
    archive = names[0]
    table = "\n".join(f"| `{name}` | `{hashes[name]}` |" for name in names)
    return f"""**Unsigned Windows x64 installer from Envesko.** Windows may warn about the publisher.
Keep Windows protections on. Check the download before running it.

- [Download the installer]({downloads}/{INSTALLER}) · [Installer checksum]({downloads}/{INSTALLER}.sha256)
- [Download the ZIP with the installer, guides and offline demos]({downloads}/{archive}) · [ZIP checksum]({downloads}/{archive}.sha256)

Use a spare Windows account for this preview. Uninstalling keeps profile data and sign-ins.

[Get started]({base}/blob/{commit}/QUICKSTART.md) · [Changes and limitations]({base}/blob/{commit}/RELEASE-NOTES.md)

[Network traffic]({base}/blob/{commit}/docs/Traffic.md) · [Report a problem privately]({base}/blob/{commit}/SECURITY.md)

## Build record

[Source {commit}]({base}/commit/{commit}) · [Windows build {run}]({base}/actions/runs/{run})

| File | SHA-256 |
| --- | --- |
{table}"""


def record_name(body):
    return "windows-build-" + sha256(body.encode("utf-8")).hexdigest()


def check_record(body, commit, run, published):
    # The Actions record is independent of the editable release notes and assets.
    path = "actions/runs/" + run
    build = github(path)
    require(str(build["id"]) == run and build["event"] == "push" and build["head_sha"] == commit
            and build["path"] == ".github/workflows/release.yml"
            and (not published or build["conclusion"] == "success"), "Unexpected Windows build run.")
    records = github(path + "/artifacts")
    require(records["total_count"] == 1 and len(records["artifacts"]) == 1
            and not records["artifacts"][0]["expired"]
            and records["artifacts"][0]["name"] == record_name(body),
            "The independent Actions build record is missing, expired or different.")


def existing(tag):
    # The public tag lookup excludes drafts. A writer can list both states.
    matches = []
    page = 1
    while True:
        releases = github(f"releases?per_page=100&page={page}")
        matches.extend(item for item in releases if item["tag_name"] == tag)
        if len(releases) < 100:
            break
        page += 1
    require(len(matches) <= 1, "Multiple releases use this tag. Stop for review.")
    return matches[0] if matches else None


def check_asset(name, item, digest, *, draft):
    state = item.get("state")
    if state == "starter" or item.get("size") == 0:
        kind = "starter" if state == "starter" else "zero-byte"
        action = ("Keep the draft unpublished. Use a new reviewed version and tag."
                  if draft else "Pause distribution and follow the release plan.")
        raise ValueError(f"A {kind} asset reserves {name}. Do not replace or delete it. {action}")
    require(state == "uploaded" and item.get("digest") == "sha256:" + digest,
            f"GitHub could not verify {name}. Do not replace an existing asset.")


def inspect_release(release_id, tag, commit, *, draft, run=None):
    require(str(release_id).isdigit(), "Expected a release ID.")
    current = github(f"releases/{release_id}")
    require(str(current["id"]) == str(release_id) and current["tag_name"] == tag
            and current["draft"] is draft and current["prerelease"] == ("-preview." in tag),
            "Release ID, tag or publication state changed.")
    require(not draft or not current.get("immutable"), "The draft cannot accept files.")
    require(github("commits/" + tag)["sha"] == commit, "Release tag changed.")
    body = (current.get("body") or "").replace("\r\n", "\n").strip()
    match = re.search(r"\[Windows build ([0-9]+)\]", body)
    require(match and (run is None or match[1] == run), "The draft belongs to a different build.")
    names = expected_names(tag)
    rows = re.findall(r"^\| `([\w.-]+)` \| `([a-f0-9]{64})` \|$", body, re.MULTILINE)
    hashes = dict(rows)
    require(list(hashes) == names and len(rows) == len(names)
            and body == notes(tag, commit, match[1], hashes), "The release notes or build record changed.")
    if not draft:
        check_record(body, commit, match[1], True)
    assets = {item["name"]: item for item in current["assets"]}
    require(len(assets) == len(current["assets"]) and assets.keys() <= hashes.keys(),
            "Unexpected or duplicate release asset.")
    for name, item in assets.items():
        check_asset(name, item, hashes[name], draft=draft)
    if not draft:
        require(assets.keys() == hashes.keys(), "Published downloads are incomplete.")
    return hashes, assets


def download_zip(asset):
    # gh follows the authenticated asset download redirect without saving its URL.
    require(str(asset["id"]).isdigit(), "Expected an asset ID.")
    return subprocess.check_output(["gh", "api", "-H", "Accept: application/octet-stream",
                                    "repos/" + os.environ["GITHUB_REPOSITORY"] + "/releases/assets/" + str(asset["id"])])


def restore(tag, hashes, assets):
    archive = expected_names(tag)[0]
    require(archive in assets, "The original ZIP was not uploaded. Review before using a new version.")
    payload = download_zip(assets[archive])
    require(sha256(payload).hexdigest() == hashes[archive], "Stored ZIP differs from the build record.")
    with ZipFile(BytesIO(payload)) as bundle:
        installer = bundle.read(INSTALLER)
        checksum = bundle.read(INSTALLER + ".sha256")
    OUT.mkdir()
    for name, data in [(archive, payload), (archive + ".sha256", (hashes[archive] + "  " + archive + "\n").encode("ascii")),
                       (INSTALLER, installer), (INSTALLER + ".sha256", checksum)]:
        require(sha256(data).hexdigest() == hashes[name], "The original downloads cannot be recovered.")
        (OUT / name).write_bytes(data)


def prepare(tag, commit, run, prior_id):
    version = version_for(tag)
    hashes = check_files(OUT, version)
    found = existing(tag)
    body = notes(tag, commit, run, hashes)
    check_record(body, commit, run, False)
    if prior_id:
        require(found is not None and str(found["id"]) == prior_id, "The original release draft changed.")
    else:
        require(found is None, "A release appeared during the build. Review its identity.")
        require(github("commits/" + tag)["sha"] == commit, "Release tag changed.")
        found = github("releases", draft={"tag_name": tag, "target_commitish": commit,
                        "name": "Chat Account Switcher " + version, "draft": True,
                        "prerelease": "-preview." in tag, "body": body})
    release_id = found["id"]
    for name in expected_names(tag):
        recorded, assets = inspect_release(release_id, tag, commit, draft=True, run=run)
        require(hashes == recorded, "The files differ from the original draft.")
        if name not in assets:
            result = github(f"releases/{release_id}/assets", asset=OUT / name)
            require(result.get("name") == name, "GitHub did not confirm the uploaded file.")
            check_asset(name, result, hashes[name], draft=True)
    recorded, assets = inspect_release(release_id, tag, commit, draft=True, run=run)
    require(recorded == hashes and assets.keys() == hashes.keys(), "Incomplete release draft.")
    return hashes


def resume(tag, commit, run):
    prior = existing(tag)
    if prior is None:
        return ""
    hashes, assets = inspect_release(prior["id"], tag, commit, draft=True, run=run)
    check_record(notes(tag, commit, run, hashes), commit, run, False)
    restore(tag, hashes, assets)
    require(check_files(OUT, version_for(tag)) == hashes, "Recovered files changed.")
    return str(prior["id"])


if __name__ == "__main__":
    tag = os.environ["RELEASE_TAG"]
    commit = os.environ["GITHUB_SHA"]
    run = os.environ["GITHUB_RUN_ID"]
    version_for(tag)
    command = sys.argv[1]
    if command == "resume":
        prior_id = resume(tag, commit, run)
        with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8") as output:
            print(f"release_id={prior_id}", file=output)
    elif command == "record":
        hashes = check_files(OUT, version_for(tag))
        body = notes(tag, commit, run, hashes)
        with (OUT.parent / "windows-build.md").open("xb") as record:
            record.write(body.encode("utf-8"))
        with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8") as output:
            print("name=" + record_name(body), file=output)
    elif command in ("prepare", "verify"):
        if command == "prepare":
            hashes = prepare(tag, commit, run, os.environ["PRIOR_ID"])
            title = "Draft ready for Windows testing. A maintainer must approve publication."
        else:
            hashes, _ = inspect_release(os.environ["RELEASE_ID"], tag, commit, draft=False)
            title = "Published assets match the release record."
        with open(os.environ["GITHUB_STEP_SUMMARY"], "a", encoding="utf-8") as summary:
            print("### " + title, file=summary)
            for name in expected_names(tag):
                print(f"- {name} SHA-256 **{hashes[name]}**", file=summary)
    else:
        raise SystemExit("Expected resume, record, prepare or verify.")
