# ScanIt

A small Windows app that **finds printers on your network** and **scans documents** from them. It saves your scans as PDF, JPG or PNG.

## Download

Get `ScanIt.exe` from the [latest release](../../releases/latest). It's a single portable file: no install and no .NET runtime needed. Windows 10/11, 64-bit.

> Windows SmartScreen may warn the first time because the exe isn't code-signed. Click **More info → Run anyway**.

## Features

- **Modern dark UI**: sidebar navigation, a large preview, a page thumbnail tray, and a dark title bar on Windows 10/11.
- **Auto-save** (on by default): every scan is saved to `Documents\ScanIt` as soon as it finishes. You can change the folder and the format (PDF, JPG or PNG) under **Settings**.
- **Up to 1200 dpi.** Network scanners list only the resolutions they support. Driver/USB scanners snap to the nearest resolution they support.
- **Remembers you**: your last scanner, settings and network scanners are restored on the next launch.

### Printers
- Searches every address on your local subnet (Wi-Fi or Ethernet) for printer ports: **RAW 9100**, **IPP 631** and **LPD 515**.
- Reads the model and name over **SNMP** and reverse DNS.
- Shows which printers support **driverless network scanning (eSCL / AirScan)**, with a one-click **Scan** button.
- **Add by IP** for printers on another subnet.

### Scan
- **Network scanners (eSCL / AirScan)**: no driver needed. Works with most HP, Canon, Epson, Brother, Xerox, Kyocera and Ricoh multifunction printers.
- **USB or driver-installed scanners** through Windows Image Acquisition (WIA).
- Flatbed or document feeder (ADF), color or grayscale, 75–1200 dpi, A4, Letter or Legal.
- Preview pages and remove any you don't want. **Save as…** combines all pages into one PDF, or exports them as images.
- **PDF**: one file per scan (all feeder pages together). **JPG/PNG**: one file per page.

## Build it yourself

```powershell
dotnet publish src/ScanIt/ScanIt.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```

Requires the .NET 8 SDK.

## Releases

GitHub Actions builds the exe on every push to `main`. When the `<Version>` in `src/ScanIt/ScanIt.csproj` is new, the workflow also publishes a GitHub Release `v<Version>` with `ScanIt.exe` attached. To ship an update, bump the version and push.

## Project layout

```
src/ScanIt/
  Core/          network discovery, SNMP, eSCL client, PDF writer (platform-neutral)
  Scanning/      eSCL + WIA scanner devices, WIC image handling, auto-save
  UI/            theme + custom-drawn controls (buttons, dropdowns, toggles, cards)
  MainForm.cs    main window
  AppSettings.cs settings stored in %AppData%\ScanIt\settings.json
```

## Troubleshooting

- **No printers found**: make sure the PC and the printer are on the same network, and that you aren't on a guest Wi-Fi network that isolates clients. You can also try **Add by IP** (the IP is usually printed on the printer's network config page).
- **"Network scan: No"**: the printer doesn't expose eSCL. Install the vendor driver. The scanner will then appear in the scanner list as **[USB/Driver]**.
- **Scanner is busy**: another PC or the printer's own panel is using the scanner. Wait and try again.
