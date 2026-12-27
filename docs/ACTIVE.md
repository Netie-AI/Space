# Active map

What exists in this repo and where. Update when structure changes, not when state changes
- state lives in STATUS.md.

| Path | Role |
|---|---|
| `src/NetieSpace/` | WPF host (Space Quick Look + Edit-in-app document chrome, video NLE) |
| `src/NetieSpace/Apps/Shell/` | Netie PDF / Image / Video app processes: pre-mutex `AppEntry`, `AppIdentity` (AUMID table), `AppInstance` (per-app mutex + activation), `AppWindow` hosting `AppShell` (`HomeView`, `ToolPageView`, `AppTheme.xaml`), pure models, `AppSnapshot` (S50-E1) |
| `src/NetieSpace/Apps/Shell/Windows/` | `AppShortcuts` (Start Menu .lnk with AUMID), `AppRelaunch` (pin relaunch properties) |
| `scripts/check-tool-engines.ps1` | Shipping gate: fails a package that holds an AGPL engine; called by `publish.ps1` |
| `scripts/check-app-shortcuts.ps1`, `scripts/make-app-icons.py` | Independent shortcut reader; deterministic app icon generator |
| `THIRD-PARTY-NOTICES.txt` | Engine licences shipped with the package |
| `src/NetieSpace/Apps/Shell/PeekBridge.cs` | Peek to app hand-off: which app for a preview kind, and the argv |
| `scripts/check-app-shell.ps1` | Exe-level check on Windows: app snapshots, `--list-tools`, one real tool run (CI job `build (windows)`) |
| `src/NetieSpace/Apps/Tools/` | Tool contract: 91-entry catalog, `EngineProbes`, licence gate, `ToolRegistry` (reflection), `ToolRunner`, headless `ToolCli` (S50-E2) |
| `src/NetieSpace/Apps/Pdf/`, `Apps/Image/`, `Apps/Video/` | Tool providers found by reflection: 21 PDF, 11 image, 28 video runners. Code needing WPF / WIC / WinRT goes under a `Windows/` subfolder (PDF to JPG, OCR, PDF to PowerPoint, blur face, text to speech) |
| `src/NetieSpace/Views/PreviewWindow.xaml` | Peek glass vs light Edit chips vs `_pdfSpaceMode` docked document chrome (header/nav/ribbon/rail) |
| `src/NetieSpace/Assets/pdfjs/netie-viewer.html` | pdf.js page canvas + Fill overlays (HTML toolbar hidden in workbench) |
| `src/NetieSpace/Apps/Md/ReaderPage.cs` + `Assets/markdown/reader.html`, `viewer.css` | The peek page of every `.md` and DropConvert item. `viewer.css` is DropConvert's file, unchanged: update it by copying, Space's own rules (`sp-`) are in `reader.html` |
| `src/NetieSpace/Views/PreviewWindow.Reader.cs` | Host side of the reader: page messages, original PDF pages, Read, ask/send to AirGPT, send to Netie, the news line |
| `src/NetieSpace/Apps/Bridge/NetieDrop.cs`, `AirGptAsk.cs` | Send a file to Netie (Crew Files); ask the AirGPT on this PC when Space has no key |
| `src/NetieSpace/Apps/Md/DropConvertOutput.cs` | Finds DropConvert output: `X/X.md` or `.md`+`.assets` (pure; fixture `tests/fixtures/dropconvert/`) |
| `src/NetieSpace/Assets/markdown/md-editor.html` | Local markdown workbench (marked+KaTeX, outline, annotate). Edit click until auto-open (MD-1) |
| `src/NetieSpace/Assets/code-viewer/json-viewer.html` | JSON / jsonl peek tree (row 51). Default peek from ContentParserService; Edit stays pre code |
| `src/NetieSpace/Services/FillProfileStore.cs` | Local DPAPI Autofill profile (never uploaded) |
| `src/NetieSpace/Services/FillProfileHarvest.cs` | Save-time harvest held as a proposal until the user confirms |
| `src/NetieSpace/Views/FillProfileWindow.xaml` | My details (Settings + Fill rail) |
| `src/NetieSpace/Services/PdfEditService.cs` | PdfSharpCore bake (flatten text/stamps/highlights) |
| `native/netie-embed/` | Optional Rust sparse embeddings |
| `native/netie-pdf-detect/` | Rust snap-cell sidecar (`cargo build --release`) |
| `native/netie-pdf-form/` | Go AcroForm list/fill sidecar (`go build`) |
| `tools/convert_engine.py` | Share dest + watermark/protect/OCR |
| `license-api/` | Cloudflare Worker license + Stripe |
| `.github/workflows/security.yml` | OSV on lockfiles (new critical/high) and gitleaks --redact |
| `.gitleaks.toml` | Fixture-only allowlist for documented fake credentials |
| `scripts/register-open-with.ps1` | Additive HKCU Open with + Start Menu (no UserChoice steal) |
| `scripts/register-startup.ps1` | HKCU Run auto-start |
