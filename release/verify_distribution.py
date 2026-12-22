"""Verify installer/OTA archives before they can be offered as a GitHub update."""
import argparse
import hashlib
import json
import re
import stat
from pathlib import Path, PurePosixPath
from zipfile import ZipFile


def verify_archive(path, version, *, full):
    prefix = "ArabicGames-Windows/" if full else "files/"
    manifest = "manifest.json" if full else "patch.json"
    entrypoint = "Install.ps1" if full else "Reading-Fix.ps1"
    expected_suffix = "-Full-Install.zip" if full else "-Update.zip"
    if not str(path).endswith("ArabicGames-Windows-" + version + expected_suffix):
        raise ValueError("Unexpected OTA filename")
    if Path(path).stat().st_size > 1024**3:
        raise ValueError("Compressed update exceeds client limit")
    with ZipFile(path) as archive:
        items = archive.infolist()
        if not items or len(items) > 10000 or sum(i.file_size for i in items) > 2*1024**3:
            raise ValueError("Invalid archive size")
        files = {}
        seen = set()
        for item in items:
            name = item.filename
            parts = PurePosixPath(name).parts
            if (not parts or name.startswith("/") or "\\" in name or ":" in name or
                    ".." in parts or stat.S_ISLNK(item.external_attr >> 16)):
                raise ValueError("Unsafe archive path")
            if name.casefold() in seen:
                raise ValueError("Duplicate archive entry")
            seen.add(name.casefold())
            if not item.is_dir():
                files[name] = item
        for required in (manifest, entrypoint, prefix+"GameTranslator.exe"):
            if required not in files:
                raise ValueError(f"Missing {required}")
        listed = json.loads(archive.read(manifest))
        if listed["version"] != version:
            raise ValueError("Manifest version mismatch")
        covered = set()
        for record in listed["files"]:
            filename = prefix + record["path"]
            digest = record["sha256"]
            if filename not in files or filename in covered or not re.fullmatch(r"[a-fA-F0-9]{64}", digest):
                raise ValueError(f"Invalid manifest record: {filename}")
            with archive.open(filename) as fp:
                actual = hashlib.file_digest(fp, "sha256").hexdigest()
            if actual != digest.lower():
                raise ValueError(f"Failed checksum: {filename}")
            covered.add(filename)
        expected = {name for name in files if name.startswith(prefix)}
        if covered != expected:
            raise ValueError("Manifest does not fully cover installed payload")
        if archive.testzip() is not None:
            raise ValueError("Archive CRC failed")
    print(f"{path}: version {version}, verified {len(covered)} payload files")


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--version", required=True)
    p.add_argument("--full", required=True)
    p.add_argument("--update", required=True)
    args = p.parse_args()
    verify_archive(args.full, args.version, full=True)
    verify_archive(args.update, args.version, full=False)


if __name__ == "__main__":
    main()
