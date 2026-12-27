<p align="center"><img src="docs/rowlight-banner.svg" alt="Rowlight for Aronium: sold devices, highlighted automatically"></p>

<p align="center">
  <a href="https://github.com/windowsxpchan/rowlight/releases/latest"><img src="https://img.shields.io/github/v/release/windowsxpchan/rowlight?label=version&color=2f5bff" alt="Latest version"></a>
  <img src="https://img.shields.io/badge/Aronium_Lite-1.52.2-2f5bff" alt="Aronium Lite 1.52.2">
  <img src="https://img.shields.io/badge/platform-Windows-0f172a" alt="Windows">
  <img src="https://img.shields.io/badge/.NET_Framework-4.7.1%2B-2f5bff" alt=".NET Framework 4.7.1 or later">
  <img src="https://img.shields.io/badge/C%23-5-0f172a" alt="C# 5">
  <img src="https://img.shields.io/badge/Excel-not_required-ffd43b" alt="Excel not required">
</p>

<p align="center"><b><a href="https://github.com/windowsxpchan/rowlight/releases/latest/download/RowlightSetup.exe">Download Rowlight for Windows</a></b></p>

Rowlight is a small Windows app that runs beside [Aronium](https://www.aronium.com) POS, for phone shops. When a sale's note contains an
IMEI or serial number, that device's row is highlighted in your Excel stock list, in the
colour of the user who sold it.

<p align="center"><img src="docs/rowlight-message.png" width="380" alt="Rowlight message: Marked as sold, with the IMEI and who sold it"></p>

- **Any format:** finds `490154203237518`, `49 015420 323751 8` and Apple or Samsung serials such as `R8YX00ABCDE`, for Wi-Fi tablets and watches.
- **Shows who sold it:** every Aronium user has their own colour.
- **Local or server:** the spreadsheet and Aronium's database can each be on this PC or a `\\server\share`.
- **Several tills:** tills can share one spreadsheet without losing each other's highlights.
- **Keeps itself up to date:** new versions install automatically.
- **Careful with your file:** only the row colour changes, and a backup is kept for each day it's edited.

## Install

You need Windows and Aronium installed. Download `RowlightSetup.exe` from the
[latest release](https://github.com/windowsxpchan/rowlight/releases/latest), open it and
press **Install**. It isn't code-signed, so Windows may warn you first: choose **More info > Run anyway**.

In the **Rowlight** window, choose the Excel file and press **Save**. After that the app starts
with Windows and sits by the clock; click its icon to change the settings.

<img src="docs/rowlight-settings.png" width="560" alt="The Rowlight settings window">

Install it for each Windows user who runs Aronium. To uninstall,
use **Settings > Apps > Installed apps** in Windows; your settings, log and backups are kept.
For an unattended install, run `RowlightSetup.exe --silent`.

**Coming from Sold Devices?** That is what Rowlight was called up to version 2.1. The installer replaces it
and keeps your settings.

**Coming from version 1?** That was an Aronium plugin, which Aronium 1.52.2 blocks as unapproved. The
installer removes it (this asks for admin rights) and keeps any settings.

### Updates

Rowlight checks this repository's latest release shortly after it starts and every 3 hours. A newer version is
downloaded, checked against GitHub's SHA-256 checksum, installed without asking, and Rowlight reopens by the
clock with your settings. It waits while the settings window is open. To check straight away, right-click the
icon and choose **Check for updates**.

To turn this off, add the line `AutoUpdate=no` to `%LOCALAPPDATA%\Aronium\SoldDeviceMarker\settings.txt` and
restart Rowlight.

### User colours

Every user gets a different colour automatically. Change them in the same window; picking a colour
someone else has swaps the two. There are 16 colours, so they repeat if you have more users.

- The seller is the Aronium user who made the sale, whoever adds the note.
- A changed colour applies to new sales. Rows already highlighted keep their colour.
- Colours are saved beside the spreadsheet, in a text file named after your store in Aronium
  (`<store name> colours.txt`), so all tills of that store match. If Aronium has no store name,
  it's `<spreadsheet name>.colours.txt`.
- Colours go by user name, so a renamed user gets a new colour. Renaming the store keeps them.

## How it behaves

| Situation | What happens |
|---|---|
| Device found | Its row is highlighted about 5 seconds after the note is saved |
| Device not in the spreadsheet | One warning; looked for again whenever the spreadsheet changes |
| Device on several unsold rows | One warning; nothing is changed |
| Spreadsheet open in Excel | Asks you to close it and keeps retrying |
| Server offline | Shows an error and keeps retrying |
| Refund, or note edited later | Existing highlights stay |

- The app has to be running. Sales made while it was closed are picked up when it next starts.
- Aronium's database is only read, never changed.
- Both the note and the internal note are read. Only sales made after you first choose a file count.
- IMEIs match in any column. Serials match only in columns headed "IMEI", "Serial" or "S/N", or in
  every column if the sheet has no such heading.
- Sheets with "sold" in their name are never highlighted. A device found only there counts as sold.
- The Windows user needs permission to create, change and delete files in the spreadsheet's folder.
- Conditional formatting in the spreadsheet can hide the highlight.

The log and the last 14 daily backups are in `%LOCALAPPDATA%\Aronium\SoldDeviceMarker`.

## Development

`build.ps1` makes the app and `bin\RowlightSetup.exe`. It uses the C# compiler included with Windows,
so there is nothing else to install.

```powershell
.\build.ps1 -Test
.\build.ps1 -Test -TestFolder \\server\share\folder
```

| File | Purpose |
|---|---|
| `src/App.cs` | Starts the app, its icon by the clock and the log |
| `src/SettingsWindow.cs`, `src/Settings.cs` | The settings window and saved choices |
| `src/Theme.cs` | Colours, control styles and logo, shared with the installer |
| `src/Toast.cs` | On-screen messages |
| `src/SellerColors.cs` | Each user's colour |
| `src/Updater.cs` | Finds, checks and starts updates |
| `src/Watcher.cs` | Reads new sale notes from Aronium's database (never writes to it) |
| `src/Identifiers.cs` | Finds IMEIs and serial numbers in text |
| `src/Workbook.cs` | Highlights rows inside the `.xlsx` |
| `setup/` | The installer and uninstaller |

Not affiliated with Aronium.
