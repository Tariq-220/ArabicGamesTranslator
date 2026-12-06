# Dex project handoff

Updated: 2026-12-06. This file is the starting point for the next Codex account. It describes the checked-in GitHub project and separately calls out another local worktree that has uncommitted changes.

## Project and goal

This repository is the ArabicGamesTranslator fork, branded **Dex**. It translates visible game text into Arabic in real time across Windows, Android phone, and supported TV clients. Windows can read Xbox Remote Play and desktop capture; Android can capture/display or act as a reader/paired device. It supports configurable reading regions/cards, translation providers and local engines, and subtitle output to overlays or paired screens.

The fork is based on `sefflex/GameTranslator` and carries its AGPL-3.0-only license and upstream notices. Model files, native libraries, and other bundled components may carry separate licenses; preserve `NOTICE`, third-party notices, and component license files.

## Which source to open

Repository: <https://github.com/Tariq-220/ArabicGamesTranslator>

For the latest assembled development state, use branch **`handoff-2026-12-06`** (created from the verified phone 0.5.8 worktree at `17173eb1100cd356a615b947fdfbf91d8198656b`). The pre-existing source branch remains `phone-094-build` / local `fix/phone-layout-094`; this handoff does not merge or rewrite any feature branch. Windows changes are also on `windows-094-build` at `ff40dabb6035b03181119ec89649a360f1284eb3`; TV 0.4.17 is on `tv-092-build` at `cb927e772038a9241039ba3db8317a53cf10bbc6`.

**Do not start from `main` expecting the latest work.** At handoff, `main` was clean at `ba77c985147318cf39a2555afe0584533be0aa75` and still says version 0.4.34. Current candidate source declares Windows 0.5.33, Phone 0.5.8, and TV 0.4.17 in `release/version.json`. Recent fixes intentionally remain on feature branches; they have not been merged to `main` or made the stable updater channel. The Windows 0.5.33 update is a prerelease, not a full installer.

Clone and select the handoff branch:

```sh
git clone https://github.com/Tariq-220/ArabicGamesTranslator.git
cd ArabicGamesTranslator
git switch handoff-2026-12-06
git status --short --branch
```

To continue on a new task, branch from `handoff-2026-12-06`; do not reset or force-push the delivery branches. Keep settings, keys, user data, and local model weights out of source control.

## Architecture

- `windows/src/GameTranslator.App`: Windows WPF UI, overlays, desktop capture, setup, and user-facing controls.
- `windows/src/GameTranslator.Core`: OCR/reading pipeline, region/card ownership, text qualification, subtitle flow, game packs, and core models.
- `windows/src/GameTranslator.Shell`: application orchestration and platform/source contracts.
- `windows/src/GameTranslator.Translation`: translation providers, local bridge, profiles, update client, and comparison/diagnostic logging.
- `windows/tests`: .NET unit and integration test projects for Core, Shell, and Translation.
- `android/common`: shared pairing, subtitle session/gating/lease, and Arabic pack logic.
- `android/phone`: Android phone UI, capture/reading, overlay/preview, translation, and native model/runtime integration.
- `android/tv`: Android TV receiving/display app, pairing, font controls, and subtitle rendering.
- `tv/webos`, `tv/tizen`: separate webOS and Tizen TV clients/package scripts. These have device-specific limits and are not equivalent to Android TV.
- `local-engine`: Windows local translation runtime and launch/package support. `release`, `installer`, and `scripts` build, package, repair, validate, and distribute releases.
- `design`: Dex artwork and shared design assets; `community` and `guide` support reviewed corrections and user-facing documentation.

The general flow is source/capture → selected OCR reading regions → per-frame/card ownership and duplicate/recovery gates → translation engine → subtitle/card rendering or paired-screen transport. Phone/dialogue/map/notification readers must remain isolated by their selected card/region, with stale results rejected when ownership changes. Windows is the reference for approved default card settings and subtitle styling; port those deliberately and keep platform-specific limits visible.

## Current releases and what has actually been verified

