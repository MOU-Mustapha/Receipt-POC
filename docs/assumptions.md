# Assumptions

Nothing here is the official rule. Each item is configuration or sample-generator behaviour that must be revisited when the real spec and real receipts exist.

## National id (configuration `NationalId:*`)
- **Pattern** `^\d{16}$`: a placeholder. "16 digits" appears only in news reports; no official spec was found.
- **Check rule** `None`: no check digit is tested until the official rule is known. Only length and characters are validated.
- **Labels** «الرقم القومي العقاري», «الرقم العقاري»: the two named in the brief.
- **Excluded labels** (account, meter, subscriber, payment numbers): guessed from the usual receipt layout.
- **QR keys** (e.g. `nid`): guessed. The real QR content is unknown.
- Digits are normalised from Arabic-Indic and Persian to 0–9; spaces and dashes inside a digit run are dropped.

## Reading order
- QR first; OCR only when the QR gave no number (decision of 2026-12-24). So status 7 (Conflict) only means several different valid numbers.
- From QR text a number is taken only: whole text matches the pattern, or it is the value of a known key (URL / key=value / JSON), or it follows a label. Any other digits in the QR are ignored.
- Several different valid candidates → no number, SeveralCandidates. The same number twice counts once.
- An unreadable QR with a printed number found by OCR gives status 3 (treated as "no QR").
- With several QR codes, `qrContent` stores the one the number came from; with none valid, the first decoded text.

## Safety rules added after the first full run (see report)
- **Fuzzy labels:** a label is also matched with up to 1 edit per 10 characters (OCR read «العقادي» for «العقاري»). Short labels must match exactly.
- **Unreadable labelled value:** a line with a label but no readable digits means something is printed that was not read, so any other number found is doubtful → no number (SeveralCandidates).
- **Second read:** a number read from print is accepted only when a second OCR read of the original page (no clean-up) gives the same number; otherwise no number (TextMatchFailedValidation). Without a check digit a single misread digit still looks valid, and this is the only defence available now.
- **Digit groups:** OCR text order is wrong for digit groups in right-to-left lines (`4807 6495 3479 3520` came out reversed), so digit words are put in left-to-right pixel order before extraction.
- **Known limits:** OCR cannot tell a printed letter «O» from the digit «0» (case 12 uses the letter «A» instead); Tesseract's Arabic model reads Arabic-Indic digits poorly (case 11 stays a safe miss; PaddleOCR is the brief's alternative).

## File rules
- Extension and file signature must agree (a PDF named `.jpg` is refused).
- Any encrypted PDF is refused. A PDF that cannot be opened is refused as Corrupt.

## Samples
- Company, names, addresses, numbers are fictional. Every sample carries a "test sample" mark.
- The generated number is a 16-digit placeholder, never presented as the official format.
- No real receipts exist yet, so the report covers generated samples only.

## POC scope
- No users, login or permissions; one kind of edit; no cleanup job for unconsumed files.
- Database: SQL Server (MSSQLSERVER, Windows authentication).

- Page detection (`PageDetector`): used only when one four-cornered sheet covering 30-97% of the image is found; otherwise the page is read unchanged. Its benefit on real phone photos is not yet measured.
