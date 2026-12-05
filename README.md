# ScanToDrawing

**Turn scanned vendor PDFs into reference DWGs in seconds instead of redrawing them by hand.**

ScanToDrawing is a small C# Windows app that automates AutoCAD. You open a scanned PDF, type a few title block fields, and click one button. The app drops the scan into your company drawing template, fills in the title block and saves a finished reference DWG, ready to check into your document management system.

### The problem it solves

Engineering teams often receive vendor drawings as **scanned PDFs**, with no original CAD file and no vector data. To get them into a CAD vault as reference drawings, someone redraws each one in AutoCAD by hand, which can take 30+ minutes per drawing.

For reference use, a redraw isn't needed. The scan already shows every dimension. ScanToDrawing places the scan in a proper company drawing with a filled title block, so a full redraw becomes about **30 seconds of typing**.

---

## How it works

1. **Open scanned PDF.** The scan opens in your default PDF viewer next to the app.
2. **Enter the title block info.** Part number, description and revision.
3. **Create drawing.** The app then:
   - Copies the PDF into the output folder
   - Opens your AutoCAD template through COM
   - Attaches the PDF as an **underlay**, sized to fit the drawing area of the sheet
   - Fills the title block attributes
   - Saves `PARTNUMBER_REVx.dwg` and leaves it open for a quick visual check

### Why a PDF underlay?

- **Works on any PDF:** scans, vendor exports, re-printed PDFs. Nothing is converted, so scan quality doesn't break anything.
- **Crisp at any zoom.** No PDF-to-image conversion step.
- **No extra libraries.** It uses AutoCAD's own PDF attach.

---

## Features

- One-click PDF-to-DWG reference drawings
- Uses your **existing company template** and title block
- Title block filled automatically through block attributes
- Consistent file naming by part number and revision
- Template can be picked from the app
- Clear success and failure status messages
- **No NuGet packages.** It builds with the stock .NET SDK, which helps on locked-down corporate machines where every package install needs IT approval.

---

## Requirements

- Windows (64-bit)
- AutoCAD (built and tested against **AutoCAD 2018**)
- .NET 8 SDK (`dotnet --list-sdks` to check; change `net8.0-windows` in the `.csproj` to match if you have 9.x or 10.x)
- A drawing template (`.dwt`) with a title block that uses **attributes**

---

## Setup

Open `ScanToDrawing.cs` and fill in the **SETTINGS** block at the top:

| Setting | What to put |
|---|---|
| `TemplatePath` | Your `.dwt` template |
| `OutputFolder` | Where DWGs and PDFs are saved |
| `AutoCadProgId` | `AutoCAD.Application.22` for 2018 (23 = 2019–20, 24 = 2021–24, 25 = 2025+) |
| `UsePaperSpace` | `true` to place the scan on the layout, `false` for Model Space |
| `ImageArea*` | Lower-left corner, width and height of the empty area on your sheet. Use `ID` and measure in the template. |
| Attribute tags | Your title block's tag names. Run `BATTMAN` on the title block to see them. |

---

## Run

From the project folder:

```powershell
dotnet run
```

---

## Output

```
Output/
├── VP-10045_REVA.dwg
└── VP-10045_REVA.pdf
```

> **Important:** the DWG *references* the PDF instead of embedding it. Keep the two files together, and check **both** into your vault, or the drawing will open with a missing underlay.

---

## Limitations

- Attaches **page 1** of the PDF only
- Password-protected or locked PDFs may be rejected by AutoCAD
- Placement is **fit-to-sheet, not to scale**. It's meant for reference drawings, where the dimensions on the scan are what matter.
- Vault check-in is still manual

---

## Roadmap

- [ ] Automated check-in to the document management system with properties filled from the title block
- [ ] Multi-page PDFs (page picker or one drawing per page)
- [ ] OCR to pre-fill part number and description from the scan
- [ ] Batch mode for a folder of PDFs

---

## Tech

- **Language:** C# (.NET 8, Windows Forms)
- **Integration:** AutoCAD COM automation
- **Approach:** PDF underlay attach, fit-to-area scaling, block attribute fill

---

## Screenshots

<!-- Add: the app window, a scanned PDF before, the finished DWG with title block after -->

---

## Author

Autodesk automation developer and 3D modeler with 10+ years in Inventor and AutoCAD.

