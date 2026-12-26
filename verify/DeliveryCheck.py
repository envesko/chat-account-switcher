"""Test draft delivery and recovery offline, optionally with staged Windows files."""
from hashlib import sha256
from io import BytesIO
import os
from pathlib import Path
import re
import sys
from tempfile import TemporaryDirectory
from unittest.mock import patch
from zipfile import ZipFile

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import release_draft as release
from release_assets import ROOT, INSTALLER, check_files


class Repository:
    def __init__(self, commit):
        self.commit = commit
        self.record = None
        self.uploads = {}
        self.interrupt = True
        self.artifacts = []
        self.conclusion = None

    def request(self, path, *, draft=None, asset=None):
        if path == "actions/runs/123":
            return dict(id=123, event="push", head_sha=self.commit, path=".github/workflows/release.yml",
                        conclusion=self.conclusion)
        if path == "actions/runs/123/artifacts":
            return dict(total_count=len(self.artifacts), artifacts=self.artifacts)
        if path.startswith("commits/"):
            return {"sha": self.commit}
        if path == "releases?per_page=100&page=1":
            return [self.record] if self.record else []
        if draft is not None:
            assert path == "releases" and draft["draft"] and self.record is None
            self.record = dict(draft, id=42, assets=[])
            return self.record
        if asset is not None:
            assert path == "releases/42/assets" and self.record["draft"] and asset.name not in self.uploads
            if self.interrupt and self.uploads:
                raise ConnectionError("Interrupted after the ZIP.")
            self.uploads[asset.name] = data = asset.read_bytes()
            result = dict(name=asset.name, state="uploaded", id=len(self.uploads),
                          digest="sha256:" + sha256(data).hexdigest())
            self.record["assets"].append(result)
            return result
        assert path == "releases/42"
        return self.record


def sample_files(archive):
    installer = b"offline sample"
    sidecar = (sha256(installer).hexdigest() + "  " + INSTALLER + "\r\n").encode("ascii")
    output = BytesIO()
    with ZipFile(output, "w") as bundle:
        bundle.writestr(INSTALLER, installer)
        bundle.writestr(INSTALLER + ".sha256", sidecar)
    data = output.getvalue()
    return {archive: data, archive + ".sha256": (sha256(data).hexdigest() + "  " + archive + "\n").encode("ascii"),
            INSTALLER: installer, INSTALLER + ".sha256": sidecar}


def rejected(message, operation):
    try:
        operation()
    except ValueError as error:
        if message not in str(error):
            raise
        return
    raise AssertionError("Expected refusal for " + message)


