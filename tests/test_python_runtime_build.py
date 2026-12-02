"""Contract: the package carries its own Python, built from a locked, licence-clean set (DR-0003).

PowerShell does not run on the Linux gate, so this pins the source shape of
scripts/build-python-runtime.ps1, its call from scripts/publish.ps1, and the content of
requirements-ship.txt / requirements-ship.lock. The build itself is proven on Windows by
package.yml (build, then scripts/smoke-python-runtime.py on the package).
"""
from __future__ import annotations

import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
BUILD = ROOT / "scripts/build-python-runtime.ps1"
SMOKE = ROOT / "scripts/smoke-python-runtime.py"
PUBLISH = ROOT / "scripts/publish.ps1"
SHIP = ROOT / "requirements-ship.txt"
LOCK = ROOT / "requirements-ship.lock"
PACKAGE_YML = ROOT / ".github/workflows/package.yml"

# Lean tier (DR-0003). Anything else in the lock is a dependency of these.
LEAN = {"mammoth", "markdownify", "pdfminer-six", "pdfplumber", "pypdfium2", "pikepdf", "reportlab",
        "svglib", "pillow", "markdown"}
# Never in the package: AGPL engines (DR-0002) and the heavy optional set the founder left out.
NEVER = {"pymupdf", "pymupdf4llm", "pdfmd", "markitdown", "pptx2md", "openai", "onnxruntime", "magika",
         "numpy", "scipy", "rembg", "torch"}


def norm(name: str) -> str:
    return re.sub(r"[-_.]+", "-", name).lower()


def locked() -> dict[str, str]:
    return {norm(m.group(1)): m.group(2)
            for m in re.finditer(r"^([A-Za-z0-9_.-]+)==([^\s\\]+)", LOCK.read_text(encoding="utf-8"), re.M)}


def test_build_script_is_ascii_and_5_1_compatible():
    text = BUILD.read_text(encoding="utf-8")
    text.encode("ascii")
    assert text.lstrip().startswith("#Requires -Version 5.1")
    for needle in ("??", "?.", "&&", "||", "ForEach-Object -Parallel"):
        assert needle not in text, f"PS7-only syntax: {needle!r}"


def test_build_pins_python_and_checks_the_download_hash():
    text = BUILD.read_text(encoding="utf-8")
    version = re.search(r"^\$PythonVersion = '(\d+)\.(\d+)\.(\d+)'$", text, re.M)
    assert version, "Python version is not pinned to an exact patch"
    assert re.search(r"^\$EmbedSha256 = '[0-9a-f]{64}'$", text, re.M), "embeddable zip hash is not pinned"
    assert "Get-FileHash" in text and "SHA-256 mismatch" in text
    assert "https://www.python.org/ftp/python/$PythonVersion/" in text
    # The lock was compiled for the same minor version the build ships.
    minor = f"{version.group(1)}.{version.group(2)}"
    assert f"--python-version {minor} " in LOCK.read_text(encoding="utf-8").splitlines()[1]
    assert f"--python-version {minor} " in SHIP.read_text(encoding="utf-8")


def test_build_isolates_python_and_installs_only_hashed_wheels():
    text = BUILD.read_text(encoding="utf-8")
    assert "@(\"python$tag.zip\", '.', 'Lib\\site-packages', 'import site')" in text
    for flag in ("'--only-binary=:all:'", "'--no-deps'", "'--require-hashes'", "'--platform', 'win_amd64'",
                 "'--implementation', 'cp'", "'--target', $site"):
        assert flag in text, flag
    assert "$env:PYTHONHOME = $junk; $env:PYTHONPATH = $junk" in text
    assert "sys.flags.isolated" in text
    assert "[int]$MaxMegabytes = 150" in text and "$MaxRelativePath = 180" in text
    assert "THIRD-PARTY-NOTICES.txt" in text and "compileall" in text


def test_lock_is_fully_hashed_lean_and_licence_clean():
    lock = locked()
    assert LEAN <= set(lock), f"missing from lock: {LEAN - set(lock)}"
    assert not (NEVER & set(lock)), f"must not ship: {NEVER & set(lock)}"
    text = LOCK.read_text(encoding="utf-8")
    entries = re.split(r"^(?=[A-Za-z0-9_.-]+==)", text, flags=re.M)[1:]
    assert len(entries) == len(lock)
    for entry in entries:
        assert "--hash=sha256:" in entry, entry.splitlines()[0]
    # Top-level pins in requirements-ship.txt are what the lock holds.
    for m in re.finditer(r"^([A-Za-z0-9_.-]+)==(\S+)", SHIP.read_text(encoding="utf-8"), re.M):
        assert lock.get(norm(m.group(1))) == m.group(2), m.group(0)


def test_publish_builds_the_runtime_by_default():
    text = PUBLISH.read_text(encoding="utf-8")
    assert "[switch]$NoPython" in text and "IncludeVenv" not in text
    assert "if ($NoPython) {" in text
    assert "build-python-runtime.ps1') @runtimeArgs" in text
    assert "if ($LASTEXITCODE -ne 0) { throw \"Python runtime failed" in text
    # Stale bytecode from the repo does not ship.
    assert "-Filter '__pycache__'" in text


def test_installer_keeps_the_generated_licence_list():
    # The runtime build appends the Python package list to the package's notices; a second copy of the repo
    # file in [Files] would overwrite it.
    iss = (ROOT / "installer/NetieSpace.iss").read_text(encoding="utf-8")
    files = iss.split("[Files]", 1)[1].split("\n[", 1)[0]
    sources = [ln for ln in files.splitlines() if ln.startswith("Source:")]
    assert sources and all("THIRD-PARTY-NOTICES" not in ln for ln in sources), sources


def test_package_workflow_smoke_tests_the_bundled_python():
    yml = PACKAGE_YML.read_text(encoding="utf-8")
    assert "actions/setup-python" in yml
    assert "dist\\NetieSpace\\python\\python.exe scripts\\smoke-python-runtime.py dist\\NetieSpace" in yml
    smoke = SMOKE.read_text(encoding="utf-8")
    for case in ("docx-to-md", "text-pdf-to-md", "text-pdf-to-html", "scan-pdf-to-md", "scan-pdf-to-html",
                 "html-to-md", "pptx-to-md", "pdf-protect", "pdf-unlock"):
        assert f'run("{case}"' in smoke, case
    assert 'env["PYTHONHOME"] = str(junk)' in smoke and 'env["PATH"]' in smoke


if __name__ == "__main__":
    for name, fn in list(globals().items()):
        if name.startswith("test_") and callable(fn):
            fn()
            print(f"PASS {name}")
    print("PASS test_python_runtime_build")
