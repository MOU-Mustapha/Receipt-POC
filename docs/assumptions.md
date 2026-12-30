# Assumptions

Nothing here is the official rule. Each item is configuration that must be revisited when the real spec exists.

## What the POC reads
- **QR code only.** The printed text (OCR) was removed on 2026-12-30: real receipts carry the number in the QR code. The number is never taken from anywhere else.
- Real QR content seen so far is flat, values joined by `-` or `_`, with the number last:
  `0112024-5102615786-237066491692019-23706649169201900016` and `07130011394_2203_222709_2762453_33122239285200200019`.

## National id (configuration `NationalId:*`)
- **`QrLastSegmentDigits: 20`:** the part after the last `-` or `_` is the number when it is exactly 20 digits. Decided with the user from two real receipts. 0 turns the rule off.
- **`ValidateQrFormat: false`:** the pattern and check rule are skipped for QR numbers (a test setting). The pattern `^\d{16}$` is a placeholder and does not fit 20 digits: change it before turning validation back on.
- **Check rule** `None`: no check digit is tested until the official rule is known.
- **QR keys** (e.g. `nid`): guessed formats for QR codes that carry JSON, a URL or key=value text. Not seen on real receipts yet.
- A QR whose whole text is digits (with spaces or dashes in groups) is taken as the number, except flat values with long groups, which would join into one wrong number.
- Several different valid candidates in the QR text give no number (SeveralCandidates). The same number twice counts once.

## Reading the QR
- Passes in order, stopping at the first valid number: ZXing on the original, on the cleaned image, on a 2x copy; then OpenCV locates the code and a padded crop is decoded (works in any orientation); then overlapping tiles; then OpenCV's own decoder.
- Page detection (`PageDetector`) straightens a photographed sheet only when one four-cornered sheet covering 30-97% of the image is found; otherwise the page is read unchanged.
- Mirrored (flipped like a mirror) images are not handled.

## File rules
- Extension and file signature must agree (a PDF named `.jpg` is refused).
- Any encrypted PDF is refused. A PDF that cannot be opened is refused as Corrupt.

## POC scope
- No users, login or permissions; one kind of edit; no cleanup job for unconsumed files. There is no external lookup: an empty number stays empty.
- Database: SQL Server (MSSQLSERVER, Windows authentication).
- The test files in `tests/ReceiptPoc.Api.Tests/files` are a few generated images plus one real phone photo of a test bill (`real-photo-1.jpg`).
