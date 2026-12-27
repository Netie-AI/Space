# STATUS

**Hard cap: 60 lines.** Older narrative moves to CHANGELOG.md; it does not accumulate here.

## Now

1. **PDFSpace workbench (Edit in app)** -- same `NetieSpace.exe`. Space once = Quick Look
   peek. Double-tap Space on a PDF = workbench. Space in the editor does **not** leave
   or close (Esc closes, Done leaves). Peek: no Look Up/Add-to-Chat strip. Light Edit:
   equal chips, no teaching. Workbench: docked Acrobat-like WPF chrome, 120px WPF thumbs
   (HTML thumbs hidden), min 1100x720 (row 45 restored; row 48 overlay superceded).
   Chrome glue 8522 = light doc-app. `--edit PATH` opens
   the editor. Open with stays `--preview`. P7 PARK. FILL_ONLY.
2. **Open with Netie Space** -- additive HKCU right-click + Start Menu. Does not
   steal Word/Excel/PDF defaults. `scripts/register-open-with.ps1` from publish.
3. **Native hot paths (not a rewrite)** -- Rust `native/netie-pdf-detect` snap-cell
   (JS `detectCellAt` fallback). Go `native/netie-pdf-form` pdfcpu form-list/fill
   (`tools/netie-pdf-form/` when built). P7 whole-app rewrite stays parked.
4. **Stripe pay-first** -- Product `netie_space` / Price `price_1U8ckCFV5wcFod2faXiUCsaV`.
   Register `pending` until pay. Worker miss is `worker_unreachable`. You still
   put secrets. license-api route tests: `npm test` (91 vitest, local D1) in CI job `license-api`.
5. **Cert sign** -- xunit `PdfClassicXref`. UI `LoadPfx` EphemeralKeySet then
   PersistKeySet. Adobe Reader check still human.
6. **S50 + Wave 6 consolidated (`feat/s50-wave6-complete-suite`)** -- Windows xunit **1663
   passed, 0 failed, 0 skipped**; Linux shape 0 errors; all 9 `scripts/checks.d/*.ps1` lanes
   and Python contract gates PASS; `WinPdfRender` exact physical pixels on HiDPI displays.
7. **Tools** -- 91 catalog rows, **74 available on the Windows runner** (floor enforced in
   `scripts/check-app-shell.ps1` and `check-installer.ps1`). New: pdf-from-word/powerpoint/excel,
   pdf-scan, pdf-ocr (`*-ocr.pdf` `3 Tr` text layer), img-photo-editor, img-repair, WIC tif/webp.
   `--doctor [--json]` gives every engine a definite state.
8. **Apps** -- Netie PDF / Image / Video / MD (`--app md`, GFM + subfolder pics + print to PDF).
   Four Start Menu shortcuts; every icon checked before any shortcut is written.
9. **Install** -- per-user Inno Setup (`installer/NetieSpace.iss`, package.yml): silent
   install, tools, shortcuts, uninstall green on CI. Clean machine and upgrade unverified.
10. **Ecosystem & Light Share** -- `DropConvertClient` (`127.0.0.1:8790`, `wait=1`, sibling pics),
   Result Card + Peek More `Copy` / `Send to AirGPT` (Space#3 confirm) / `To Markdown`, FreeRoute (#336). #359 t6-7: `--peek-kind` Windows CI matrix; DropConvert/AirGPT say not-installed vs not-running.
11. **No AGPL** -- PyMuPDF/pymupdf4llm removed (pypdfium2, pikepdf, reportlab, svglib LGPL).
   CI python job installs them and fails on any SKIP line. Dev stress scripts still import it.
   **Bundled Python (DR-0003):** `publish.ps1` ships python.org 3.14 + `requirements-ship.lock` in `python\`;
   installed builds never use PATH python. CI `package.yml` smoke and clean machine unrun.
12. **Peek chrome + one theme (#346)** -- one title row holds zoom; second row only for find and PDF page. Peek,
   dialogs and web pages follow `NetieTheme`; one teal family for the four apps. Windows look unverified.
13. **Peek speed (#346)** -- keyboard hook on its own thread; Explorer selection off the UI thread (4 s limit).
14. **Wave 6 visual flows** -- PDF panels, Image before/after + crop + watermark, Video filmstrip (`vid-flow`).
    GIF + audio peek (#338): `vid-to-gif` studio; peek kind Audio plays and trims to a new file.
15. **Preview hotkey (SP-HK #347)** -- tray: Space / Ctrl+Space / Alt+Space / Shift+Space / Off (`Preview:Hotkey`).
16. **Reader + summary** -- every `.md` and DropConvert item opens in `reader.html` (DropConvert's `viewer.css`,
    `Apps/Md/ReaderPage.cs`): Contents / Pictures / Files left, original PDF page right. Summary strip and rail are gone;
    Summarize (or `Preview:AutoSummary`) answers in the chat panel. `Read` converts; `Send to Netie` = `Netie:Url`.
17. **Peek always-on-top setting (SP-TOP #353)** -- `Preview:AlwaysOnTop` (prefs.env, default on), tray
   "Keep preview on top". Off = normal z-order, no guard, raised without focus. Windows z-order check still human.
18. **Wave 6 shell, peek, MD flows** -- drop anywhere -> "Suggested for <file>", Ctrl+K/P/O, F1, recents; peek Left/Right ("3 of 12"), Ctrl+F, zoom, "?" sheet; MD history/color/settings. Judged by CI snapshots + `check-desktop.ps1`; real drag and theme switch unverified.

## Next

- EP FORM in pdf.js: widgets are on **page 2** (page 1 empty). 37 widgets glued Fit/scroll/zoom 2 (wrap-rel x~0.05865). Copy gitignored. Still open: other pages, WPF host, PPTX (no soffice), Rotate90 not process-tested. P7 PARK.
- Space#3 OPEN: disclose-first shipped (tray Cloud AI notice + Cloud: chip). Do not silent-ungate; do not close by deleting the four paths. ChatPanel widget API still waits #3. FILL_ONLY this wave.
- Space stays PDF-local. Markdown PRD-001: outline/annotate/system-theme/`mdAsk` live in `md-editor.html`. Click Edit on a `.md` (auto-open waits row 45). Host is AirGPT. JSON peek tree (row 51) is `Assets/code-viewer/json-viewer.html` via `ContentParserService` - PreviewWindow frozen. Self-checks: `scripts/check-pdf-bbox-glue.ps1`, `check-widget-align.ps1`, `check-multieditor-assets.ps1`, `check-acrobat-chrome.ps1`, `check-json-viewer.ps1`.
- Human Windows Export (`docs/HUMAN_PILLAR1_TEST.md`). Stripe `4242`. Adobe on cert PDF.
- Parked: Comfy GPU (code-ready local client; live GPU still human), P7 rewrite (`docs/HUMAN_PARKED.md`). Hex editors. Object memory (22-24). Chatspace widget fill (25/31/34/38/39) waits Space#3. Suite packing (35) PARK. iLove cloud (29-30) PARK. Compress/page-numbers/crop PARK this wave (41). OnlyOffice AGPL BAN. DeepSeek Harness BAN as orchestrator.
