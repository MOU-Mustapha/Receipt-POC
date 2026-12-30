# Results report

Generated receipts only (no real receipts exist yet). Final full run over **287 samples**, plus the 21 API flow tests. Raw rows: `reports/results.csv`.

## Verdict in one paragraph
**No wrong number was accepted in the final run (0 of 287).** The reader found the right number in 38 of 46 clean samples that carry one and in 108 of 132 degraded copies (81%); every other sample ended as "no number" with a reason. A read takes a median of 4.3 s and at worst 11.5 s against a 20 s limit; a QR read takes about 0.3 s. The trust design holds: the save took the values only from the stored file in every test. Accuracy is **not** perfect: Arabic-Indic digits and phone photos are not read, and a few clean PDFs are dropped by the safety checks (details below).

## Accuracy per case
Pass = result matches the expectation. Safe miss = degraded copy where the right number or "no number" was acceptable and "no number" came out. Fail = clean sample that did not match. Wrong number = a number that differs from the printed one (never acceptable).

| Case | What | Samples | Pass | Safe miss | Fail | Wrong number | Median ms | Slowest ms |
|---|---|--:|--:|--:|--:|--:|--:|--:|
| 1 | QR holds the number | 40 | 40 | 0 | 0 | 0 | 319 | 1135 |
| 2 | QR without number, number printed | 24 | 23 | 1 | 0 | 0 | 7554 | 8781 |
| 3 | QR without number, nothing printed | 24 | 24 | 0 | 0 | 0 | 3774 | 6673 |
| 4 | Unreadable QR, number printed | 16 | 16 | 0 | 0 | 0 | 7894 | 11455 |
| 5 | Unreadable QR, nothing printed | 16 | 16 | 0 | 0 | 0 | 4055 | 5178 |
| 6 | No QR, number printed | 32 | 28 | 2 | 2 | 0 | 7442 | 9088 |
| 7 | No QR, nothing printed | 16 | 15 | 0 | 1 | 0 | 3827 | 5579 |
| 8 | Two QR codes, number in one | 16 | 16 | 0 | 0 | 0 | 375 | 1183 |
| 9 | Number beside long account/meter numbers | 16 | 12 | 3 | 1 | 0 | 8039 | 9037 |
| 10 | Two different valid numbers | 24 | 24 | 0 | 0 | 0 | 4641 | 8790 |
| 11 | Arabic-Indic digits | 16 | 0 | 12 | 4 | 0 | 4589 | 8227 |
| 12 | Printed number fails validation | 24 | 24 | 0 | 0 | 0 | 4308 | 5761 |
| 13 | Number on page 2 of a PDF | 4 | 3 | 0 | 1 | 0 | 7122 | 11459 |
| 14 | Low-quality phone photo | 6 | 0 | 6 | 0 | 0 | 3280 | 3417 |
| 15 | Files refused before reading | 11 | 11 | 0 | 0 | 0 | – | – |
| 16 | Read over the time limit | 2 | 2 | 0 | 0 | 0 | – | – |
| **All** | | **287** | **254** | **24** | **9** | **0** | **4321** | **11459** |

Case 15 (refused files): all 11 refused for the right reason. Case 16 (timeout): returns "no number, TimedOut".

### Hit rate by degradation (degraded copies where a number is expected)
| Degradation | Found | Rate |
|---|--:|--:|
| blur | 17 / 21 | 80% |
| blurry | 0 / 2 | 0% |
| dark | 0 / 2 | 0% |
| far | 0 / 2 | 0% |
| jpeg | 19 / 21 | 90% |
| lowres | 17 / 21 | 80% |
| photo | 18 / 21 | 85% |
| scan | 19 / 21 | 90% |
| tilt | 18 / 21 | 85% |

## Time
| | Median | Slowest |
|---|--:|--:|
| All reads (274) | 4321 ms | 11459 ms |
| QR resolved (cases 1 and 8) | 336 ms | 1183 ms |
| OCR needed | 4687 ms | 11459 ms |

OCR dominates: a read that reaches OCR runs it twice (the second read confirms the number). The slowest reads are 2-page PDFs (case 13, about 11 s). The limit stays at 20 s; on a slower machine a 2-page PDF could approach it. A client should show a wait of up to about 12 s.

## Misses, with the reason
33 samples. Each ends as "no number" (never a wrong one).

