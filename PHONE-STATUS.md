# Dex Phone development checkpoint — 2026-12-19

Source: `work/dex-phone` at `c13456e440c5677bfc6b762bffb28de30e4a4790`. This is source work only, above Phone 0.5.34; no APK, signing, or OTA change.

- Live dialogue takes priority over waiting native area work. Captions reach the relay before optional persistence and contributions. Local diagnostics distinguish time before relay handoff from time spent handing off the caption.
- Verified in-game phone headers reject late OCR on exit. Existing map/menu expiry settings and OCR selections remain intact.
- Workshop labels and tabs support beside-text and optional above-text placement. Optional high-contrast, background-free dialogue and source-colored notification bubbles preserve saved styles.
- Compiled Phone and TV Java sources. Passed 47 focused Android unit tests, including the garage relay and notification/scene transition checks. The Xbox capture simulation also passed. Physical display timing, screen-off behavior, thermal impact and installed-version compatibility still need verification.
- Follow-up: prioritized live dialogue at admission to ML Kit with bounded fairness for cards. Xbox capture recovers from a missing async frame callback after 360 ms, using a fresh frame. Added separate OCR-queue, OCR-runtime, Xbox bridge and screen-state diagnostics. Phone compiled, 47 focused tests passed, and Node capture simulation passed. No device timing, package, signing, or release claim.
- Private session archives: optional local JSONL archive, separate from automatic device-memory reuse; bounded to 12 session files and 4 MiB per file. The archive adds no upload or re-import requirement. Recover interrupted memory-journal writes at checkpoint and compose dialogue only if every independently segmented source line is already cached. 44 focused Android tests and the Xbox capture simulation passed. No new APK or device verification.
- Windows and TV release branches were not modified.
