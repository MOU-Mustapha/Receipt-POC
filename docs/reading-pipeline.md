# Reading pipeline: files and methods

All files are in `src/ReceiptPoc.Core/Reading/`. The whole thing is called through one method, `ReceiptReader.ReadAsync(bytes)`.

## The flow in one view

```
file bytes
  1. ReceiptFileRules.Check      refuse bad files (the API does this before reading)
  2. DocumentRenderer.Render     PDF/photo -> one bitmap per page
  3. PageDetector.Flatten        phone photo: find the sheet, straighten it   (optional, never fails a read)
  4. ImageCleanup.Clean          grey, even out light, stretch contrast, deskew
  5. QrReader.Read               decode every QR on the page
       NationalIdExtractor.FromQr -> valid number?  yes: DONE (status 1)
  6. OcrReader.Read              only if the QR gave no number: read the printed text
       NationalIdExtractor.FromText -> candidates next to a label
  7. second read                 same page at another scale must give the same number
  -> ReceiptReadResult (number, status, reason, timings)
```

The rule behind every step: **an empty number is better than a wrong one.** Any doubt ends as "no number" with a reason.

---

## ReceiptReader.cs: the orchestrator

| Member | What it does |
|---|---|
| `ReceiptReadResult` (record) | The answer: `QrContent`, `NationalId`, `Status`, `Reason`, `DurationMs`, `Candidates` (every raw candidate, for diagnosis), `PageCount`, `QrMs`, `OcrMs`, `Detail`. |
| `ReadAsync(bytes, limitOverride)` | Public entry point. Runs `ReadCore` on a worker thread with the time limit (20 s from config). Past the limit it returns "no number", reason `TimedOut`. |
| `ReadCore` | The pipeline itself (steps 2–7). Disposes all bitmaps at the end. Any unexpected exception becomes reason `ReadError`, never a crash. |
| `Resolve` (local function in ReadCore) | Runs `FromQr` over all QR texts found so far and collects the distinct valid numbers. |
| `ScaleForOcr` | Tesseract reads best near 300 DPI: small pages are scaled up (to about 3300 px long side, at most 3x). Big pages are used as they are. |
| `Resize` | Scales a bitmap by a factor (used for OCR scaling and the second read at 1.3x). |
| `Found` / `None` | Build the result for success / failure. `None` converts the reason to a status through `ReadReason.ToStatus()`. |

**Decision rules inside `ReadCore`**
- QR: one valid number gives status 1 and stops. Two different valid numbers give `SeveralCandidates`.
- OCR: more than one valid number, or one valid number plus a label whose value was unreadable, gives `SeveralCandidates` (something printed was not read, so the one found is doubtful).
- Exactly one valid printed number is accepted only if the **second read confirms it**. Otherwise `TextMatchFailedValidation`. This protects against a single wrong digit, since there is no official check digit yet.
- Nothing found: `QrWithoutNumber` (a QR was read but had no number), `QrUnreadable` (a QR was seen but could not be decoded), or `NoQrAndNoTextMatch`.

---

## ReceiptFileRules.cs: file checks before reading

| Member | What it does |
|---|---|
| `FileKind` / `FileCheck` | File type (Pdf, Jpeg, Png, Unknown) and the check result (`Refusal`, `Kind`, `PageCount`, `Detail`, `Ok`). |
| `Sniff(bytes)` | Identifies the type from the first bytes (`%PDF-`, JPEG `FF D8 FF`, the PNG signature). The extension is not trusted. |
| `Check(bytes, fileName)` | Runs the rules in order: empty, too large, extension allowed **and** content type matches the extension, then the PDF or image checks. Returns the refusal reason. |
| `CheckPdf` | Refuses an encrypted PDF (looks for `/Encrypt`), a PDF with no pages or that cannot be opened (`Corrupt`), and one over the page limit. |
| `CheckImage` | Reads only the image header to get its size, so a huge image cannot exhaust memory (`TooManyPixels`). |
| `Contains` | Byte search helper. |

## DocumentRenderer.cs: file to bitmaps

| Member | What it does |
|---|---|
| `Render(bytes, kind, ct)` | PDF: renders each page (up to the page limit) at the configured DPI on a white background. Image: decodes it. Every page is capped to the maximum long side. |
| `DecodeUpright` | Decodes a photo and applies its EXIF rotation. SkiaSharp ignores EXIF by itself, so a phone photo would otherwise arrive sideways. |
| `Cap` | Scales a page down when its long side is over the limit (3600 px), to keep reading fast. |

## PageDetector.cs: phone photos only

| Member | What it does |
|---|---|
| `Flatten(bitmap)` | Looks for the paper sheet: blur, Otsu threshold, close gaps, find contours, keep the largest four-cornered shape covering 30–97% of the image with a sane shape. Then warps it to a straight rectangle (perspective correction). Returns `null` when nothing convincing is found, so scans and clean PDFs are left alone. Any error also returns `null`. |

