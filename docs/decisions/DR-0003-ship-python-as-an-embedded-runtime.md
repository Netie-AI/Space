---
status: accepted
date: 2026-12-02
decision-makers: founder
---

# DR-0003 - Ship Python as an embedded runtime

Implements option C of DR-0002 ("a Python runtime inside the package"). Routed as a packaging
question in PRD ledger row 54 (draft). Accepted by the founder in session on 2026-12-02 with the
Lean tier ("Lean, build it").

## Context and Problem Statement

The installed app has no Python, so the features that run `tools/convert_engine.py` do not work
on a customer PC. Those are parts of the Word, PowerPoint and Excel previews in peek (PDFs are
drawn by pdf.js and are not affected), Convert to Markdown, Share and Export
as PDF/Word/HTML, the Merge and Organize windows, and PDF watermark, protect, unlock and OCR.
Remove background (`tools/remove_bg.py`) is in the same position. What happens today, checked in
the code on 2026-12-02:

- `package.yml` runs `publish.ps1 -NoRegister`. That copies `tools\` into the package but no
  Python. `ConversionService` then starts `python` from PATH (`PythonLocator.Resolve`). On a stock
  Windows 11 PC that is the Microsoft Store alias, which runs nothing. On a PC that has Python,
  it is the user's own interpreter without our packages.
- The engine probes have no PATH fallback, so `img-remove-bg` reports its engine as missing.
- `-IncludeVenv` cannot fix this. A venv's `python.exe` loads the base interpreter named in
  `pyvenv.cfg` (`home`). The repo `.venv` names `C:\Program Files\Python314`, which is not on a
  customer PC; it is not even on the founder's laptop, where conversion failed until a `.venv313`
  was made. That venv also holds PyMuPDF, so the AGPL gate stops the publish, by design (DR-0002).
- `requirements.txt` pins `pdfmd>=1.6.0`. The only release of pdfmd is 0.2.1, described on PyPI
  as "Convert PDF files to Markdown using pymupdf4llm". So `pip install -r requirements.txt` fails
  on every Python version, and loosening the pin would pull in an AGPL engine.
- Size and speed. The full requirement set installs 333 MB in 53 packages, measured from
  `.venv313`. Two optional libraries cause most of it: pptx2md brings scipy, numpy and rapidfuzz,
  and markitdown brings magika, onnxruntime and numpy. Every conversion starts a new Python
  process, and on a PC short of memory importing markitdown took 59 to 64 s per conversion
  (CHANGELOG 2026-12-01).

## Considered Options

- A. Keep `-IncludeVenv`. Rejected: not portable, and blocked by the gate.
- B. Ask users to install Python. Rejected: the Store alias catches most people, versions drift,
  and it is a support load.
- C. **Python embeddable package** (python.org `python-3.14.N-embed-amd64.zip`, about 20 MB
  unpacked) in `dist\NetieSpace\python\`, with wheels installed into it at build time. Private
  to the app: no registry, no PATH change, works with the per-user install.
- D. Freeze the engine into one exe (PyInstaller or Nuitka). Heavier build, antivirus false
  positives with PyInstaller, and every conversion still starts a large exe. Revisit only if C
  shows a problem.
- E. Port every Python path to C#. That is the long-term direction of DR-0002 option B, but
  mammoth, pdfplumber and pikepdf have no C# equivalent today.

## Decision Outcome

C, with a lean package set, on **Python 3.14** (3.14.10 at build time).

Amended on 2026-12-02 while building. The plan first said 3.13, because every wheel had
installed on 3.13.15 on this laptop. But python.org's last Windows build of 3.13 is 3.13.17
(21 Oct 2026). 3.13.18 (25 Oct 2026) and all later 3.13 releases are security fixes as source only,
so a bundled 3.13 could never take another fix. 3.14 still gets Windows builds. All 23 locked wheels
have cp314 win_amd64 or abi3 builds (downloaded and hash-checked on 2026-12-02), and the engine
already runs on 3.14 on the founder's other PC (the repo `.venv`).

### What ships (founder picked Lean)

| Tier | Packages | Size on disk (with Python) | Gives up |
|---|---|---|---|
| **Lean (chosen)** | mammoth, markdownify, pdfminer.six, pdfplumber, pypdfium2, pikepdf, reportlab, svglib, Pillow, markdown, plus dependencies (23 in total) | about 92 MB planned; 104.5 MB built, with bytecode | markitdown and pptx2md, replaced in phase 2 below |
| With markitdown | Lean plus markitdown[pdf] | about 240 MB | pptx2md (the engine falls back to its own python-pptx slide text) |
| Everything | `requirements.txt` without pdfmd | about 350 MB | nothing, but carries scipy and onnxruntime and their import time |

- `openai` is in `requirements.txt` but nothing in `tools\` imports it, so it does not ship.
- Every Lean package is MIT, BSD, Apache, HPND, MPL-2.0 (pikepdf) or LGPL (svglib, pure Python
  and replaceable), as DR-0002 requires.
- Not in any tier: rembg and its model for Remove background (about 170 MB, downloaded from GitHub
  on first use). It stays an honest "engine missing" until it has its own decision.

### Phase 0: requirements (small; no package change)

1. Remove `pdfmd` from `requirements.txt`, and remove `via_pdfmd` from the engine. It never
   installs, and its backend is AGPL.
2. Add `markdownify` as a direct requirement. The DOCX-to-Markdown path imports it, and it was
   only present through markitdown. Done on 2026-12-02.
3. Split the requirements. `requirements.txt` stays the dev set. A new `requirements-ship.txt`
   holds the chosen tier, and `requirements-ship.lock` pins exact versions with hashes (`uv pip
   compile --generate-hashes` or pip-tools).

### Phase 1: build and wire the runtime

1. **`scripts/build-python-runtime.ps1 -Dist <dist>`**:
   - Download `python-3.13.N-embed-amd64.zip` and check its SHA-256 against a value pinned in
     the script. Unzip it to `<dist>\python\`.
   - Edit `python313._pth` to list `python313.zip`, `.` and `Lib\site-packages`, and to enable
     `import site`.
   - Install the wheels with `pip install --only-binary=:all: --no-deps --require-hashes -r
     requirements-ship.lock --target <dist>\python\Lib\site-packages --platform win_amd64
     --python-version 3.13 --implementation cp`, using the CI's full CPython of the same patch.
   - Precompile with the embedded interpreter (`python\python.exe -m compileall -q`) over
     `Lib\site-packages` and `tools\`, so the first conversion does not pay for compiling.
   - Write each wheel's licence and Python's own licence into `THIRD-PARTY-NOTICES.txt`, generated
     from the installed metadata.
   - Fail when `python\` is over 150 MB or any path in it is longer than 180 characters.
2. **`publish.ps1`**:
   - Replace `-IncludeVenv` with a runtime step that is on by default for packages (an
     `-NoPython` switch for quick dev builds). Keep it before the AGPL gate.
   - Stop copying `tools\__pycache__`; it holds stale 3.13 and 3.14 bytecode today.
   - Update `tests/test_tool_engines_gate.py`, which pins "after the .venv copy, before the
     launcher", to the new step name.
3. **App** (`PythonLocator`, `ConversionService`, `BackgroundRemovalService`, `EngineProbes`):
   - The first candidate is `<app folder>\python\python.exe`, accepted when a `python3*._pth` sits
     beside it.
   - Repo venvs stay as dev candidates.
   - In an installed build (no repo root found), never fall back to PATH `python`. Report the
     conversion engine as missing instead of starting the Store alias.
   - The `._pth` file puts Python in isolated mode, so a user's own `PYTHONHOME`, `PYTHONPATH` or
     user site-packages cannot leak in. `convert_engine.py` already adds its own folder to
     `sys.path` (lines 33-35), which isolated mode no longer does.
4. **Installer**: it copies the whole package folder, and uninstall already deletes `{app}`
   (`[UninstallDelete]`), including any bytecode written at run time. One change, found while
   building: `[Files]` copied the repo's `THIRD-PARTY-NOTICES.txt` over the package's copy, which
   would have dropped the generated Python package list. That second copy is gone.

### Phase 2: drop markitdown from the shipped set (Lean tier only)

- HTML to Markdown: call markdownify directly (what markitdown uses inside).
- PDF to Markdown with tables: call pdfplumber directly, page by page, after the pdfium text
  layer, keeping the scan short-circuit added on 2026-12-01.
- Pictures: the existing `image-stub` fallback. Other formats markitdown used to cover: LibreOffice
  when present, otherwise a clear "no converter" error.
- Tests: one fixture per format, comparing the Lean output with today's markitdown output in
  `tests/test_convert_engine.py`. Tables, headings and reading order must match.

### Built on 2026-12-02 (phases 0 to 2)

- `requirements-ship.txt` pins the Lean set at the versions the tests ran on. `requirements-ship.lock`
  is compiled for 3.14 with hashes, 23 packages. `requirements.txt` is the dev set, without pdfmd.
- `scripts/build-python-runtime.ps1` does phase 1 step 1 as written. It also checks that the
  packages import with junk `PYTHONHOME` / `PYTHONPATH` set. The import check found
  `sys.flags.isolated` set, so the `._pth` file does isolate. One run on this laptop took 2 min:
  2,154 files, 104.5 MB, under the 150 MB limit.
- `publish.ps1` builds it by default (`-NoPython` skips it, `-IncludeVenv` is gone) before the gate.
  The gate scanned the result: 2,392 entries, 0 banned. `package-release.ps1` and the README follow.
- The app looks for the bundled Python first. An installed build (no `NetieSpace.sln` above the exe)
  that has no `python\` folder reports the engine as missing. It no longer starts PATH python.
  Remove background says plainly that rembg is not included.
- Phase 2: the engine calls pdfplumber (tables, page by page, text outside the tables in reading
  order) and markdownify (HTML) directly. markitdown remains only as a later fallback when it is
  installed (dev). On the same ruled-table PDF, markitdown wrote the cells as loose lines after the
  closing paragraph. The direct path writes a pipe table in place.
- PPTX to Markdown reads the slide XML: titles as headings, other paragraphs as a list, tables
  as pipe tables. It replaces the plain per-slide text fallback that was there. It runs first: in
  a dev checkout pptx2md was tried before it, and importing pptx2md took 94 s on this laptop to
  return nothing. A deck with no slide text goes straight to the picture path. Slides follow
  `presentation.xml`. The old sorted file list put slide10 before slide2, in the peek preview too.
- `scripts/smoke-python-runtime.py` passed all 9 cases with the bundled 3.14.10, PATH cut to the
  Windows folders and junk `PYTHONHOME` / `PYTHONPATH`: DOCX with a picture to Markdown, text PDF to
  Markdown and to HTML (a real `<table>`), scanned PDF to Markdown and HTML, HTML to Markdown, PPTX
  to Markdown, and PDF protect then unlock. Each conversion took 1 to 7 s, against the 59 to 64 s
  markitdown import this laptop paid before.
- `NetieSpace.exe --doctor --json` was run from a copy of the build placed beside the scratch
  package, with no `NetieSpace.sln` above it. It shows pikepdf present through the bundled runtime.
- Not yet run: `package.yml` on CI, and the clean-machine install below.

### Later, each needing its own decision

- Remove background (rembg and its model).
- A long-lived engine process instead of one Python process per conversion.
- ReadyToRun in `publish.ps1`.

## Consequences

Positive:
- Every conversion feature works on a PC that has never had Python.
- No dependency on the user's interpreter or on the Store alias.
- The package is about 92 MB larger, not 350 MB.
- Without onnxruntime, conversions start in seconds.

Negative:
- Python patch releases are now ours to ship. Bump the pinned version and hash in the build
  script, and add it to the release checklist; Dependabot does not see it.
- Phase 2 must prove that PDF tables and HTML come out as well as through markitdown.

## Confirmation

- **package.yml smoke step**, on the built package with every other Python removed from PATH and
  `PYTHONHOME` and `PYTHONPATH` pointing at empty folders:
  - `python\python.exe tools\convert_engine.py` converts the fixtures: DOCX with a picture to
    Markdown, a text PDF and a scanned PDF to Markdown and HTML, HTML to Markdown, and PDF protect
    then unlock.
  - `NetieSpace.exe --doctor --json` shows pikepdf present through the bundled runtime.
- **The AGPL gate** passes on the package. Its `-SelfTest` still fails on planted PyMuPDF.
- **Clean machine**: install into Windows Sandbox or a fresh VM, then run peek on a DOCX, a PDF
  and a PPTX, Convert to Markdown, and Share then Export as PDF. Uninstall leaves no `{app}` folder.
  STATUS lists a clean-machine install as unverified, so this also closes that gap.
