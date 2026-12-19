# Dex Phone Preview signing handoff

This kit fixes the Android application ID at `dev.arabicgames.phone.preview`. Production signing is pinned to the certificate of Preview 0.5.35. It separates unsigned build permissions from signing permissions. No real signing credentials belong in this kit or the Dex source repository.

## What a Codex builder should be asked to do

> Build an unsigned Dex Phone Preview APK from the current `work/dex-phone` commit recorded in `dex-sync`. Use the approved version name and Android version code. Give me the APK privately and return `source-and-hashes.json`, including the source commit, version code and APK SHA-256. Use a clean build environment with no signing credentials. Do not sign or publish OTA.

Fetch the two branches before starting. In a clean checkout with JDK 17 or later, Android SDK 35, build-tools 35.0.0, and Git, run:

```sh
git clone --single-branch --branch dex-sync \
  https://github.com/Tariq-220/ArabicGamesTranslator.git dex-handoff
bash dex-handoff/preview-signing/build-unsigned.sh \
  /path/to/clean/dex-phone-checkout VERSION VERSION_CODE /path/to/private-output
```

The builder uploads or hands off only the unsigned APK and receipt via a private channel available to the owner. The script uses an isolated Android settings directory and configures the Preview variant with signing disabled. It rejects a dirty tracked source checkout and verifies existing native binaries against the approved source manifest. A source SHA names the revision the builder used. The receipt and owner-approved digest are not a cryptographic build attestation: the APK hash commits to the bytes the owner approves.

## One-time private repository setup

1. As the owner, create a **private** GitHub repository such as `Tariq-220/dex-preview-signing` with default branch `main`. Enable Actions under **Settings → Actions → General**. Keep control of the default branch, repository administration and workflow dispatch with the owner. Builders need access to the Dex source repository only.
2. Copy the contents of this kit's [`private-repo`](private-repo) directory to the root of the private repository, including the hidden `.github` directory. Review the files before committing them. The workflow checks that both the actor and triggering actor are the configured owner and that the selected branch is `main`.
3. In **Settings → Secrets and variables → Actions → Variables**, set repository variable `DEX_SIGNING_OWNER` to the owner's GitHub username and `DEX_PREVIEW_MIN_VERSION_CODE` to the latest issued Preview build number (62 for 0.5.35). Increase the latter after issuing each new Preview. Create environment `dex-preview` under **Settings → Environments** and set its variable `DEX_PREVIEW_KEY_ALIAS` to the existing keystore alias. The owner's browser dispatch is the approval gate. The workflow does not require a plan that supports environment reviewers. If GitHub does not offer environments on the owner's private-repository plan, the owner may remove the sign job's `environment` line and set the same alias and secrets at repository scope in this dedicated owner-only repository.
4. Add the original keystore only after the owner approves storage. Store `DEX_PREVIEW_KEYSTORE_B64`, `DEX_PREVIEW_STORE_PASSWORD`, and, when different, `DEX_PREVIEW_KEY_PASSWORD` in the signing environment. The workflow compares the actual alias certificate to the pinned original Preview certificate before signing. Never use the app repository's secrets to share signing access with builders.

