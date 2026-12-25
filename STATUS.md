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
   Result Card + Peek More `Copy` / `Send to AirGPT` (Space#3 confirm) / `To Markdown`, FreeRoute (#336).
11. **No AGPL** -- PyMuPDF/pymupdf4llm removed (pypdfium2, pikepdf, reportlab, svglib LGPL).
   CI python job installs them and fails on any SKIP line. Dev stress scripts still import it.
12. **Peek chrome (S50 wave 5)** -- header is one row, secondary actions in a More sheet, Fit never
   enlarges, tooltips guarded, summary hidden for pictures/clips, configurable caret-safe hotkey.
13. **Wave 6 visual flows** -- PDF panels (`Apps/Shell/Panels/Pdf/`), Image live before/after + crop +
   watermark pad (`Apps/Shell/Panels/Image/`), Video filmstrip + presets (`vid-flow`).
14. **GIF + audio peek (#338)** -- `vid-to-gif` stacks stills (loop, boomerang, caption). GIF studio
   reverses, boomerangs, loops, captions. Peek kind Audio plays and trims to a new audio file.
15. **Preview hotkey (SP-HK #347)** -- tray "Preview hotkey": Space / Ctrl+Space / Alt+Space /
   Shift+Space / Off, per-user `Preview:Hotkey` in prefs.env. Logic under xunit; feel is a human check.
16. **AI summary (SP-SUM)** -- Off by default (`Preview:AutoSummary` in prefs.env, tray toggle).
    Summarize asks on demand. Prompt = concrete facts + detected document language; user override wins.
17. **Peek always-on-top setting (SP-TOP #353)** -- `Preview:AlwaysOnTop` (prefs.env, default on), tray
   "Keep preview on top". Off = normal z-order, no guard, raised without focus. Windows z-order check still human.
12. **Peek chrome (S50 wave 5, PR into the integration branch)** -- header is one row, secondary
   actions in a More sheet, Fit never enlarges, tooltips guarded, summary hidden for pictures and
   clips. Verified only by the desktop job screenshots; video pane cause is read from `[video]` log lines.
13. **Shell UX (S50 wave 6, lane W6-5)** -- drop a file anywhere: "Suggested for <file>" first; Ctrl+K/Ctrl+P quick search, Ctrl+O, Alt+Left, F1; recent files with thumbnails and recent tools per app; human error sentences with one button and a Details fold; window size remembered; light/dark follows Windows. Verified by the CI snapshot pictures and `shell-flow.ps1`; a real drag and theme switch are unverified.
13. **Peek flow (S50 wave 6, PR into the integration branch)** -- Left/Right step files (wrap, "3 of 12"),
   Ctrl+F find with count, Ctrl+C, Ctrl +/-/0, PDF "Page 7 / 40" and Home/End, "?" cheat sheet, skeleton,
   `[peek] open-to-content` log line. Order is natural name order, not the Explorer view sort. Judged only by
   `check-desktop.ps1` (flow-*.png, open-to-content.json).

## Next

- SP-PEEK #348: DropConvert folder / `.md`+`.assets` peek renders md with local pictures (`DropConvertOutput.cs`). Linux xunit only; Windows look is a human check. :8790 chip via `DropConvertClient` (#352).
- EP FORM in pdf.js: widgets are on **page 2** (page 1 empty). 37 widgets glued Fit/scroll/zoom 2 (wrap-rel x~0.05865). Copy gitignored. Still open: other pages, WPF host, PPTX (no soffice), Rotate90 not process-tested. P7 PARK.
- Space#3 OPEN: disclose-first shipped (tray Cloud AI notice + Cloud: chip). Do not silent-ungate; do not close by deleting the four paths. ChatPanel widget API still waits #3. FILL_ONLY this wave.
- Space stays PDF-local. Markdown PRD-001: outline/annotate/system-theme/`mdAsk` live in `md-editor.html`. Click Edit on a `.md` (auto-open waits row 45). Host is AirGPT. JSON peek tree (row 51) is `Assets/code-viewer/json-viewer.html` via `ContentParserService` - PreviewWindow frozen. Self-checks: `scripts/check-pdf-bbox-glue.ps1`, `check-widget-align.ps1`, `check-multieditor-assets.ps1`, `check-acrobat-chrome.ps1`, `check-json-viewer.ps1`.
- Human Windows Export (`docs/HUMAN_PILLAR1_TEST.md`). Stripe `4242`. Adobe on cert PDF.
- Parked: Comfy GPU (code-ready local client; live GPU still human), P7 rewrite (`docs/HUMAN_PARKED.md`). Hex editors. Object memory (22-24). Chatspace widget fill (25/31/34/38/39) waits Space#3. Suite packing (35) PARK. iLove cloud (29-30) PARK. Compress/page-numbers/crop PARK this wave (41). OnlyOffice AGPL BAN. DeepSeek Harness BAN as orchestrator.
