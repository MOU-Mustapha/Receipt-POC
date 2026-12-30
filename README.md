# Electricity receipt reading POC

Reads the property's national real estate number («الرقم القومي العقاري») from an uploaded electricity receipt: QR code first, printed text (OCR) second. Covers upload, read, show, save, approve, edit and reset. There is no external lookup: the POC asset has only a name and the attached receipt.

**The number's official format is not published.** The pattern, labels, QR keys and check rule in `config/reader.json` are placeholders (see `docs/assumptions.md`). All receipts used here are generated and fictional.

## Layout

| Path | What |
|---|---|
| `src/ReceiptPoc.Core` | The reading pipeline (render, clean-up, QR, OCR, extract, validate) and the file rules |
| `src/ReceiptPoc.Api` | ASP.NET Core API, SQL Server (EF Core) |
| `src/ReceiptPoc.Web` | React app (Vite, TypeScript, React Hook Form, TanStack Query, Axios), right-to-left Arabic |
| `tools/ReceiptPoc.SampleGen` | Generates the test receipts and their expected results |
| `tools/ReceiptPoc.Runner` | Reads a folder of samples, prints a result table per case |
| `tests/ReceiptPoc.Api.Tests` | The flow cases F1–F18 against the real API |
| `config/reader.json` | Pattern, labels, excluded labels, QR keys, check rule, limits (shared by the runner and the API) |
| `docs/` | `cases.md` (case list), `assumptions.md`, `report.md` (results) |

## Requirements
.NET 10 SDK, Node 20+, SQL Server on `localhost` (Windows authentication). The API creates the `ReceiptPoc` database on first start; open it in SSMS to browse the tables.
Tesseract data (`tessdata/ara.traineddata`, `eng.traineddata`, "best" models) and the Noto fonts in `assets/fonts` are already in the repo folder; to fetch the data again see `scripts/get-tessdata.ps1`.

## Run the apps
```powershell
# API  (http://localhost:5080)
dotnet run --project src/ReceiptPoc.Api --urls http://localhost:5080

# Web  (http://localhost:5173, proxies /api to the API)
cd src/ReceiptPoc.Web
npm install
npm run dev
```
In the app: "+ أصل جديد", enter the asset name, pick a receipt from `samples/generated/**` (try `case-01/qr-bare-clean.png` for a QR number, `case-06/plain-clean.png` for a printed number, `case-07/empty-1-clean.png` for nothing found), Save, then Approve. After approval you can start an edit or reset the number.

## Add samples
- **Generated:** edit `tools/ReceiptPoc.SampleGen/Cases.cs` (one method per case), then `dotnet run --project tools/ReceiptPoc.SampleGen` (`--cases 1,6` for some cases, `--no-degraded` for clean only). Each file gets a `<file>.expected.json` sidecar.
- **Real or published receipts:** put them in `samples/real/` or `samples/published/` with a sidecar next to each, e.g. `scan1.jpg.expected.json`:
  ```json
  { "case": "real", "variant": "postpaid-companyA", "file": "scan1.jpg", "quality": "real",
    "expected": { "outcome": "NumberOrNoNumber", "nationalId": "1234567890123456", "qr": "Any" } }
  ```
  Use `"outcome": "NoNumber"` for a receipt that carries no number. Cover personal data before adding a receipt.

## Run the whole matrix
```powershell
dotnet run --project tools/ReceiptPoc.SampleGen                      # generate (about 1 minute)
dotnet run -c Release --project tools/ReceiptPoc.Runner             # read everything (about 20 minutes), writes reports/results.csv
dotnet run -c Release --project tools/ReceiptPoc.Runner -- --cases 6,10 --verbose   # some cases, every row
dotnet run -c Release --project tools/ReceiptPoc.Runner -- --dump samples\generated\case-06\plain-clean.png   # what OCR sees
dotnet test tests/ReceiptPoc.Api.Tests                               # flow cases F1–F18 (uses database ReceiptPocTest)
```
Tesseract prints "Estimating resolution" lines to stderr; add `2>nul` (cmd) to hide them.
The runner exits with 1 if any sample fails or any wrong number is accepted.

## Rules that matter
- An empty number is better than a wrong one. A doubtful match always ends as "no number" with a reason.
- The browser never sends the number or the QR content: the save takes only the name and the file id and copies the values from the stored file.
- Changing `config/reader.json` (pattern, labels, check rule) changes the results without a code change.
