# S50 + Wave 6 Complete Suite Findings (2026-12-02)

- **Keywords**: `img-photo-editor`, `img-repair`, `wic-tiff-webp`, `vid-to-gif`, `vid-gif-editor`, `audio-peek-338`, `pdf-ocr-337`, `pdf-cms-339`, `pdf-from-office`, `pdf-scan`, `dropconvert`, `airgpt-light-share`, `openvault-freeroute-336`
- **Main idea**: Consolidated all 5 parallel lanes + Wave 6 visual flows onto `origin/main` (`a6452cc`), raising available Windows local tools from 68 to 74 of 91 with zero AGPL and zero ImageSharp 3.x.

## Key Engineering & Contract Findings

1. **DropConvert HTTP + Watch-Folder Contract (`127.0.0.1:8765`)**:
   - `POST /api/convert?name=<file>&wait=1` with `X-DropConvert-Token` (`%LOCALAPPDATA%\DropConvert\api-token.txt`) returns `{ folder, file, md, ok, warnings, markdown }` and writes sibling images under `<watchDir>\<folder>\<md>`.
   - `PreviewWindow` passes `@base` in `setMarkdown` so `md-editor.html` (`bindAssets`) resolves relative DropConvert image assets offline.
2. **Image Editor, Repair & Live Preview Performance**:
   - `ImageFlow.ToPng` default `PngFilterMethod.Adaptive` runs 5 filter passes per row (~185 ms on 960 px noisy images in Debug). Setting `FilterMethod = PngFilterMethod.None` with `PngCompressionLevel.BestSpeed` cuts in-memory preview frame encoding 3-4x without changing saved outputs.
   - `WicImageBridge` decodes `.tif`/`.tiff`/`.webp` via inbox Windows WIC while keeping `SixLabors.ImageSharp` pinned at `1.0.4` (Apache-2.0).
3. **GIF Studio & Audio Peek (`#338`)**:
   - `vid-to-gif` accepts multi-image stills (`concat` demuxer, even dimensions, two-pass `palettegen`/`paletteuse`, Netscape loop extension, `boomerang`, `text`) as well as video clips.
   - `.mp3`, `.wav`, `.m4a`, `.aac`, `.flac`, `.ogg` map to `PreviewKind.Audio` (`PeekBridge` -> Netie Video) with non-destructive FFmpeg `TrimAsync` (`SiblingOutput` preserves original audio extension and bytes).
4. **Searchable PDF OCR (`#337`), Strict CMS (`#339`), Office-to-PDF & Scan-to-PDF**:
   - `PdfSearchableOcr` appends an invisible `3 Tr` word layer positioned from WinRT `OcrWord.BoundingRect` into `*-ocr.pdf` without re-encoding page images; Python `convert_engine.py` `pdf_ocr` uses `pypdfium2` + Tesseract + `pikepdf` (no `ocrmypdf`).
   - `PdfScanTool` uses an `O(W*H)` summed-area integral image for `doc-clear` illumination normalization and adaptive B/W thresholding.
   - `markitdown 0.0.2` defines `FileConversionException(BaseException)`; `via_markitdown` must catch `BaseException` (re-raising `KeyboardInterrupt`/`SystemExit`) so legacy `.doc`/`.xls` fall through to `soffice`.
