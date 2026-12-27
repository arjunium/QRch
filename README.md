# QRch — offline link-to-QR app for Windows

A native C# / WPF desktop app on **.NET 10** that turns links into QR codes locally using the
[QRCoder](https://www.nuget.org/packages/QRCoder/1.10.0) NuGet package.

## Features

- **Live preview** updates as you type (short debounce, no lag).
- **Automatic `https://`**: typing `example.com` encodes `https://example.com`; an existing `http://` or `https://` is preserved.
- **Save as PNG** (crisp 14 px/module with quiet zone, default filename derived from the domain) and **Copy to clipboard** (PNG + image formats). `Ctrl+S` also saves.
- **Friendly messages** for empty input, spaces/invalid links, and links over the QR byte limit (2,331 UTF-8 bytes at error-correction level M).
- **Dark theme**: modern slate/indigo dark UI across both the app and installer; QR codes keep a white background so they scan reliably.
- **Responsive layout**: two-column card layout on wide windows, stacked single-column layout below 760 px, with scrolling so nothing is clipped.
- **100% offline**: the app never opens a network connection, never fetches or follows the URL, and has no analytics, tracking, or telemetry. Its only third-party dependency is QRCoder.

## How to run

### Option 1 — Installer (recommended)

Double-click:

```
artifacts\QRch-Installer.exe
```

- No admin rights and no internet connection required (the .NET 10 desktop runtime is bundled).
- Choose the install folder (default: `%LOCALAPPDATA%\Programs\QRch`) and whether to create Start Menu / Desktop shortcuts.
- Appears in **Settings → Apps → Installed apps**; uninstall from there, from `Uninstall.exe --uninstall` in the install folder, or by reopening the installer and clicking **Uninstall**.

### Option 2 — Portable folder

Run `artifacts\app\QRch.exe` (keep the companion `*_cor3.dll` files in the same folder).

> Both the installer (~132 MB) and portable app (~64 MB folder) are self-contained, so .NET does not need to be installed on the target PC.

## Build from source

Requires the .NET 10 SDK with WPF (Windows).

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

This publishes the app, embeds it into the installer, and produces:

- `artifacts\QRch-Installer.exe` — the .exe installer
- `artifacts\app\` — portable self-contained app
- `artifacts\app-dir\` — unpacked self-contained app files
- `artifacts\installer\QRch.Setup.exe` — installer build output

To just build the solution:

```powershell
dotnet build QRch.slnx -c Release
```

## Automated checks

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\ui-test.ps1          # live UI behavior, clipboard, Save PNG, resizing
powershell -ExecutionPolicy Bypass -File .\tools\installer-test.ps1   # install, shortcuts, registry, launch, uninstall
```

## Project layout

| Path | Purpose |
| --- | --- |
| `QRch/` | WPF app (.NET 10, `QRCoder` 1.10.0) |
| `QRch/QrService.cs` | URL normalization, validation, UTF-8 PNG generation |
| `QRch/MainWindow.xaml(.cs)` | Responsive UI, live preview, save/copy actions |
| `QRch.Setup/` | WPF .exe installer with embedded compressed app payload |
| `build.ps1` | End-to-end build & publish script |
| `tools/make-icon.ps1` | Generates `QRch/Assets/app.ico` |
