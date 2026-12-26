<p align="center">
  <img src="docs/covertiarch.png" width="88" alt="CovertiArch icon">
</p>

<h1 align="center">CovertiArch</h1>

<p align="center">
  Offline Windows desktop app for image conversion, compression, PDF editing, and Office to PDF.<br>
  Documents stay on your PC.
</p>

Windows desktop app for editing and converting images, PDFs and Office files. CovertiArch processes documents locally without web views, cloud services or telemetry.

## Appearance

Select **Dark mode** at the bottom of the sidebar to switch both windows instantly. Light mode is the default. CovertiArch remembers the setting in `%LOCALAPPDATA%\CovertiArch\theme.txt`. The theme leaves document colors and exports unchanged.

## Document tools in 1.3.0

- **Split PDF**: leave ranges blank to save every page separately. Enter `1-3, 5, 7-9` to export three PDFs per input. Invalid ranges are rejected before writing that file. Cancel keeps completed parts.
- **Edit PDF**: add PDFs, choose an output folder and select **Open editor**. Review each document in turn. Move, rotate, delete or duplicate pages. Place text with a click, draw with the pen, drag to highlight, or drag a rectangle and choose an image (including a signature image). Use **Undo** or Ctrl+Z, zoom to inspect changes and **Save copy**. Added marks become page content.
- **Replace existing text** changes matching basic Latin text runs on the current page. Matching is case sensitive. Custom fonts, text split between runs, outlined text and scans may not be editable. Text does not reflow. Check the preview for overlap and missing glyphs. This feature does not perform OCR.
- **Crop PDF** opens the same editor with Crop selected. Draw a rectangle around what to keep. Check **Crop all pages** first to reuse the same relative area across the document. Cropping hides margins and is **not secure redaction**. Editing or splitting can remove signatures, bookmarks and interactive features.
- **Office to PDF**: add `.doc`, `.docx`, `.xls`, `.xlsx`, `.ppt` or `.pptx` files. Automatic tries the matching local Microsoft desktop app first, then LibreOffice. You can also choose an engine explicitly. Install LibreOffice in its standard Windows location or put its `program` directory on PATH. Neither suite is bundled. Formatting depends on the engine and installed fonts.

Use trusted Office documents only. External applications have their own privacy settings, policies and handling of linked content. Close other copies before converting. Office dialogs may need attention and cancel takes effect after an active Office call returns. The optional `packaging/office-smoke.ps1` developer test creates DOCX, XLSX and PPTX samples using installed Office, then converts and reads them back. Use `-Engine LibreOffice` to test that engine.

## PDF input and compression in version 1.2.0
- **Convert:** Add one or more PDFs. Choose JPG, PNG or WebP and 36–600 DPI (default 150). Each page becomes a separate file such as `report_page_001.png`. Large pages may need a lower DPI. Cancel keeps completed pages.
- **Compress:** The KB limit applies to each whole PDF. The app first compresses streams and embedded images while keeping text and links. If that fails to fit, **Allow image-only PDF if needed** (on by default) lets the app render all pages at progressively lower quality and resolution, including grayscale for very small targets. Image-only copies lose search, text selection, links and interactive forms. Very small copies may be unreadable. Uncheck this option to require text preservation.
- The app saves `report_compressed.pdf` only when the entire output fits and the result is smaller. Some targets cannot hold all pages even at minimum quality. Hover over a row for the result or smallest size found. Originals are untouched.
- **Merge to PDF:** Mix PDFs and images. Each PDF contributes all its pages at its position in the list. Reorder files before processing. The quality slider applies to standalone images.
- **Resize** takes images only. Convert PDF pages to images first if needed.
- Password prompts and signature preservation are unsupported. Keep the original signed document. Merging imports pages; document-level features such as bookmarks and interactive forms may not carry over.

## Stack
- C#, .NET 10, WPF (built-in Fluent theme)
- MVVM with CommunityToolkit.Mvvm
- Magick.NET-Q8-AnyCPU for image processing
- Windows.Data.Pdf for rendering and PDFsharp 6.2.4 for document editing
- xUnit for tests
- Processing logic lives in `src/CovertiArch.Core`, completely separate from the WPF UI (`src/CovertiArch.App`).

## Windows x64 release
Both packages in `artifacts/release` include .NET 10 and Magick.NET and work offline on Windows 10 build 19041 or newer (x64).

- **Installer:** Run `CovertiArch-1.3.1-win-x64-Setup.exe`. It installs for the current user under `%LOCALAPPDATA%\Programs\CovertiArch`, adds a Start Menu shortcut and offers an optional desktop shortcut. Remove it through Settings → Apps → Installed apps.
- **Portable:** Extract `CovertiArch-1.3.1-win-x64-Portable.zip` and launch `CovertiArch.App.exe`.
- The packages are unsigned. Windows may display a publisher warning. Compare `Get-FileHash` results with the accompanying SHA256 text file to check for file corruption.

##  Images to PDF
- Select **Merge to PDF** in the left sidebar
- Reorder the file list with the **Move up / Move down** buttons or by dragging rows
- Set the PDF file name (default `images.pdf`) and embedded image quality
- One image per page in list order; each page uses the image's own dimensions (no cropping or forced page size)
- Unreadable images are skipped with a clear error in their row, and the remaining images still go into the PDF
- Existing PDFs are never overwritten; a suffix such as `_1` is added

##  Resize
- Select **Resize** in the left sidebar
- Unit: **Pixels**, **Centimeters**, or **Inches** (physical units converted using the DPI setting)
- Width / Height, DPI (also written to the output file's resolution metadata), **Lock aspect ratio** checkbox
- With the lock on, enter one dimension (leave the other 0) or a bounding box; with the lock off, both dimensions are applied exactly
- Output format: **Keep original** (HEIC falls back to JPG), JPG, PNG, or WebP; quality slider for JPG/WebP
- All previous guarantees apply (multi-file, background, cancel, no overwrites, EXIF orientation, white background for JPG, error isolation)

##  Compress to target size
- Select **Compress** in the left sidebar
- Enter a max size in KB (1 KB = 1024 bytes) or click presets **20 / 50 / 100 / 200 KB**
- Output is always JPG; quality is binary-searched for the highest value that fits without going below quality 40
- If quality 40 still does not fit, dimensions are reduced step by step (85% per step, preserving aspect ratio) until the target fits
- All Phase 1 guarantees apply (multi-file, background, cancel, no overwrites, EXIF orientation, white background, error isolation)

##  App shell + Convert
- Left sidebar: Convert, Compress, Resize, Merge to PDF, Split PDF, Edit PDF, Crop PDF and Office to PDF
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
Or launch `src/CovertiArch.App/bin/Debug/net10.0-windows10.0.19041.0/CovertiArch.App.exe` after building with `dotnet build CovertiArch.slnx`.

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
