# Dex Phone Preview build and signing

For the executable build script, private signing workflow template, and exact owner controls, use the [isolated signing kit](preview-signing/README.md).

## Known release identity

| Item | Value |
| --- | --- |
| Android application ID | `dev.arabicgames.phone.preview` |
| ABI | `arm64-v8a` |
| Preview signing certificate SHA-256 | `f16efc7c054dae069a124e38929008c6f9c8a535151138f8ba1b945d1e011a45` |
| Manual 0.5.35 source commit | `c13456e440c5677bfc6b762bffb28de30e4a4790` |
| Manual 0.5.35 Android version code | `62` |
| Manual 0.5.35 APK SHA-256 | `b93c07653f83b223779857990ff2d25c1c3ac82c78063c9dc56e59904e87e1a6` |

The public certificate can be independently verified against the [official 0.5.34 Preview APK](https://github.com/Tariq-220/ArabicGamesTranslator/releases/download/phone-v0.5.34-preview/Dex-Phone-0.5.34-Preview-arm64.apk). A correctly signed manual build is a local or private artifact. OTA publication remains a separate owner-authorized operation.

## Build an unsigned Preview candidate

1. Fetch `dex-sync`, read `SYNC.md`, and check out the approved immutable source commit on `work/dex-phone`.
2. Use the repository's Gradle wrapper and Android SDK 35 build tools. Restore the arm64 native inputs using the verified setup in `.github/workflows/mobile-preview.yml` at the approved source revision.
3. Build the phone Debug variant with the Preview application ID suffix `.preview`, Preview label, verified version name and version code, and no signing config. Do not build with a personal memory asset for the general Preview variant.

A standalone Gradle init script can set the selected version and Preview variant without editing application sources:

```groovy
beforeProject { p ->
    if (p.path == ':phone') {
        p.plugins.withId('com.android.application') {
            p.androidComponents.finalizeDsl { dsl ->
                dsl.defaultConfig.versionName = System.getenv('DEX_PREVIEW_VERSION')
                dsl.defaultConfig.versionCode = Integer.parseInt(System.getenv('DEX_PREVIEW_VERSION_CODE'))
                dsl.buildTypes.debug.applicationIdSuffix = '.preview'
                dsl.buildTypes.debug.signingConfig = null
                dsl.sourceSets.debug.manifest.srcFile System.getenv('DEX_PREVIEW_MANIFEST')
            }
        }
    }
}
```

Use a minimal debug manifest with an application label override:

```xml
<manifest xmlns:android="http://schemas.android.com/apk/res/android"
          xmlns:tools="http://schemas.android.com/tools">
  <application android:label="Dex Preview" tools:replace="android:label"/>
</manifest>
```

Pass the three environment values and the absolute init-script path to the build:

```sh
./gradlew -I "$DEX_PREVIEW_INIT_SCRIPT" :phone:assembleDebug
```

Run from the `android` directory. Record the SHA-256 of the unsigned output as well as its commit and Android version code. The existing 0.5.35 APK was already built and verified. This unsigned workflow is for future builds.

## Owner-operated cloud signing

Use a dedicated **private GitHub repository** owned by the user. GitHub Actions runs in the cloud; the owner manually dispatches the protected signing workflow with the approved commit and build number. Keep write access to this repository restricted to the owner and explicitly authorized operators. A Codex account can prepare a commit in the source repository and send its SHA for approval without having repository write access to the signer.

- Enable GitHub Actions and use the minimum workflow token permission, normally `contents: read`.
- Set up a `dex-preview` GitHub Environment. Keep `DEX_PREVIEW_KEYSTORE_B64`, `DEX_PREVIEW_STORE_PASSWORD`, and any separate `DEX_PREVIEW_KEY_PASSWORD` as environment secrets. Keep the alias as `DEX_PREVIEW_KEY_ALIAS`, under the same access boundary. Base64 is transport encoding. The environment is the secret store.
- Put an owner-only `workflow_dispatch` signing workflow on the signing repository's default branch. The manual dispatch is the approval step. Limit access to workflow changes and dispatch; anyone able to modify the workflow or run arbitrary code with these secrets can extract them.
- Build the unsigned APK in a job with no signing secrets or import a previously approved unsigned artifact. The signing job verifies its commit/provenance, expected digest and package metadata. It runs only trusted, pinned tooling and consumes the APK as data.
- Materialize secrets in a restricted runner temporary directory with `umask 077`. Pass secret files to the signing CLI using `file:` and keep shell tracing off. Upload only the verified signed APK and its checksum as private workflow artifacts. Clean up plaintext on runner exit.

Once the signing job has resolved the secret-file paths:

```sh
"$ZIPALIGN" -P 16 -f 4 "$UNSIGNED_APK" "$ALIGNED_APK"
"$APKSIGNER" sign --ks "$KEYSTORE_FILE" --ks-key-alias "$KEY_ALIAS" \
  --ks-pass "file:$STORE_PASSWORD_FILE" --key-pass "file:$KEY_PASSWORD_FILE" \
  --out "$SIGNED_APK" "$ALIGNED_APK"
"$APKSIGNER" verify --print-certs "$SIGNED_APK"
"$AAPT2" dump badging "$SIGNED_APK"
sha256sum "$SIGNED_APK"
```

Compare the output certificate to the fingerprint above and verify the expected application ID and version code before delivering. The signer repository should have no release or OTA publishing step. The [owner repository](https://github.com/Tariq-220/dex-preview-signing) is private and the [disposable-key hosted test](https://github.com/Tariq-220/dex-preview-signing/actions/runs/50419684010) succeeded. The [production workflow](https://github.com/Tariq-220/dex-preview-signing/actions/workflows/sign-preview.yml) is installed for owner dispatch. It has not been run. Original-key provisioning remains pending in the owner-controlled terminal.

## Independent encrypted backup

Create the backup in a separate owner-dispatched job after provisioning. Supply a fresh, randomly generated backup passphrase as an environment secret (`DEX_PREVIEW_BACKUP_PASSPHRASE`). Record that passphrase somewhere under the owner's control, separate from the backup and independent of GitHub recovery.

The job should create a plaintext recovery archive only inside its restricted temporary directory. Include the keystore, alias, and any unlock material required to restore it. Encrypt it before upload:

```sh
gpg --batch --pinentry-mode loopback --yes --symmetric \
  --cipher-algo AES256 --s2k-mode 3 --s2k-digest-algo SHA512 \
  --passphrase-file "$BACKUP_PASSPHRASE_FILE" \
  --output dex-preview-keystore-backup.tar.gpg "$TEMP_RECOVERY_ARCHIVE"
```

Upload only the encrypted backup and its checksum. Download them into an independently controlled private cloud location that survives expiration of Actions artifacts. In a restricted recovery session, decrypt a copy and confirm the recovered keystore matches the published Preview certificate. Secret values and plaintext backups remain outside chat, Git, release assets, and build logs.