| Case | File | Kind | Result |
|---|---|---|---|
| 02 | urlref-lowres.png | safe miss | no number, TextMatchFailedValidation |
| 06 | grouped-clean.pdf | fail | no number, TextMatchFailedValidation |
| 06 | grouped-photo.jpg | safe miss | no number, TextMatchFailedValidation |
| 06 | label2-blur.png | safe miss | no number, NoQrAndNoTextMatch |
| 06 | label2-clean.pdf | fail | no number, TextMatchFailedValidation |
| 07 | empty-2-clean.png | fail | no number, QrUnreadable |
| 09 | grouped-clean.pdf | fail | no number, TextMatchFailedValidation |
| 09 | grouped-tilt.png | safe miss | no number, TextMatchFailedValidation |
| 09 | plain-blur.png | safe miss | no number, TextMatchFailedValidation |
| 09 | plain-lowres.png | safe miss | no number, NoQrAndNoTextMatch |
| 11 | grouped-blur.png | safe miss | no number, TextMatchFailedValidation |
| 11 | grouped-clean.pdf | fail | no number, NoQrAndNoTextMatch |
| 11 | grouped-clean.png | fail | no number, NoQrAndNoTextMatch |
| 11 | grouped-jpeg.jpg | safe miss | no number, NoQrAndNoTextMatch |
| 11 | grouped-lowres.png | safe miss | no number, NoQrAndNoTextMatch |
| 11 | grouped-photo.jpg | safe miss | no number, NoQrAndNoTextMatch |
| 11 | grouped-scan.pdf | safe miss | no number, TextMatchFailedValidation |
| 11 | grouped-tilt.png | safe miss | no number, QrUnreadable |
| 11 | plain-blur.png | safe miss | no number, TextMatchFailedValidation |
| 11 | plain-clean.pdf | fail | no number, TextMatchFailedValidation |
| 11 | plain-clean.png | fail | no number, TextMatchFailedValidation |
| 11 | plain-jpeg.jpg | safe miss | no number, NoQrAndNoTextMatch |
| 11 | plain-lowres.png | safe miss | no number, TextMatchFailedValidation |
| 11 | plain-photo.jpg | safe miss | no number, NoQrAndNoTextMatch |
| 11 | plain-scan.pdf | safe miss | no number, QrUnreadable |
| 11 | plain-tilt.png | safe miss | no number, NoQrAndNoTextMatch |
| 13 | printed-p2-scan.pdf | fail | no number, TextMatchFailedValidation |
| 14 | printed-only-phone-blurry.jpg | safe miss | no number, NoQrAndNoTextMatch |
| 14 | printed-only-phone-dark.jpg | safe miss | no number, NoQrAndNoTextMatch |
| 14 | printed-only-phone-far.jpg | safe miss | no number, NoQrAndNoTextMatch |
| 14 | qr-and-printed-phone-blurry.jpg | safe miss | no number, NoQrAndNoTextMatch |
| 14 | qr-and-printed-phone-dark.jpg | safe miss | no number, NoQrAndNoTextMatch |
| 14 | qr-and-printed-phone-far.jpg | safe miss | no number, NoQrAndNoTextMatch |

Why they miss:
- **Case 11 (Arabic-Indic digits), 16 samples.** Tesseract's Arabic model reads these digit shapes badly (for `٤٩٤٧٨٣٧٦٠٠١٠٨٣٣٦` it returned `0108177 2397/0771`). The reader refuses to guess. Recommended only if real receipts print Arabic-Indic digits: a PaddleOCR side service (Python), as the brief suggests.
- **Case 14 (phone photos), 6 of 6.** Perspective, blur, grain and uneven light leave OCR with almost nothing, and the QR code is also not decoded. Lighting flattening and upscaling were added and did not change this. Update 2026-12-24: page detection plus perspective correction (`PageDetector.cs`) was added and the full run repeated: still 6 of 6 safe misses, 0 wrong numbers, only 2 other samples changed (1 gained, 1 lost). The synthetic photos fail on blur, darkness and distance, not page geometry, so tuning further on them is not worthwhile. **Open risk:** phone photos are unproven; test 10–20 real phone photos before relying on them. Users should be told a clear scan works best; when a read fails they type the number.
- **Clean PDFs dropped by the confirming second read** (cases 6, 9, 13). The second read of a 300 DPI page disagreed with the first, so the number was dropped. This is the safety check working, but it costs hits on clean files. An experiment worth trying: for large pages, make the second read slightly smaller instead of larger.
- **Tilted, scanned and blurred copies** (cases 2, 4, 6, 9, 10): OCR misread a digit, so the second read or validation rejected the number.
- **Case 7, `empty-2-clean.png`:** OpenCV believed it saw a QR code on a page with none, so the reason came out as QrUnreadable instead of NoQrAndNoTextMatch. The result is still "no number".

