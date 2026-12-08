# Dex project handoff

Updated: 2026-12-06. This file is the starting point for the next Codex account. It describes the checked-in GitHub project and separately calls out another local worktree that has uncommitted changes.

## Project and goal

This repository is the ArabicGamesTranslator fork, branded **Dex**. It translates visible game text into Arabic in real time across Windows, Android phone, and supported TV clients. Windows can read Xbox Remote Play and desktop capture; Android can capture/display or act as a reader/paired device. It supports configurable reading regions/cards, translation providers and local engines, and subtitle output to overlays or paired screens.

The fork is based on `sefflex/GameTranslator` and carries its AGPL-3.0-only license and upstream notices. Model files, native libraries, and other bundled components may carry separate licenses; preserve `NOTICE`, third-party notices, and component license files.

## Which source to open

Repository: <https://github.com/Tariq-220/ArabicGamesTranslator>

For the handoff documents and the attached 46-file archive, use branch **`handoff-2026-12-06`**. The user has now specified the desired code baseline for continuation: Windows **0.5.32** at commit `a2b29db7d2a819d44c6c22f150bd845253563e4e`, branch [`windows-093-build`](https://github.com/Tariq-220/ArabicGamesTranslator/tree/windows-093-build); that tree declares Phone 0.5.7 and TV 0.4.17. The newer Windows 0.5.33 / Phone 0.5.8 handoff tree is reference material only and is **not** the requested starting baseline. Do not start implementation work until the user has first received an inspection report and gives the next instruction.

**Do not start from `main` expecting the latest work.** At handoff, `main` was clean at `ba77c985147318cf39a2555afe0584533be0aa75` and still says version 0.4.34. The selected 0.5.32 baseline is a feature branch, not main. The 0.5.33 handoff tree is newer but the user explicitly chose 0.5.32 as the starting point. Recent fixes remain on feature branches; they have not been merged to `main` or made the stable updater channel. Windows 0.5.32 and 0.5.33 packages are prereleases.

Clone and select the handoff branch:

```sh
git clone https://github.com/Tariq-220/ArabicGamesTranslator.git
cd ArabicGamesTranslator
git switch handoff-2026-12-06
git status --short --branch
```

The first action for the new account is inspection only: read this file, review the handoff branch and the 46-file ZIP, inspect the 0.5.32 branch/tree, then report findings and wait for the user's direction. Do not start implementation, build, or publish during that review. Once implementation is authorized, create the work branch from `origin/windows-093-build` (the 0.5.32 baseline), not from `handoff-2026-12-06` or 0.5.33:

```sh
git fetch origin windows-093-build
# Only after the user authorizes a code change:
git switch --create work/<task-name> origin/windows-093-build
```

Do not reset or force-push delivery branches. Keep settings, keys, user data, and local model weights out of source control.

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
- Windows prereleases **0.5.31** and **0.5.32** also exist: 0.5.31 has update and full-install assets, 0.5.32 has an update asset, and 0.5.33 is the newer update-only candidate. All three use `dex-downloads-*` tags and are marked prerelease; the older direct links are in `DOWNLOADS.md`.
- GitHub release-page display can differ by account: the authenticated owner view showed `test-windows-0.5.30` as a draft test release, while the public `/releases/latest` endpoint returned `v0.5.23` on 2026-12-06. That does not indicate that the newer prereleases do not exist. Phone 0.5.8 and TV 0.4.17 are direct downloads from refs rather than Releases entries.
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

The workspace also contains `/workspace/work/GameTranslator`, a **different GitLab clone** (`https://gitlab.com/sefflex/GameTranslator.git`, based at `v1.5.1`). It has **28 modified tracked files and 18 new untracked files** (Arabic release packaging/workflow, translation/pipeline changes, UI and tests). A portable snapshot is attached to this handoff branch: [download the 46-file ZIP](https://raw.githubusercontent.com/Tariq-220/ArabicGamesTranslator/handoff-2026-12-06/handoff-assets/GameTranslator-46-files-handoff-2026-12-08.zip), SHA-256 `af569235592f030227d33e60590ed238971f8fe738a251a16e7744eb119d3cca`. The ZIP includes the base commit, file manifest, all 46 file contents, and a tracked-diff patch. It is not merged into the GitHub app source. Restore only against the exact base commit described inside the ZIP, and review it before committing. Do not discard, reset, clean, or push the separate GitLab worktree to upstream. The original working tree remains untouched.

The GitHub repo itself was clean on the source branch before this documentation change. Main and existing feature/download refs were not rewritten. No API keys/passwords were added to this file.

## Conversation-derived requirements and decisions

### Scope and limits of this reconstruction

The items below are reconstructed from the Codex conversation history visible in the current task context, plus repository files and delivery records. “Confirmed request” means the user explicitly asked for it; it does **not** mean implementation is complete. “Verified” means code/CI/release evidence was available. I cannot search private conversations in other ChatGPT/Codex accounts or sessions that were not included in this context. Where that prevents confirmation, this handoff says so rather than guessing.

### Explicit user requirements

| Requirement from the conversation | What is established now |
|---|---|
| Improve dialogue translation speed and reliability; the user remembers it working faster in an earlier release. Avoid dialogue delay and missing translations. | Repeated, high-priority request. Current Android/Windows changes have CI evidence but no live latency or end-to-end device proof. This is the next engineering investigation. |
| Do not let phone bubbles/phone notifications steal map, dialogue, or right-side game notification text. Read large/wrapped phone bubbles while walking, in cars, and on motorcycles; avoid missed/partial reads and source duplication. | Repeated, explicit request; reports include “some parts not accepted”, “belongs to another card”, intermittent reads and large bubbles not read. Ownership and recovery fixes exist, but the user has not confirmed these scenes fixed. |
| Read map descriptions and text even when icons/labels are not recognized; preserve yellow/red/green mission icon recognition where possible. Avoid rejecting all text because a map heading/icon was missed. | Explicit request. Some code path improvements are recorded, but full map coverage/icon recognition is unverified on the game. |
| Make map/read rectangles match the user-drawn rectangle. Keep size, position, font, alignment, opacity, and line spacing controllable without large jumps or hidden size steps. | Explicit request across Windows, Android, and TV. TV 0.4.17 has CI evidence for one-step sizing and actual line spacing; physical output is unverified. |
| Keep dialogue, map, phone, motorcycle phone, button instructions, and notifications as independently configurable reading cards. Do not let one card overwrite or disqualify another. Read all visible controller-button instructions and allow alignment adjustments. | Explicit request. Some reader ownership work is in the branch; all button prompts and platform card combinations remain to be checked on device. |
| Notifications should use the established dark/translucent Windows styling, readable contrast, correct crop and sender, and should not appear as giant/white/center-screen phone bubbles. Do not duplicate dialogue or leave stale bubbles after the source disappears. | Explicit and repeated. Recent visual checks cover selected colors/contrast; physical placement, clipping, unusual sender text, and bubble expiry remain open. |
| Android layout should follow the approved Windows settings/style: one stable preview at the top, select/edit cards below, workable drag/resize controls, fewer confusing legacy options, clear source/engine/translation readiness and read counts. Keep the live broadcast area uncluttered. | Explicit requests. Latest phone CI is not a full usability/device parity test; treat remaining layout/preview reports as open until user checks it. |
| Remote Play recording was requested with audio and replay/save-last options for 30 seconds, 1 minute, or 2 minutes and 1080p/4K quality; fix reversed orientation, choppy video and unclear/choppy audio. | Feature and quality requirements were explicit. Current conversation reports only a short, vertically flipped/choppy clip and poor audio; completeness and audio recording are not established. |
| Improve TV pairing using a screen-specific code entered in the phone app, while retaining the old repair method/buttons. Raise important repair controls and balance the layout. | Same-network code pairing was accepted as the immediate scope. Independent router/internet pairing was explicitly deferred because it needs a relay service. Do not remove legacy repair flow. |
| Use the provided Dex icon, app name `Dex`, and download-page title `Dex | ترجمة مباشرة للألعاب`. Apply the approved Windows default settings to all apps, including public defaults, without embedding service keys/account data. | Explicit. Logo assets and baseline config are in the repository. Do not copy a user's actual keys or machine-specific account values. |
| Simplify the Windows options and improve spacing/layout without removing controls that affect behavior. Preserve existing settings and avoid regressions. | Explicit. The current update/CI includes a simplified setup/editor work, not a user-approved full redesign of every panel. |
| Prepare clear full-platform/versioned downloads, but distinguish update-only from full install and prerelease from stable. | User explicitly requested a complete release package in earlier turns. Current Windows 0.5.33 artifact is update-only prerelease; phone/TV APKs are separate. No new full-install bundle is established by this handoff. |
| Examine the proposed Lughatuna pack/site as a possible GTA language pack before importing it. | The uploaded ZIP is a valid archive containing one opaque `LGP1` file. Game, language, and claimed ~400k entry count were not verified; direct import is unsupported. The inspected site pages did not establish GTA identity/count, and no data reuse license was found. Do not add/re-distribute it without a documented format and permission. Inspection record was at `/workspace/output/Lughatuna-Pack-Inspection.json`, outside this repo. |

### Confirmed workflow and product preferences

- The user is frustrated by repeated “fix one thing, break another” cycles and explicitly asks to avoid regressions, repeated work, and wasted time/usage. Choose the smallest evidence-based change; do not broaden a repair into unrelated feature work.
- Keep progress updates concrete. Explain what was changed, what was tested, what was not tested, and what is still open. The user values receiving an actual usable build/link, but does not want something called fixed just because it compiles or passes a mock.
- Compare actual before/after behavior and preserve Windows-approved settings/style across Android and TV. Keep all card dimensions and values genuinely adjustable; do not fake a slider or quantize values behind its displayed value.
- Prefer targeted regression checks for the affected pipeline plus enough surrounding checks to protect other cards. Avoid repeated full rebuilds/model downloads when a low-cost focused check is sufficient. No API-key or model-service increase should be introduced without explaining the cost.
- When the user says “wait until we inspect it together”, do not prematurely publish or mark the design accepted. Later requests to prepare a candidate do not automatically mean that the stable updater channel can be changed.
- The user approved same-LAN screen-code pairing while preserving the repair path, and explicitly deferred separate-network pairing. This decision remains current unless changed by the user.
- Do not use bright white translation/notification backgrounds. Match the approved dark, translucent Windows presentation and user-supplied visual reference.
- Use Arabic for user-facing communication. Keep explanations short, direct, and specific; avoid asking the user to repeat details already in this file.

### Troubleshooting history confirmed by the conversation

- `QuotaExceeded` appeared in the UI. The user tried a new API account and initially saw the same problem, then later said it worked. There is no confirmed code fix or verified root cause. Treat any recurrence as a provider/account response and request redacted usage/error evidence, never a key.
- Android sometimes showed `Ready` and a moving picture while translation preview stayed empty; the read counter changed but dialogue text/translation did not. The user explicitly confirmed DeepL was selected and only the count changed. Do not equate camera/frame activity or “Ready” with a successful OCR/translation result.
- A phone comparison log showed two sample dialogue rows around `125 ms OCR + 1018 ms translation = 1143 ms total` and `192 ms OCR + 752 ms translation = 944 ms total`. These are samples from the supplied log, not a representative benchmark. The next diagnosis should timestamp capture, OCR candidate, acceptance/ownership, provider queue/request/response, and render separately.
- Phone bubbles have intermittently appeared on the map or in lower-right notifications, or been reported as owned by another card. Longer bubbles, line wraps, punctuation and name text were implicated by user observation; do not assume the speaker name is the only issue.
- Translation/dialogue duplication and flicker was reported when only punctuation/glyphs differed. Existing identity/replay fixes are in the source history, but residual visual flicker was still reported later; reproduce before claiming it solved.
- TV font controls previously jumped from 25 to 18 without usable steps and line spacing between two lines was too large. 0.4.17 adds per-step size and separate real line spacing; verify on-screen after install.
- The user saw an Edge pointer centered in the Xbox game while Remote Play was attached; it disappeared when Remote Play disconnected or Xbox Home was opened, and the controller was attached to Xbox. This was reported across Windows and phone app sessions; no confirmed cause or fix is recorded.
- A friend's Windows update reportedly appeared to revert to an older version despite having the older build installed. The friend had moved downloads from C: to D: after C: filled. The user also reported their own 0.5.30 working. No evidence established drive selection as the cause. If revisited, inspect install path, updater channel/version, duplicate app folders and package metadata before recommending deletion.
- Earlier candidate updates were associated with overly bright backgrounds, misaligned/oversized regions, cramped settings, duplicate previews/cards, and regression in dialogue/map/notification handling. User repeatedly said to preserve working behavior and review screenshots with them.

### Conversation attachments that do not transfer through Git clone

The visible conversation included `comparison-phone.jsonl`, `VID-20261204-WA0036.mp4`, `video_20261204_202351.mp4`, `ArabicGames-GTA6-Layout2.json`, and `logo.zip`, plus game/TV screenshots. These are not tracked in this repository. The approved logo and current reading-layout defaults have copies in source, but the original comparison/video/layout files may need to be reattached by the user if a later task depends on their exact contents. Never commit raw gameplay/session logs or videos by default.

### Last actual pause and next step

The latest code deliveries were Windows 0.5.33, Phone 0.5.8, and TV 0.4.17, with no latest physical-device confirmation recorded. The user has since clarified the transition order: **first inspect the repository, branches, 0.5.32 baseline, and 46-file ZIP; make no code changes or builds and report findings; then wait for the user's direction.** When implementation is authorized, start from Windows 0.5.32 commit `a2b29db7d2a819d44c6c22f150bd845253563e4e` (`windows-093-build`), not 0.5.33. The Android dialogue latency investigation remains an important later item, but is not the first action before this review.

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