def exercise(root, source):
    info = (ROOT / "src" / "AssemblyInfo.cs").read_text(encoding="utf-8-sig")
    version = re.search(r'AssemblyInformationalVersion\("([^"]+)"\)', info)[1]
    tag, commit, run = "v" + version, "b" * 40, "123"
    archive = release.expected_names(tag)[0]
    files = sample_files(archive) if source is None else {
        name: (source / name).read_bytes() for name in check_files(source, version)}
    api = Repository(commit)
    folder = root / "assets"
    with patch.dict(os.environ, {"GITHUB_REPOSITORY": "example/project"}), \
            patch.object(release, "OUT", folder), patch.object(release, "github", api.request), \
            patch.object(release, "download_zip", return_value=files[archive]) as download:
        assert release.resume(tag, commit, run) == ""
        folder.mkdir()
        for name, data in files.items():
            (folder / name).write_bytes(data)
        hashes = {name: sha256(data).hexdigest() for name, data in files.items()}
        body = release.notes(tag, commit, run, hashes)
        repo = "https://github.com/example/project"
        for name in files:
            assert body.count(f"]({repo}/releases/download/{tag}/{name})") == 1, "Missing versioned download"
        assert f"]({repo}/blob/{commit}/SECURITY.md)" in body, "Missing private reporting instructions"
        assert f"]({repo}/blob/{commit}/docs/Traffic.md)" in body, "Missing traffic disclosure"
        api.artifacts.append(dict(name=release.record_name(body), expired=False))
        try:
            release.prepare(tag, commit, run, "")
        except ConnectionError:
            assert list(api.uploads) == [archive]
        else:
            raise AssertionError("Missing upload interruption.")
        api.interrupt = False
        starter = dict(name=archive + ".sha256", id=2, state="starter", size=0, digest=None)
        with patch.dict(api.record, {"assets": api.record["assets"] + [starter.copy()]}):
            rejected("starter asset reserves " + starter["name"], lambda: release.resume(tag, commit, run))
            rejected("Keep the draft unpublished", lambda: release.prepare(tag, commit, run, "42"))
            download.assert_not_called()
            assert api.record["draft"] and api.record["assets"][-1] == starter
            assert api.uploads == {archive: files[archive]}

        folder.rename(root / "initial")
        rejected("different build", lambda: release.resume(tag, commit, "999"))
        with patch.dict(api.record, {"assets": []}):
            rejected("original ZIP", lambda: release.resume(tag, commit, run))
        with patch.object(release, "download_zip", return_value=b"changed"):
            rejected("Stored ZIP", lambda: release.resume(tag, commit, run))
        prior = release.resume(tag, commit, run)
        assert prior == "42"
        download.assert_called_once_with(api.record["assets"][0])
        assert {item.name: item.read_bytes() for item in folder.iterdir()} == files
        rejected("original release draft", lambda: release.prepare(tag, commit, run, "43"))
        rejected("appeared", lambda: release.prepare(tag, commit, run, ""))
        expected = release.prepare(tag, commit, run, prior)
        assert api.uploads == files
        assert release.prepare(tag, commit, run, prior) == expected
        inspect = lambda: release.inspect_release(prior, tag, commit, draft=True, run=run)
        with patch.dict(api.record, {"immutable": True}):
            rejected("cannot accept", inspect)
        with patch.dict(api.record, {"body": api.record["body"] + "changed"}):
            rejected("notes", inspect)
        with patch.dict(api.record, {"body": body.replace("/SECURITY.md)", "/issues)")}):
            rejected("notes", inspect)
        with patch.dict(api.record, {"body": body.replace(f"/download/{tag}/", "/latest/download/")}):
            rejected("notes", inspect)
        with patch.dict(api.record, {"assets": api.record["assets"] + [{"name": "extra"}]}):
            rejected("Unexpected", inspect)
        with patch.dict(api.record["assets"][0], {"digest": "sha256:" + "0" * 64}):
            rejected("could not verify", inspect)
        with patch.object(api, "commit", "c" * 40):
            rejected("tag changed", inspect)
        api.record.update(draft=False, immutable=True)
        rejected("publication state", lambda: release.prepare(tag, commit, run, prior))
        published = lambda: release.inspect_release(prior, tag, commit, draft=False)
        rejected("Unexpected Windows build run", published)
        api.conclusion = "success"
        assert published()[0] == expected
        for incomplete in ({"state": "starter"}, {"size": 0}):
            with patch.dict(api.record["assets"][0], incomplete):
                rejected("Pause distribution", published)
        with patch.dict(api.artifacts[0], {"expired": True}):
            rejected("independent Actions", published)
        changed = dict(hashes, **{INSTALLER: "a" * 64})
        with patch.dict(api.record, {"body": release.notes(tag, commit, run, changed)}), \
                patch.dict(api.record["assets"][-1], {"digest": "sha256:" + changed[INSTALLER]}):
            rejected("independent Actions", published)
        with patch.dict(api.record, {"assets": api.record["assets"][:-1]}):
            rejected("incomplete", published)
        print("Verified draft recovery, unchanged downloads and read-only publication checks offline.")


if __name__ == "__main__":
    with TemporaryDirectory() as scratch:
        exercise(Path(scratch), Path(sys.argv[1]) if len(sys.argv) > 1 else None)
