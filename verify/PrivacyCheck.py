"""Exercise distribution checks with synthetic data only."""
from io import BytesIO
from pathlib import Path
import sys
from zipfile import ZIP_DEFLATED, ZipFile

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from release_privacy import check_bytes


def archive(name, data, comment=b""):
    output = BytesIO()
    with ZipFile(output, "w", ZIP_DEFLATED) as bundle:
        bundle.writestr(name, data)
        bundle.comment = comment
    return output.getvalue()


def reject(name, data, marker):
    try:
        check_bytes(data, name)
    except ValueError as error:
        if marker in str(error):
            raise AssertionError("A rejected value was printed.")
        return
    raise AssertionError("Accepted private sample data.")


if __name__ == "__main__":
    sample = "fixture" + "@example.invalid"
    path = "C:" + "\\Users\\" + "SampleAccount" + "\\test"
    reject("support.md", sample.encode(), sample)
    reject("setup.exe", path.encode("utf-16-le"), path)
    demo = archive("README.md", sample.encode())
    reject("release.zip", archive("demos/demo.zip", demo), sample)
    reject("release.zip", archive(sample + ".md", b"public"), sample)
    reject("release.zip", archive("demo.txt", b"public", sample.encode()), sample)
    reject("release.zip", archive("demo.txt", b"public") + sample.encode(), sample)
    # This short sample resembles an address only in its DEFLATE representation.
    binary = bytes([150, 151, 152, 49, 80, 97, 109, 1, 141, 80])
    check_bytes(archive("demo.bin", binary), "demo.zip")
    check_bytes(archive("demos/demo.zip", archive("README.md", b"Envesko")), "release.zip")
    print("Checked synthetic contact data in guides, binaries and nested downloads.")