The owner created the [private signing repository](https://github.com/Tariq-220/dex-preview-signing). The active workflow there uses a disposable test key. The [production workflow](https://github.com/Tariq-220/dex-preview-signing/actions/workflows/sign-preview.yml) is installed for owner dispatch, with the original key and environment provisioning pending. The GitHub integration cannot create the environment or write Actions variables; the owner performs those steps in Settings.

### Approved key provisioning from an owner-controlled session

The owner can perform the following on an authorized terminal session with access to the original keystore and authenticated to the private signing repository. Do this only after approving transfer:

```sh
base64 -w0 < "$OWNER_KEYSTORE_PATH" | gh secret set DEX_PREVIEW_KEYSTORE_B64 \
  --repo "$OWNER_PRIVATE_REPO" --env dex-preview
gh secret set DEX_PREVIEW_STORE_PASSWORD --repo "$OWNER_PRIVATE_REPO" --env dex-preview
# Only if the key password is different:
gh secret set DEX_PREVIEW_KEY_PASSWORD --repo "$OWNER_PRIVATE_REPO" --env dex-preview
```

The password commands prompt in the owner session. With repository-scope secrets, omit `--env dex-preview`. Do not print the encoded key or provide secret values in chat. If the source is available only in the existing temporary build environment, authorize a separate migration to the selected private destination first. Do not delete the existing copy until the owner has verified the migration and independent encrypted backup. See [the recovery guide](../PREVIEW-SIGNING.md).

## Owner backup and approved single signing

Create the encrypted backup from the same owner-controlled session that can read the original keystore. Run GPG's interactive passphrase prompt. Transfer only the encrypted file to private storage outside GitHub. This verification decrypts into a pipe and compares with the local keystore without writing any recovered plaintext to disk:

```sh
set -o pipefail
umask 077
export GPG_TTY="$(tty)"
gpg --symmetric --cipher-algo AES256 --s2k-digest-algo SHA512 \
  --output "$BACKUP_FILE" "$OWNER_KEYSTORE_PATH"
gpg --decrypt "$BACKUP_FILE" | cmp -s -- "$OWNER_KEYSTORE_PATH" -
sha256sum "$BACKUP_FILE"
```

Keep the backup passphrase and any keystore unlock password separately in a password manager. Check the ciphertext SHA-256 after uploading it outside GitHub.

The already built candidate is in the [private intake draft](https://github.com/Tariq-220/dex-preview-signing/releases/tag/untagged-401922d80a86f83d2c3c). Dispatch once with version `0.5.36`, version code `63`, source commit `c13456e440c5677bfc6b762bffb28de30e4a4790`, and unsigned SHA-256 `706d3a5b4bdbe00e04f5cee71842f5b4d47f402ae357d50128c41191db9455cd`. The workflow checks the production certificate against Preview 0.5.35 and attaches the output only to the same private draft.

## Where to sign and download

1. In the **private signing repository**, open **Releases → Draft a new release** and use the tag text `preview-signing-intake`. Upload the unsigned APK and save it as a **draft**. Keep the draft and repository private. The draft can hold multiple uniquely versioned candidates.
2. Open **Actions → Sign Dex Phone Preview manually → Run workflow**. Select `main` and enter the four values from the approved receipt: version name, version code, source commit and unsigned SHA-256.
3. The **validate** job requires GitHub contents write permission to enumerate draft releases. Its intake step uses that permission only to download the named APK. Its separate verification step receives no GitHub token or signing secrets and checks the digest, package ID, version, arm64 ABI, debug flag, and absence of a signing block. The **sign** job runs only the private repository's trusted signing scripts and has read permission. It checks the approved certificate and revalidates the signed APK. The **deliver** job has no signing secrets and write permission only in the private signing repository. It attaches the resulting APK to that private draft without publishing it.
4. Take the owner-authenticated **Download APK** link from the workflow run's summary or open the same private draft and select the signed asset. The run also provides a private Actions artifact with the APK, checksum, and signing receipt. Download it while retained.

If the owner later authorizes OTA, use the **exact signed bytes** from the private download. Match SHA-256 against the signing receipt, then attach those bytes to the separate Dex public Preview release. Leave the signing intake draft private. Building or signing again would create a new APK and invalidate the approved download digest.

## Validation scope

The local test built a real unsigned Preview APK, signed it with a disposable RSA test key, and verified the output certificate, package and SHA-256. Wrong digest, version code, certificate and an already signed input were rejected. The templates' shell and YAML structure were checked. The [owner-private GitHub Actions run](https://github.com/Tariq-220/dex-preview-signing/actions/runs/50419684010) passed all three jobs and attached the signed test APK to a private intake draft. The original key was not moved, and no public Release or OTA was published.
