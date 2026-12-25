# CovertiArch

Offline Windows desktop app for image conversion and compression. No web views, no cloud services, no telemetry — files never leave the PC.

## Stack
- C#, .NET 10, WPF (built-in Fluent theme)
- MVVM with CommunityToolkit.Mvvm
- Magick.NET-Q8-AnyCPU for image processing
- xUnit for tests
- Processing logic lives in `src/CovertiArch.Core`, completely separate from the WPF UI (`src/CovertiArch.App`).

## Phase 5 — Windows x64 release
Both packages in `artifacts/release` include .NET 10 and Magick.NET and work offline.

- **Installer:** Run `CovertiArch-1.0.0-win-x64-Setup.exe`. It installs for the current user under `%LOCALAPPDATA%\Programs\CovertiArch`, adds a Start Menu shortcut and offers an optional desktop shortcut. Remove it through Settings → Apps → Installed apps.
- **Portable:** Extract `CovertiArch-1.0.0-win-x64-Portable.zip` and launch `CovertiArch.App.exe`.
- The packages are unsigned. Windows may display a publisher warning. Compare `Get-FileHash` results with the accompanying SHA256 text file to check for file corruption.

## Phase 4 — Images to PDF
- Select **Images to PDF** in the left sidebar
- Reorder the file list with the **Move up / Move down** buttons or by dragging rows
- Set the PDF file name (default `images.pdf`) and embedded image quality
- One image per page in list order; each page uses the image's own dimensions (no cropping or forced page size)
- Unreadable images are skipped with a clear error in their row, and the remaining images still go into the PDF
- Existing PDFs are never overwritten; a suffix such as `_1` is added

## Phase 3 — Resize
- Select **Resize** in the left sidebar
- Unit: **Pixels**, **Centimeters**, or **Inches** (physical units converted using the DPI setting)
- Width / Height, DPI (also written to the output file's resolution metadata), **Lock aspect ratio** checkbox
- With the lock on, enter one dimension (leave the other 0) or a bounding box; with the lock off, both dimensions are applied exactly
- Output format: **Keep original** (HEIC falls back to JPG), JPG, PNG, or WebP; quality slider for JPG/WebP
- All previous guarantees apply (multi-file, background, cancel, no overwrites, EXIF orientation, white background for JPG, error isolation)

## Phase 2 — Compress to target size
- Select **Compress to target size** in the left sidebar
- Enter a max size in KB (1 KB = 1024 bytes) or click presets **20 / 50 / 100 / 200 KB**
- Output is always JPG; quality is binary-searched for the highest value that fits without going below quality 40
- If quality 40 still does not fit, dimensions are reduced step by step (85% per step, preserving aspect ratio) until the target fits
- All Phase 1 guarantees apply (multi-file, background, cancel, no overwrites, EXIF orientation, white background, error isolation)

## Phase 1 — App shell + Convert
- Left sidebar: Convert, Compress to target size, Resize, Images to PDF
- Center: drag-and-drop area and file list (name, size, dimensions, status, message)
- Right: Convert settings (output JPG / PNG / WebP, quality sliders)
- Bottom: output folder, progress bar, Process and Cancel buttons

Behavior:
- Multiple files supported; drop files or a folder
- Never overwrites or modifies originals; adds `_1`, `_2`, ... suffix when a name exists
- Background processing keeps the UI responsive; Cancel stops the batch
- One failed file does not stop the batch; error shown in its row
- EXIF orientation respected; transparent images flattened onto a white background for JPG
- Spaces and non-English characters in paths supported
- JPG, PNG, WebP, HEIC input (HEIC decoding verified with Magick.NET-Q8-AnyCPU 15.1.2); JPG, PNG, WebP output

## How to run
With .NET 10 SDK installed:
```
dotnet run --project src/CovertiArch.App/CovertiArch.App.csproj
```
Or launch `src/CovertiArch.App/bin/Debug/net10.0-windows/CovertiArch.App.exe` after building with `dotnet build CovertiArch.slnx`.

Run tests:
```
dotnet test CovertiArch.slnx
```

## Rebuild the release
From the repository root on Windows with the .NET 10 SDK and Inno Setup 7:
```powershell
.\packaging\release.ps1 -Dotnet "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe" -Compiler "$env:LOCALAPPDATA\InnoSetup7\ISCC.exe"
```
Adjust paths for your machine. The script builds, runs the tests, publishes the self-contained executable, collects dependency notices, and creates the installer, ZIP and SHA256 file. The app project sets the release version. Generated packages stay outside Git.