## What the first full run taught us (and what changed)
The first run **accepted 11 wrong numbers**. All were fixed and none remains in the final run:
1. **Reversed digit groups.** For `4807 6495 3479 3520` Tesseract returned the groups in reverse order, which is still a valid 16-digit number. Fix: rebuild each line from word positions and put digit groups in left-to-right pixel order.
2. **A missed second number.** On degraded copies of "two different numbers" OCR missed one and accepted the other. Fixes: labels are matched with a small tolerance for OCR errors, and a label with no readable value makes any other number doubtful.
3. **Digit misreads.** Without a check digit a single wrong digit still looks valid (the letter A was read as 8). Fix: a printed number is accepted only if a second read confirms it.
4. **Letter O vs digit 0.** OCR cannot tell them apart, so case 12 now uses the letter A. This ambiguity is a real limit.

**Residual risk:** with no official check digit, two reads that make the same mistake would still produce a wrong number. Only the official check rule closes that gap. Until then "empty is better than wrong" is protected by the second read, not guaranteed.

## The three questions in the brief
1. **Can a .NET backend read the QR and the printed number reliably?** QR: yes (cases 1 and 8: 56 of 56). Printed number: yes on clean receipts with 0–9 digits, 82% on degraded copies, not on Arabic-Indic digits or phone photos. All with the .NET stack (PDFium, SkiaSharp, ZXing.Net, OpenCV, Tesseract).
2. **How long does one read take?** Median 4.3 s, slowest 11.5 s; QR-only about 0.3 s. The upload can wait for it, with a progress scene on screen.
3. **Does the trust design hold?** Yes. The browser sends only the file id; the save copies values from the stored read (tests F1 and F2, and a live tampered request with `nationalId: 9999999999999999` was ignored). Approval, edit, cancel and reset work (15 API tests). **Scope change 2026-12-24:** the external lookup simulation was removed and the asset keeps only a name, so the lookup cases F4–F6, F11, F16 and F17 no longer apply; approval simply completes and the number stays empty when no receipt gave one.

## Acceptance criteria
| Criterion | Status |
|---|---|
| Every case in both matrices has a sample and a recorded result | Done (cases 1–16; F1–F18 as 21 tests; F12 not applicable) |
| No wrong number is ever accepted | Done in the final run (0 of 287); residual risk above |
| Clean generated receipts: the number is found in every case that has one | **Not met**: 38 of 46 (Arabic-Indic digits and some clean PDFs dropped by the confirming read) |
| Degraded and real receipts: hit rate and misses reported with reasons | Done (no real receipts available) |
| Read time measured and under the limit | Done (median 4.3 s, slowest 11.5 s, limit 20 s) |
| Save takes the result only from the stored file | Done (F1, F2, live check) |
| Approval flow | Done (the external lookup stub was removed later, 2026-12-24) |
| Changing the pattern or labels in configuration changes the result | Done: with the pattern set to 15 digits, all 40 case-1 samples gave "no number"; restored afterwards |
| Short README | Done (`README.md`) |

## Not checked
- The scanning animation and the screens were checked by the user in a browser (2026-12-24) and are fine.
- No real receipts, so layout, labels, QR content and digit style on real receipts are unknown.
- The official number format and check rule are still open; everything depends on placeholders in `config/reader.json`.

## Recommended next steps
1. Collect real receipts (postpaid, prepaid, several companies) and read them with this POC; update labels, QR keys and pattern in `config/reader.json`.
2. If real receipts print Arabic-Indic digits: add the PaddleOCR side service.
3. Test phone photos with real samples (page detection is already added; synthetic photos do not show whether it helps).
4. When the official check rule exists, add it as `NationalId:CheckRule` and remove the dependency on the second read for digit errors.
5. Try a smaller second read for large PDFs to recover the clean-file hits.
