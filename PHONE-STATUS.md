# Dex Phone development checkpoint — 2026-12-19

Source: `work/dex-phone` at `890c5f29e247c106c0423d69933315645955f319`. This is source work only, above Phone 0.5.34; no APK, signing, or OTA change.

- Live dialogue takes priority over waiting native area work. Captions reach the relay before optional persistence and contributions. Local diagnostics distinguish time before relay handoff from time spent handing off the caption.
- Verified in-game phone headers reject late OCR on exit. Existing map/menu expiry settings and OCR selections remain intact.
- Workshop labels and tabs support beside-text and optional above-text placement. Optional high-contrast, background-free dialogue and source-colored notification bubbles preserve saved styles.
- Compiled Phone and TV Java sources. Passed 47 focused Android unit tests, including the garage relay and notification/scene transition checks. The Xbox capture simulation also passed. Physical display timing, screen-off behavior, thermal impact and installed-version compatibility still need verification.
- Windows and TV release branches were not modified.
