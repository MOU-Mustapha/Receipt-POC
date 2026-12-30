# Reading pipeline (QR only)

All files are in `src/ReceiptPoc.Core/Reading/`. One call does everything: `ReceiptReader.ReadAsync(bytes)`.

```
file bytes
  1. ReceiptFileRules.Check     refuse bad files (the API does this before reading)
  2. DocumentRenderer.Render    PDF/photo -> one bitmap per page (EXIF rotation applied)
  3. PageDetector.Flatten       phone photo of a sheet: find it and straighten it (optional)
  4. ImageCleanup.Clean         grey, even out light, stretch contrast, deskew
  5. QrReader.Read              decode every QR on the page (passes below)
  6. NationalIdExtractor.FromQr take the number out of the QR text
  -> ReceiptReadResult (number, QR text, status, reason, timings)
```
An empty number is better than a wrong one: any doubt ends as "no number" with a reason.

## Files
| File | Job |
|---|---|
| `ReceiptReader` | Orchestrator. `ReadAsync` applies the 20 s limit; `ReadCore` runs the steps; returns `ReceiptReadResult`. Reasons: `QrWithoutNumber` (QR read, no number), `QrUnreadable` (QR seen, not decodable), `NoQrAndNoTextMatch` (no QR), `SeveralCandidates`, `TimedOut`, `ReadError`. |
| `ReceiptFileRules` | `Check` refuses empty, too large, wrong or mismatched type (by file signature, not extension), encrypted or corrupt PDF, too many pages or pixels. |
| `DocumentRenderer` | `Render` makes one bitmap per page (PDFium for PDF, Skia for images, EXIF rotation applied) and caps the size. |
| `PageDetector` | `Flatten` finds the paper sheet (largest four-cornered bright shape, 30-97% of the image) and corrects its perspective. Returns null when unsure. |
| `ImageCleanup` | `Clean`: lighting flattening, contrast stretch, deskew. Helpers `ToGray`, `FromGray`. |
| `QrReader` | `Read`: the passes below. Returns the QR texts and whether a code was seen but could not be decoded. |
| `NationalIdExtractor` | `FromQr`: the number from the QR text (rules below). |
| `NationalIdValidator` | `IsValid`: pattern and check rule from config. |
| `TextNormalizer` | `Digits`: Arabic-Indic and Persian digits to 0-9. |
| `ReaderFactory` | `ReaderStack.Create` wires the classes; `RepoRoot.Find` locates the repo (replace with normal configuration paths in the real service). |

## QrReader passes
Each pass runs only if the previous ones found nothing; it stops as soon as a valid number is found.
1. ZXing on the original image.
2. ZXing on the cleaned image.
3. ZXing on a 2x enlarged cleaned image (pages under 2500 px).
4. `LocateAndDecode`: OpenCV finds where the code is (on a 2x copy), then a padded crop around it is decoded at 1x-3x. Works in any orientation.
5. `Tiles`: overlapping tiles of the original page at normal size.
6. OpenCV's own decoder on the cleaned image (also tells "QR present but undecodable" from "no QR").

## Number rules (`NationalIdExtractor.FromQr`)
1. The whole text is the number (digits with spaces or short dash groups). Not for flat values with long groups.
2. The part after the last `-` or `_` is the number when it is exactly `QrLastSegmentDigits` (20) digits.
3. JSON: the value of a configured key (`QrKeys`).
4. URL query or `key=value` list with a configured key.
Valid candidates pass `NationalIdValidator` (skipped while `ValidateQrFormat` is false). Several different valid candidates give no number.
