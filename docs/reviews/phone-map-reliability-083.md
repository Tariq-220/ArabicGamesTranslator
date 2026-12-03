# Review after Windows 0.5.28

Windows 0.5.29 is a test repair. OTA manifests, user settings and Android/TV code remain unchanged. Live-game latency has not been measured.

## Reproduced defects and changes

- A phone card with seven partial message cells could evict the card with a complete long bubble. The owner score rewarded the number of cells by 1000 each, capped message length at 999, and cancelled the losing card's active translation. It now scores distinct readable characters plus a small header bonus.
- An established long bubble could be replaced by only its first OCR line, lose its translation key, and disappear while its short replies remained visible. A strict exact-prefix continuation at the same bubble top now retains the complete source only while a separate unchanged message anchors that page. Changed messages are not retained this way.
- At 128 cached pieces, the area cache cleared all entries, including the still-visible long bubble. It now evicts one non-visible entry, preserving current and last displayed cell keys. A 135-message sequence verifies that the long bubble is sent only once.
- Missing top-map OCR still left a stale phone owner able to mask the map description. Three distinct, aligned commands from the small right-side map-control crop provide a second scene proof before ownership filtering. Ordinary instructions and repeated labels do not qualify. Its proof uses full-frame coordinates and is cached by source pixels.
- Group-chat titles are not character names; dark group pages with a separate member count and visible message ink were excluded by the bright-bubble proof. A bounded group page now has explicit metadata evidence. Detected handset geometry, rather than the original wide search ROI, is used for its evidence bounds.
- A rejected long phone piece used the same spatial batch path on every retry. Its next already-scheduled retry now uses the normal single-item path, which sends sentence segments through the same provider/model and Arabic validation. No immediate extra request, discarded sentence, model change or weakened quality guard is introduced. Test transport rejects the complete batch item, accepts the sentence request, and verifies caching.
- Continuously confirmed phone pages no longer repeat the large scene OCR just because scenery moved. Initial map checks and checks when the phone evidence changes remain enabled. A fresh physical phone proof is reused across alternative phone cards as well. The dialogue pipeline, stabilizer, source timing and DeepL implementation are unchanged.

## Verification and limits

The initial six focused cases failed in five places before these changes. The single-item recovery case separately failed before that change. Local regression checks include previous phone, map, notification and dialogue cases. Windows checks also compile the actual app and exercise the real provider/profile path using mock HTTP, without keys or paid requests.

The latest supplied JSONL ends at 0.5.24. The user reports both output rejection and card ownership messages in 0.5.28. No 0.5.28 rejected provider response or dialogue timing trace has been supplied. These repairs reproduce concrete implementation defects; they do not prove the cause of every current rejected bubble or the remaining end-to-end DeepL dialogue delay. Current-version logs and a live user trial remain necessary for that conclusion.