- **Windows 0.5.33 update**: [download](https://github.com/Tariq-220/ArabicGamesTranslator/releases/download/dex-downloads-0.5.33/Dex-Windows-0.5.33-Update.zip). The immutable prerelease contains an update package only; it preserves existing user settings. CI run `47584501331` passed 1,193 tests and 10 UI previews. Source `ff40dab`. It is not a clean-install bundle and was not physically tested on the user's Xbox/TV.
- **Android Phone 0.5.8**: [APK](https://raw.githubusercontent.com/Tariq-220/ArabicGamesTranslator/94170b1a35d26c189b83e6c838e18e5dc9be2f38/Dex-Android-0.5.8-arm64.apk). CI run `47584815718` passed 196 tests/build checks. Source `17173eb`. Not physically tested on the user's phone/TV or with a live DeepL account.
- **Android TV 0.4.17**: [APK](https://raw.githubusercontent.com/Tariq-220/ArabicGamesTranslator/dex-tv-0.4.17-download/Dex-TV-0.4.17.apk). CI run `47543164953` passed 46 tests/build checks for one-step font sizing and line-spacing controls. Not tested on the physical TV.
- `DOWNLOADS.md` records these links and SHA-256 digests. The phone/TV APKs are stored on download refs; they are separate from the Windows release asset.
- No claim of end-to-end reliability, translation quality, real-device cursor behavior, actual latency, or successful cross-network pairing follows from unit tests or preview screenshots. CI previews are not hardware tests.

## Delivered work represented in the current source

These are source/CI results, not claims that every user symptom is solved on hardware:

- Windows reading improvements retain dialogue OCR continuity across changing/wrapped lines and reject stale results after card/source ownership changes. The Windows card setup was simplified and the reading editor/notification size and contrast have focused checks.
- Phone work stabilizes card editing and preview state, dialogue recovery, notification scale/tint, and region/card state. The 0.5.8 build and test suite pass.
- TV work makes remote font-size adjustment move in one-step increments without the old jumps and adds real adjustable multiline line spacing. The Windows-matched starting size and saved preferences are retained.
- The current tree also contains earlier map/phone ownership, pairing, notifications, translation/session, native runtime, installation, branding, and updater work. Inspect commit history and the focused test/workflow files before modifying those paths.
- Dex name/icon assets and the approved settings baseline are checked in. Never copy a live API key or account setting as part of the shared defaults.

## Known open issues and user reports

Treat the following as open until a reproduced test and user confirmation says otherwise:

1. **Dialogue delay / phone dialogue not translating reliably.** The user observed Android counters advancing while dialogue text/translation was missing or late; only a couple of sample dialogues appeared after roughly 0.9–1.1 seconds in an earlier comparison log. DeepL was selected. No live provider latency benchmark or current device reproduction confirms the problem is fixed. Separate OCR delay from provider/network latency in logs.
2. **Map text, icons, and card ownership.** Map descriptions and some map strings/icons are intermittently missed or rejected as belonging to another card; phone bubbles and lower-right notifications have at times been routed into map/card areas. Recent Windows ownership/recovery fixes are not proof every map layout or icon works. Preserve text fallback when an icon/heading is not recognized, while maintaining strict ownership for confirmed phone messages.
3. **Large phone bubbles and mobile messages while walking/driving/on a motorcycle.** OCR detection has been inconsistent, with partial acceptance, false ownership, duplicates, or reading only small bubbles. The latest phone tests are synthetic; verify large and wrapped bubbles on-device and prevent one phone source/card from running as phone/motorcycle variants simultaneously unless intended.
4. **Notifications.** Sender-name detection sometimes stalls; truncation/cropping, overlap, low contrast, center-screen bubbles, duplicate notification/dialogue rendering, and recognition of unusual names/punctuation have all been reported. 0.5.8/0.5.33 include targeted visual and ownership changes, but require real-game validation.
5. **Phone preview and controls.** Earlier reports included preview cards jumping, duplicate cards, difficulty dragging/editing, inconsistent text sizing, white backgrounds, and mobile UI crowding/overlap. Latest CI validates targeted fixes only; compare all card types with Windows defaults and check the live paired display.
6. **Xbox Remote Play cursor.** The user reported an Edge pointer moving to the center of the game image while Remote Play is attached; it disappears when disconnecting or returning to Xbox Home. The Xbox controller is connected to the console. No confirmed fix is recorded here; investigate pointer capture/focus without changing console input behavior blindly.
7. **Video capture.** User-reported capture worked but had a short/choppy clip, vertically flipped dimensions, and unclear/choppy audio. Recording with audio and selectable 30 seconds/1 minute/2 minutes/quality was requested earlier. Do not mark recording as complete until frame orientation, dimensions, cadence, and audio are verified.
8. **Pairing across networks.** A screen-specific code on the same local network was accepted as the current direction, with the old repair path kept. Pairing across independent routers/internet connections was deferred because no relay service exists. Do not claim remote cross-network pairing works.
9. **DeepL quota.** `QuotaExceeded` appeared even after the user created a new API account; the user later reported it was working. This is not evidence of a code fix. Do not store or request a key in GitHub/docs/log exports; ask for redacted provider usage/error evidence if it returns.
10. **Physical test gap.** Android phone, Google/Android TV, Xbox Remote Play, notification placement, video audio, and actual conversation speed need tests on the user's hardware. Keep the stable update channel separate until those results are reviewed.

## Important history: other dirty local repository

The workspace also contains `/workspace/work/GameTranslator`, a **different GitLab clone** (`https://gitlab.com/sefflex/GameTranslator.git`, based at `v1.5.1`). At handoff it has **28 modified tracked files and 18 untracked files** (Arabic release packaging/workflow, translation/pipeline changes, UI and tests). It is not the GitHub fork above. It was inspected read-only and left untouched. These edits are **not saved in the GitHub repository**, are not part of branch `handoff-2026-12-06`, and cannot be recovered by cloning this GitHub branch. Do not discard, reset, clean, or push that work to upstream. If those files are intended for Dex, review them separately, scan them for secrets, then selectively port/commit to a new branch in the correct repository. This caveat is deliberately explicit so nobody mistakes the handoff branch for containing that separate worktree.

The GitHub repo itself was clean on the source branch before this documentation change. Main and existing feature/download refs were not rewritten. No API keys/passwords were added to this file.

## Prior failures, attempted fixes, and technical decisions

- Several updates fixed one OCR/card type while making another worse. The recurring failure mode was shared screen-wide OCR or weak region ownership: phone/dialogue/notification/map candidates competed for the same text, stale results reappeared, or a missing icon/heading caused useful text to be rejected. Changes should use narrow ownership gates, reject stale responses, and keep fallback text reading where safe. Avoid broad OCR rectangles that swallow neighboring cards.
- Dialogue delays were repeatedly attributed to translation, but logs showed OCR and engine time are separate and DeepL can be network/quota-bound. Measure the stages independently before changing queueing, polling, or timeouts; do not increase API usage to hide OCR churn.
- `QuotaExceeded` is a provider/account limit signal, not a translation-language bug by itself. A second key showing the same error does not identify the root cause. Keep provider errors in diagnostics without exposing credentials.
- The TV size jump came from a coarse/hidden size mapping. The chosen fix was one-step adjustment from the actually rendered size plus independent line spacing; do not reintroduce hidden quantization.
- Separate platform APKs/versions are intentional: phone and TV use different packages and update paths. Keep Windows update-only and full install artifacts distinct, and keep experimental prereleases out of the stable updater channel.
- Pairing approvals are device/source-bound and stale requests must be canceled when a new source is selected. Same-LAN code pairing is in scope; cross-network relay is deferred.
- Tests and screenshot previews establish behavior for fixtures/controlled environments only. Hardware confirmation is required for capture/display/remote-control claims.

## Priority plan

1. Reproduce Android dialogue failure from a fresh game session; export a redacted JSONL trace including capture/read/accept/ownership/translate/render timestamps and compare with Windows on the same scene. Do not include API keys.
2. Fix only the evidenced dialogue OCR/translation stage; add focused regression fixtures for moving/wrapped dialogue, target/objective text appearing simultaneously, card ownership, and duplicate replays. Confirm no extra provider calls.
3. Validate phone bubbles, map text/icons, and notifications separately on device. Use representative phone, motorcycle, driving, map, and notification scenes; record false accepts/rejections and card positions. Preserve one source of truth for ownership.
4. Check TV typography/background and all saved per-card scaling/spacing on the physical screen; verify settings survive reopen and phone/Windows previews match the actual output.
5. Reproduce the Xbox cursor and video orientation/audio issues as separate work items; do not bundle speculative input/capture changes into OCR fixes.
6. Only after user device confirmation, prepare a new immutable full Windows/phone/TV delivery and decide with the user whether to merge/promote it. Keep the existing stable channel intact until then.
7. Review and reconcile `/workspace/work/GameTranslator` only if the user confirms those separate upstream changes belong in this Dex handoff.

## Build and validation

Required toolchains: .NET SDK 10 for Windows projects, JDK 17 and Android SDK/NDK/CMake for Android projects, Python 3.12 for packaging scripts, and Windows for WPF UI previews and installer validation. Android release packaging also needs the checked-in source plus the verified native libraries staged by the CI workflow; do not rebuild/download large model weights for routine UI changes.

Windows focused tests (run on a machine with .NET 10):

```powershell
dotnet test windows/tests/GameTranslator.Core.Tests/GameTranslator.Core.Tests.csproj -c Release
dotnet test windows/tests/GameTranslator.Translation.Tests/GameTranslator.Translation.Tests.csproj -c Release
dotnet test windows/tests/GameTranslator.Shell.Tests/GameTranslator.Shell.Tests.csproj -c Release
dotnet publish windows/src/GameTranslator.App/GameTranslator.App.csproj -c Release -r win-x64 --self-contained true -o publish -p:EnableWindowsTargeting=true
```

Phone and TV unit/build commands (from `android/`, JDK 17 + Android SDK installed):

```sh
bash gradlew :phone:testDebugUnitTest :phone:assembleRelease --console=plain
bash gradlew :tv:testDebugUnitTest :tv:assembleRelease --console=plain
```

For release CI, inspect `.github/workflows/phone094.yml`: it restores previously verified native libraries from the pinned APK, checks their hashes, then runs phone tests/build. The TV and Windows 094 workflows similarly show their exact CI tests and packaging checks. For the full manual release flow, read `.github/workflows/arabic-release.yml`; it has explicit preview/publish controls and requires reviewing the generated draft. Packaging helpers live under `release/`, `installer/`, and `scripts/`. Read the corresponding workflow before invoking deployment or release commands.

The documentation handoff task did not run application tests or rebuild packages; only repository state, source/docs, existing CI manifests, published metadata, and GitHub refs were inspected. Old download instructions and 0.5.23 release notes were preserved under `docs/archive/`. For the current candidate, the CI run IDs above are the verification record.

## Development agreements

- Preserve approved Windows defaults across clients; approved Dex logo/name and public-download title are `Dex | ترجمة مباشرة للألعاب`. Do not reset user settings during updates.
- Favor narrow, low-cost fixes and reuse OCR/translation results when safe. Report expected API/model/download cost before a change that materially increases it. Do not add features when the request is to repair existing behavior.
- Keep card/region ownership, coordinates, font size, scaling, background opacity, and line spacing independent and user-adjustable at useful precision. Never silently quantize slider values or let one card overwrite another.
- Use the same dark, translucent visual style as the approved Windows notification/subtitle design; avoid glaring white backgrounds. Keep text readable and avoid duplicate preview surfaces or crowded controls.
- Treat the Windows app as the reference configuration, not proof that Android/TV have parity. Check every affected card type and platform; distinguish CI evidence from physical-device results.
- Preserve all previous behavior unless a specific regression is understood and covered. Review the diff before editing, make a focused change, run only relevant tests, inspect `git diff --check`, and never overwrite/reset another dirty worktree.
- Keep stable updater, prerelease delivery, and user-selected release channel distinct. Use new branches and immutable versioned assets; do not force-push or silently merge feature branches.
- Never commit API keys, passwords, signing keys, personal logs, or user config. CI must use scoped repository/environment secrets or the built-in GitHub token, and logs must redact provider credentials.
- Retain upstream copyright/license notices and bundled component licenses.
- Communicate in Arabic, be explicit about what is verified versus pending, and do not call a fix complete until the user's affected scenario is confirmed.
