#!/usr/bin/env python3
"""Validate an Android Preview APK before and after signing it."""
import argparse
import hashlib
import re
import subprocess
from pathlib import Path
from zipfile import ZipFile

PACKAGE = "dev.arabicgames.phone.preview"


def require(condition, message):
    if not condition:
        raise SystemExit(message)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("apk", type=Path)
    parser.add_argument("version")
    parser.add_argument("code", type=int)
    parser.add_argument("sha256")
    parser.add_argument("--aapt2", required=True)
    parser.add_argument("--unsigned", action="store_true")
    args = parser.parse_args()
    require(re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+", args.version), "Invalid version")
    require(62 < args.code <= 2_100_000_000, "Version code must be above the 0.5.35 baseline")
    require(re.fullmatch(r"[0-9a-f]{64}", args.sha256), "Invalid SHA-256")
    require(0 < args.apk.stat().st_size <= 250_000_000, "Unexpected APK size")
    with args.apk.open("rb") as stream:
        require(hashlib.file_digest(stream, "sha256").hexdigest() == args.sha256, "APK SHA-256 mismatch")
    with ZipFile(args.apk) as archive:
        names = archive.namelist()
        require(len(names) == len(set(names)), "Duplicate APK entries")
        require("AndroidManifest.xml" in names and "classes.dex" in names, "Missing APK entries")
        require("assets/dex-private-memory.jsonl" not in names, "Unexpected personal memory")
        abis = {name.split("/")[1] for name in names if name.startswith("lib/") and name.endswith(".so")}
        require(abis == {"arm64-v8a"}, "Unexpected APK architecture")
        if args.unsigned:
            require(not any(re.fullmatch(r"META-INF/[^/]+\.(?:SF|RSA|DSA|EC)", n, re.I) for n in names),
                    "APK contains a JAR signature")
            with args.apk.open("rb") as stream:
                seek = archive.start_dir - len(b"APK Sig Block 42")
                require(seek >= 0, "Invalid ZIP layout")
                stream.seek(seek)
                require(stream.read(16) != b"APK Sig Block 42", "APK contains an Android signing block")
    badging = subprocess.run([args.aapt2, "dump", "badging", str(args.apk.resolve())],
                             check=True, capture_output=True, text=True, timeout=30).stdout
    entry = next((line for line in badging.splitlines() if line.startswith("package: ")), "")
    fields = dict(re.findall(r"(\w+)='([^']*)'", entry))
    require(fields.get("name") == PACKAGE, "Unexpected application ID")
    require(fields.get("versionName") == args.version, "Unexpected version name")
    require(fields.get("versionCode") == str(args.code), "Unexpected version code")
    require("application-debuggable" not in badging.splitlines(), "APK is debuggable")
    print(f"Verified {PACKAGE} {args.version} ({args.code}), SHA-256 {args.sha256}")


if __name__ == "__main__":
    main()
