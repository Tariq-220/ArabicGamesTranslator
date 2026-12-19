#!/usr/bin/env bash
set -euo pipefail

if [[ $# != 4 ]]; then
  echo 'Usage: build-unsigned.sh SOURCE_CHECKOUT VERSION CODE OUTPUT_DIRECTORY' >&2
  exit 2
fi
source=$(realpath "$1")
version=$2
code=$3
mkdir -p "$4"
output=$(realpath "$4")
here=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
BUILD_TOOLS="${ANDROID_HOME:?Set ANDROID_HOME}/build-tools/35.0.0"
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ && "$code" =~ ^[1-9][0-9]{1,9}$ ]]
((code > 62 && code <= 2100000000))
[[ -z "$(git -C "$source" status --porcelain --untracked-files=no)" ]]
commit=$(git -C "$source" rev-parse HEAD)
work=$(mktemp -d)
trap 'rm -rf -- "$work"' EXIT
export DEX_BUILD_OUTPUT="$work/phone"
export DEX_BUILD_MANIFEST="$work/AndroidManifest.xml"
export DEX_BUILD_VERSION="$version"
export DEX_BUILD_CODE="$code"
name="Dex-Phone-$version-Preview-arm64-unsigned.apk"
test ! -e "$output/$name"
test ! -e "$output/source-and-hashes.json"
if [[ -n "${DEX_SIGNING_KEYSTORE:-}${DEX_STORE_PASSWORD_FILE:-}${DEX_KEY_PASSWORD_FILE:-}" ]]; then
  echo 'Use a clean build environment without any signing credentials.' >&2
  exit 1
fi
export ANDROID_USER_HOME="$work/android-user"
mkdir -p "$ANDROID_USER_HOME"

# Resolve only the native files pinned by the approved source revision.
python3 - "$source" "$work" <<'PY'
import hashlib
import json
import subprocess
import sys
from pathlib import Path
from zipfile import ZipFile

phone = Path(sys.argv[1]) / "android/phone/src/main"
assets = phone / "assets"
ps5 = json.loads((assets / "ps5-native/native-build-info.json").read_text())
ct2 = json.loads((assets / "ct2-native/native-build-info.json").read_text())
expected = {"libgtnative.so": ps5["sha256"], **ct2["files"]}
target = phone / "jniLibs/arm64-v8a"
missing = []
for name, digest in expected.items():
    if Path(name).name != name or not name.endswith(".so"):
        raise SystemExit("Invalid native library name")
    file = target / name
    if not file.exists():
        missing.append(name)
    elif hashlib.sha256(file.read_bytes()).hexdigest() != digest:
        raise SystemExit(f"Existing native input does not match the approved revision: {name}")
if missing:
    apk = Path(sys.argv[2]) / "native-source.apk"
    url = ("https://github.com/Tariq-220/ArabicGamesTranslator/releases/download/"
           "android-v0.4.14-tv0.3.10/ArabicGames-Phone-0.4.14-arm64.apk")
    subprocess.run(["curl", "-fLsS", "--max-time", "120", "--output", str(apk), url], check=True)
    with apk.open("rb") as stream:
        if hashlib.file_digest(stream, "sha256").hexdigest() != "20a461e0b02eb1b5ebf76383d3c823ff38a12de32ef2972bae8f99875a3740e0":
            raise SystemExit("Unexpected native runtime artifact digest")
    target.mkdir(parents=True, exist_ok=True)
    with ZipFile(apk) as archive:
        validated = {}
        for name in missing:
            data = archive.read("lib/arm64-v8a/" + name)
            if hashlib.sha256(data).hexdigest() != expected[name]:
                raise SystemExit(f"Unexpected native library digest: {name}")
            validated[name] = data
        for name, data in validated.items():
            (target / name).write_bytes(data)
PY

cat > "$DEX_BUILD_MANIFEST" <<'XML'
<manifest xmlns:android="http://schemas.android.com/apk/res/android"
          xmlns:tools="http://schemas.android.com/tools">
    <application android:label="Dex Preview" tools:replace="android:label"/>
</manifest>
XML

cat > "$work/preview.init.gradle" <<'GROOVY'
beforeProject { p ->
    if (p.path == ':phone') {
        p.layout.buildDirectory.set(new File(System.getenv('DEX_BUILD_OUTPUT')))
        p.plugins.withId('com.android.application') {
            p.androidComponents.finalizeDsl { dsl ->
                dsl.buildToolsVersion = '35.0.0'
                dsl.defaultConfig.versionCode = Integer.parseInt(System.getenv('DEX_BUILD_CODE'))
                dsl.defaultConfig.versionName = System.getenv('DEX_BUILD_VERSION')
                dsl.buildTypes.debug.applicationIdSuffix = '.preview'
                dsl.buildTypes.debug.signingConfig = null
                dsl.sourceSets.debug.manifest.srcFile System.getenv('DEX_BUILD_MANIFEST')
            }
        }
    }
}
GROOVY

gradle=(bash "$source/android/gradlew")
if [[ -n "${DEX_GRADLE_EXECUTABLE:-}" ]]; then gradle=("$DEX_GRADLE_EXECUTABLE"); fi
args=(-p "$source/android" --no-daemon --max-workers=1 --console=plain)
if [[ -n "${DEX_GRADLE_INIT_SCRIPT:-}" ]]; then args+=(-I "$DEX_GRADLE_INIT_SCRIPT"); fi
if [[ "${DEX_GRADLE_OFFLINE:-}" == 1 ]]; then args+=(--offline); fi
"${gradle[@]}" "${args[@]}" -I "$work/preview.init.gradle" :phone:assembleDebug
mapfile -t candidates < <(find "$DEX_BUILD_OUTPUT/outputs/apk/debug" -maxdepth 1 -type f -name '*.apk')
[[ ${#candidates[@]} == 1 ]]
sha=$(sha256sum "${candidates[0]}" | awk '{print $1}')
python3 "$here/private-repo/scripts/verify-preview.py" "${candidates[0]}" "$version" "$code" "$sha" \
  --aapt2 "$BUILD_TOOLS/aapt2" --unsigned
cp --no-clobber "${candidates[0]}" "$output/$name"
python3 - "$output/$name" "$commit" "$version" "$code" "$sha" <<'PY'
import json
import sys
from pathlib import Path
apk = Path(sys.argv[1])
metadata = {"file": apk.name, "source_commit": sys.argv[2], "version_name": sys.argv[3],
            "version_code": int(sys.argv[4]), "sha256": sys.argv[5], "bytes": apk.stat().st_size}
(apk.parent / "source-and-hashes.json").write_text(json.dumps(metadata, indent=2) + "\n")
print(json.dumps(metadata))
PY