## ImageCleanup.cs: making the image easier to read

| Member | What it does |
|---|---|
| `Clean(bitmap)` | Calls the steps below in order and returns a cleaned grey image. The original is kept untouched (QR decoders sometimes do better on it). |
| `ToGray` | Colour to grey bytes (any pixel format). Also used by the QR reader. |
| `FlattenLighting` | Divides the image by a heavily blurred copy of itself, so shadows and uneven light go away: paper becomes white, ink stays dark. |
| `Stretch` | Stretches contrast between the 1st and 99th percentile of brightness. |
| `EstimateTilt` | Finds the page tilt (within ±12°) by trying angles and keeping the one that makes the lines of dark pixels sharpest. Returns 0 unless a tilt is clearly better. |
| `FromGray` | Grey bytes back to a bitmap. |

## QrReader.cs: QR codes

| Member | What it does |
|---|---|
| `Read(original, cleaned, enough, ct)` | Tries several passes and stops as soon as the `enough` callback says a valid number was already found: (1) ZXing on the original, (2) ZXing on the cleaned image, (3) ZXing on a 2x enlarged copy when the page is small, (4) OpenCV's QR detector, which copes better with damaged codes. Returns every QR text found and a flag `DetectedButUnreadable` (a QR is there but cannot be decoded). |
| `NewZxing` | ZXing settings: QR only, try harder, try inverted, auto-rotate. |
| `Zxing` | Decodes all QR codes in a bitmap; never throws. |
| `OpenCv` | Runs OpenCV's detector. Tells "no QR" from "QR present but undecodable". |

## OcrReader.cs: printed text

| Member | What it does |
|---|---|
| constructor | Finds the Tesseract data folder and checks `ara.traineddata` exists. |
| `Read(bitmap, ct)` | Reads the page with Tesseract (Arabic + English). Engines are pooled because one engine is not thread safe. |
| `LinesWithVisualDigitOrder` | Fixes a right-to-left problem: in an Arabic line Tesseract can return the groups of "4807 6495 3479 3520" in reverse order, which still looks like a valid number. The line is rebuilt from word positions, and each run of digit words is sorted left to right by pixel position, the way digits are printed. |
| `IsDigitWord` | A word made only of digits (and dashes). |
| `Dispose` | Releases the native engines. |

## TextNormalizer.cs: text clean-up

| Member | What it does |
|---|---|
| `Digits` | Arabic-Indic (٠-٩) and Persian digits to 0–9. |
| `ForLabels` | For comparing labels: digits to 0–9, removes diacritics and tatweel, unifies the alef, yaa and taa-marbuta forms, lower-cases, collapses spaces. |

## NationalIdValidator.cs: is this a valid number?

| Member | What it does |
|---|---|
| constructor | Compiles the pattern from config (`Pattern`, currently 16 digits as a placeholder) and checks the `CheckRule` name (`None` or `Luhn`). |
| `IsValid(candidate)` | True only for digits that match the pattern and pass the check rule. |
| `Luhn` | The Luhn check digit, available only as a placeholder until the official rule exists. |

## NationalIdExtractor.cs: finding the candidates

It never takes an unlabelled number.

| Member | What it does |
|---|---|
| `Extraction` (record) | `Valid` (passed the validator), `Invalid` (found at a label or key but failed), `Unreadable` (a label with no readable value next to it). |
| `FromQr(text)` | Four ways to get a number from QR text: (1) the whole text is the number, (2) JSON: the value of a configured key, (3) URL query or `key=value` list with a configured key, (4) a labelled line inside the text (calls `FromText`). |
| `FromText(text)` | For printed text: a line must carry a configured label (not an excluded one). The digit run on that line is a candidate; if the label is alone on its line, the next line is used. A label with no value counts as `Unreadable`. |
| `HasLabel` | Label match that tolerates OCR spelling errors (about one wrong character per 10 characters of the label; none for short labels). |
| `ApproxContains` | The fuzzy search used by `HasLabel` (Sellers' edit-distance algorithm). |
| `Runs` / `DigitsOnly` | Finds digit runs of at least `MinCandidateDigits` (8) and strips spaces and dashes. |
| `KeyValue` / `WalkJson` | Helpers for the QR formats above. |

## ReaderFactory.cs: wiring

| Member | What it does |
|---|---|
| `ReaderStack.Create` | Builds validator, extractor, OCR, renderer, QR reader and `ReceiptReader` from the options. Used by the Runner; the API registers the same classes in dependency injection. |
| `RepoRoot.Find` | Finds the repo folder by looking up for `ReceiptPoc.slnx`, so paths like `tessdata` and `config` resolve. **In the real service replace this with normal configuration paths.** |
