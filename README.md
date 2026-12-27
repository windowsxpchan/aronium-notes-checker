<p align="center"><img src="docs/banner.svg" alt="Aronium Notes Checker: sold devices, highlighted automatically"></p>

<p align="center">
  <img src="https://img.shields.io/badge/Aronium_Lite-1.52.2-1f7a4d" alt="Aronium Lite 1.52.2">
  <img src="https://img.shields.io/badge/platform-Windows-0078d4" alt="Windows">
  <img src="https://img.shields.io/badge/.NET_Framework-4.7.1%2B-512bd4" alt=".NET Framework 4.7.1 or later">
  <img src="https://img.shields.io/badge/C%23-5-68217a" alt="C# 5">
  <img src="https://img.shields.io/badge/Excel-not_required-ff9999" alt="Excel not required">
</p>

An [Aronium](https://www.aronium.com) POS plugin for phone shops. When a sale's note contains an
IMEI or Apple serial number, that device's row is highlighted in your Excel stock list, in the
colour of the user who sold it.

- **Any format:** finds `490154203237518`, `49 015420 323751 8` and scanned Apple serials.
- **Shows who sold it:** every Aronium user has their own colour.
- **Local or server:** the spreadsheet and Aronium's database can each be on this PC or a `\\server\share`.
- **Several tills:** tills can share one spreadsheet without losing each other's highlights.
- **Careful with your file:** only the row colour changes, and a backup is kept for each day it's edited.

## Install

You need Windows and Aronium installed. Download the zip from the
[latest release](https://github.com/windowsxpchan/aronium-notes-checker/releases/latest) and extract it.
Close Aronium, then run this in the extracted folder:

```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

Start Aronium, open **Settings > Sold devices**, choose the Excel file and press **Save**.

<img src="docs/settings.png" width="620" alt="The Sold devices settings page">

You can change the file there at any time without restarting. Each Windows user chooses their own.

### User colours

Every user gets a different colour automatically. Change them on the same page; picking a colour
someone else has swaps the two. There are 16 colours, so they repeat if you have more users.

- The seller is the Aronium user who made the sale, whoever adds the note.
- A changed colour applies to new sales. Rows already highlighted keep their colour.
- Colours are saved beside the spreadsheet, in `<spreadsheet name>.colours.txt`, so all tills
  sharing it match. They go by user name, so a renamed user gets a new colour.

To uninstall, close Aronium and delete `C:\Program Files\Aronium\Modules\SoldDeviceMarker`.

## How it behaves

| Situation | What happens |
|---|---|
| Device found | Its row is highlighted about 5 seconds after the note is saved |
| Device not in the spreadsheet | One warning; looked for again whenever the spreadsheet changes |
| Device on several unsold rows | One warning; nothing is changed |
| Spreadsheet open in Excel | Asks you to close it and keeps retrying |
| Server offline | Shows an error and keeps retrying |
| Refund, or note edited later | Existing highlights stay |

- Both the note and the internal note are read. Only sales made after you first choose a file count.
- IMEIs match in any column. Serials match only in columns headed "IMEI", "Serial" or "S/N", or in
  every column if the sheet has no such heading.
- The Windows user needs permission to create, change and delete files in the spreadsheet's folder.
- Conditional formatting in the spreadsheet can hide the highlight.

The log and the last 14 daily backups are in `%LOCALAPPDATA%\Aronium\SoldDeviceMarker`.

## Development

To build from source, run `build.ps1` before `install.ps1`. It uses the C# compiler included with
Windows, so there is nothing else to install.

```powershell
.\build.ps1 -Test
.\build.ps1 -Test -TestFolder \\server\share\folder
```

| File | Purpose |
|---|---|
| `src/SoldDeviceModule.cs` | Plugin entry point and on-screen messages |
| `src/SettingsPage.cs`, `src/Settings.cs` | The settings page and saved choices |
| `src/SellerColors.cs` | Each user's colour |
| `src/Watcher.cs` | Reads new sale notes from Aronium's database (never writes to it) |
| `src/Identifiers.cs` | Finds IMEIs and serial numbers in text |
| `src/Workbook.cs` | Highlights rows inside the `.xlsx` |

Not affiliated with Aronium.
