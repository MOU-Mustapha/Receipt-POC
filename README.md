# Receipt POC: national real estate number from the QR code

Reads the property's national real estate number («الرقم القومي العقاري») from the **QR code** of an uploaded electricity receipt (PDF, JPG or PNG, including phone photos in any orientation). The POC asset has a name and the attached receipt. Flow: upload, read, show, save, approve, edit, reset. There is no OCR and no external lookup.

## Projects
| Path | What it is |
|---|---|
| `src/ReceiptPoc.Core` | The reading library: file rules, render, page detection, clean-up, QR reader, number extraction. **This is the part to move into the asset service.** |
| `src/ReceiptPoc.Api` | ASP.NET Core API, SQL Server (EF Core). Also serves the built web app. |
| `src/ReceiptPoc.Web` | React app (Vite, TypeScript), right-to-left Arabic |
| `tests/ReceiptPoc.Api.Tests` | API tests, with a few test files in `files/` (one is a real phone photo of a test bill) |
| `config/reader.json` | Number rules and file limits (all assumptions, see `docs/assumptions.md`) |
| `docs/` | `reading-pipeline.md` (how the reader works), `assumptions.md` |

## Requirements
.NET 10 SDK, Node 20+, SQL Server on `localhost` (Windows authentication). The API creates the `ReceiptPoc` database on first start.

## Run
**Visual Studio:** open `ReceiptPoc.slnx`, set **ReceiptPoc.Api** as the startup project, pick the **http** profile, press F5. The app opens at http://localhost:5080 (the API serves the built web app; after changing web code run `npm run build` in `src/ReceiptPoc.Web`).

**Command line:**
```powershell
dotnet run --project src/ReceiptPoc.Api --urls http://localhost:5080

# web with live reload (http://localhost:5173, proxies /api to the API)
cd src/ReceiptPoc.Web
npm install
npm run dev
```

## Test
```powershell
dotnet test ReceiptPoc.slnx -c Release
```

## Notes
- The browser never sends the number or the QR content: the save takes only the name and the file id and copies the values from the stored file.
- Real QR content is flat, joined by `-` or `_`, and the number is the last part (20 digits). See `docs/assumptions.md`.
