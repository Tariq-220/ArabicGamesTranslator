#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-only
"""Package the experimental LG webOS receiver and its JS pairing service.

Use LG's official CLI rather than constructing an app-only Debian archive.
The service must be present in the same package for code pairing to work.
"""
import argparse
import io
import json
import os
import pathlib
import re
import shutil
import subprocess
import sys
import tarfile
import tempfile

ROOT = pathlib.Path(__file__).resolve().parents[1]
parser = argparse.ArgumentParser(description="Package Dex and its LG webOS pairing service")
parser.add_argument("--app-dir", type=pathlib.Path, default=ROOT / "tv/webos")
parser.add_argument("--service-dir", type=pathlib.Path, default=ROOT / "tv/webos-service")
parser.add_argument("--out-dir", type=pathlib.Path, default=ROOT / "tv/packages")
parser.add_argument("--version", default="auto")
parser.add_argument("--ares-package", default=shutil.which("ares-package"))
args = parser.parse_args()

if not args.ares_package:
    sys.exit("Install the official LG CLI: npm install -g @webos-tools/cli@3.2.6")
def ares(*values):
    command = [args.ares_package, *values]
    if os.name == "nt" and pathlib.Path(args.ares_package).suffix.lower() in (".cmd", ".bat"):
        command = ["cmd.exe", "/d", "/s", "/c", subprocess.list2cmdline(command)]
    subprocess.run(command, check=True)

args.out_dir.mkdir(parents=True, exist_ok=True)
out = args.out_dir.resolve()
meta = json.loads((args.app_dir / "appinfo.json").read_text(encoding="utf-8"))
version = meta["version"] if args.version == "auto" else args.version
if not re.fullmatch(r"\d+\.\d+\.\d+", version):
    sys.exit("Invalid webOS version")
if meta["id"] != "com.gametranslator.tv":
    sys.exit("Unexpected Dex LG app identifier")
expected = out / f'{meta["id"]}_{version}_all.ipk'

with tempfile.TemporaryDirectory(prefix="dex-webos-") as temp:
    app = pathlib.Path(temp) / "app"
    service = pathlib.Path(temp) / "service"
    shutil.copytree(args.app_dir, app)
    shutil.copytree(args.service_dir, service)
    meta["version"] = version
    (app / "appinfo.json").write_text(json.dumps(meta, ensure_ascii=False, indent=2), encoding="utf-8")
    source = (app / "app.js").read_text(encoding="utf-8")
    source,n = re.subn(r"var APP_VERSION = '[0-9.]+';", f"var APP_VERSION = '{version}';", source, count=1)
    if n!=1:
        sys.exit("Version banner not found")
    (app / "app.js").write_text(source, encoding="utf-8")
    service_meta = json.loads((service / "package.json").read_text(encoding="utf-8"))
    service_meta["version"] = version
    (service / "package.json").write_text(json.dumps(service_meta, indent=2), encoding="utf-8")
    # Package in fresh staging, so stale prior files cannot masquerade as a new package.
    stage = pathlib.Path(temp) / "out"
    stage.mkdir()
    ares("-n", "-o", str(stage), str(app), str(service))
    built=stage / expected.name
    if not built.is_file():
        sys.exit("LG CLI did not generate the expected file")
    # Verify both the web app and service are included before copying to output.
    with built.open("rb") as fh:
        if fh.read(8)!=b"!<arch>\n":
            sys.exit("Unsupported IPK archive")
        data=None
        while (header:=fh.read(60)):
            if len(header)!=60 or header[58:60]!=b"`\n":
                sys.exit("Malformed IPK")
            size=int(header[48:58].decode("ascii").strip())
            member=fh.read(size)
            if size % 2:
                fh.read(1)
            if header[:16].decode("ascii").strip().rstrip("/")=="data.tar.gz":
                data=member
                break
        if data is None:
            sys.exit("IPK is missing data.tar.gz")
        with tarfile.open(fileobj=io.BytesIO(data),mode="r:gz") as archive:
            entries={entry.name.lstrip("./") for entry in archive.getmembers()}
            required={
                "usr/palm/applications/com.gametranslator.tv/appinfo.json",
                "usr/palm/applications/com.gametranslator.tv/app.js",
                "usr/palm/services/com.gametranslator.tv.pairing/package.json",
                "usr/palm/services/com.gametranslator.tv.pairing/services.json",
                "usr/palm/services/com.gametranslator.tv.pairing/service.js",
                "usr/palm/services/com.gametranslator.tv.pairing/pairing.js",
            }
            missing=required-entries
            if missing:
                sys.exit("Incomplete developer IPK: "+", ".join(sorted(missing)))
    ares("-I", str(built))
    shutil.copyfile(built,expected)
print(f"Created verified experimental LG IPK: {expected}")
