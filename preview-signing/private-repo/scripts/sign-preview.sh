#!/usr/bin/env bash
set -euo pipefail
umask 077

if [[ $# != 5 ]]; then
  echo 'Usage: sign-preview.sh APK VERSION CODE UNSIGNED_SHA256 OUTPUT' >&2
  exit 2
fi
apk=$1 version=$2 code=$3 unsigned_sha=$4 output=$5
scripts=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
: "${BUILD_TOOLS:?Set BUILD_TOOLS to the pinned Android build-tools directory}"
: "${DEX_SIGNING_KEYSTORE:?Missing keystore file}"
: "${DEX_SIGNING_ALIAS:?Missing key alias}"
: "${DEX_STORE_PASSWORD_FILE:?Missing store password file}"
: "${DEX_KEY_PASSWORD_FILE:?Missing key password file}"
: "${DEX_EXPECTED_CERT_SHA256:?Missing expected certificate hash}"
test ! -e "$output"

python3 "$scripts/verify-preview.py" "$apk" "$version" "$code" "$unsigned_sha" \
  --aapt2 "$BUILD_TOOLS/aapt2" --unsigned

work=$(mktemp -d)
trap 'rm -rf -- "$work"' EXIT
cert=$(LC_ALL=C keytool -list -v -keystore "$DEX_SIGNING_KEYSTORE" \
  -alias "$DEX_SIGNING_ALIAS" -storepass:file "$DEX_STORE_PASSWORD_FILE" |
  awk '$1=="SHA256:" {gsub(/:/,"",$2); print tolower($2)}')
if [[ "$cert" != "$DEX_EXPECTED_CERT_SHA256" ]]; then
  echo 'Keystore alias certificate does not match the approved Preview certificate.' >&2
  exit 1
fi

"$BUILD_TOOLS/zipalign" -P 16 -f 4 "$apk" "$work/aligned.apk"
"$BUILD_TOOLS/apksigner" sign --ks "$DEX_SIGNING_KEYSTORE" --ks-key-alias "$DEX_SIGNING_ALIAS" \
  --ks-pass "file:$DEX_STORE_PASSWORD_FILE" --key-pass "file:$DEX_KEY_PASSWORD_FILE" \
  --v4-signing-enabled false --out "$work/signed.apk" "$work/aligned.apk"

signed_cert=$("$BUILD_TOOLS/apksigner" verify --print-certs "$work/signed.apk" |
  awk '/certificate SHA-256 digest:/ {print $NF}')
test "$signed_cert" = "$DEX_EXPECTED_CERT_SHA256"
"$BUILD_TOOLS/zipalign" -c -P 16 4 "$work/signed.apk"
signed_sha=$(sha256sum "$work/signed.apk" | awk '{print $1}')
python3 "$scripts/verify-preview.py" "$work/signed.apk" "$version" "$code" "$signed_sha" \
  --aapt2 "$BUILD_TOOLS/aapt2"
cp --no-clobber "$work/signed.apk" "$output"
printf '%s  %s\n' "$signed_sha" "$(basename -- "$output")" > "${output}.sha256"
