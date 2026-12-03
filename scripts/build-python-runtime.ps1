#Requires -Version 5.1
<#
.SYNOPSIS
  Put a private Python into a package folder: <Dist>\python (DR-0003).
.DESCRIPTION
  1. Downloads the python.org embeddable package pinned below and checks its SHA-256.
  2. Unzips it to <Dist>\python and rewrites python3XX._pth (zip, ., Lib\site-packages, import site).
     A ._pth file puts Python in isolated mode: PYTHONHOME, PYTHONPATH and the user's own
     site-packages are ignored, so nothing on the customer PC can change what runs.
  3. Installs requirements-ship.lock into python\Lib\site-packages: wheels only, no dependency
     resolution, every file checked against its hash. pip runs from a full CPython on the build
     machine (-HostPython); the target tags are given explicitly, so its patch version does not matter.
  4. Precompiles site-packages and <Dist>\tools with the embedded interpreter.
  5. Appends the package list, with each licence from the installed metadata, to
     <Dist>\THIRD-PARTY-NOTICES.txt.
  6. Fails when python\ is larger than -MaxMegabytes, when a path in it is longer than 180
     characters (counted from the package root), or when the packages do not import with junk
     PYTHONHOME / PYTHONPATH set.
  Bumping Python: change $PythonVersion and $EmbedSha256 together. python.org publishes the hash
  in https://www.python.org/api/v2/downloads/release_file/?release=<id> (field sha256_sum).
  Only bugfix releases ship Windows binaries; security-only releases are source-only.
.PARAMETER Dist
  Package folder (dist\NetieSpace). The script owns <Dist>\python and replaces it.
.PARAMETER HostPython
  python.exe with pip, used only to install wheels. Default: $env:pythonLocation (setup-python),
  then python on PATH (the Microsoft Store alias is skipped).
.NOTES
  Exit codes: 0 built, 1 failed. Runs under Windows PowerShell 5.1 and pwsh. ASCII only.
#>
param(
    [Parameter(Mandatory)]
    [string]$Dist,
    [string]$HostPython,
    [ValidateRange(50, 400)]
    [int]$MaxMegabytes = 150
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$PythonVersion = '3.14.10'
$EmbedSha256 = '90905e64a840557d8c1bc4f5b74db3d7ee85e3ffb217611cac1c7813acea4159'
$MaxRelativePath = 180

$root = Split-Path $PSScriptRoot -Parent
$lock = Join-Path $root 'requirements-ship.lock'
$parts = $PythonVersion.Split('.')
$minor = $parts[0] + '.' + $parts[1]
$tag = $parts[0] + $parts[1]
$zipName = "python-$PythonVersion-embed-amd64.zip"
$url = "https://www.python.org/ftp/python/$PythonVersion/$zipName"

function Resolve-HostPython {
    if ($HostPython) { return $HostPython }
    if ($env:pythonLocation) {
        $candidate = Join-Path $env:pythonLocation 'python.exe'
        if (Test-Path -LiteralPath $candidate) { return $candidate }
    }
    foreach ($cmd in @(Get-Command python.exe -All -ErrorAction SilentlyContinue)) {
        if ($cmd.Source -notmatch '\\WindowsApps\\') { return $cmd.Source }
    }
    throw 'No Python with pip found for installing wheels. Pass -HostPython <python.exe>.'
}

function Get-Embed {
    $cacheDir = Join-Path ([System.IO.Path]::GetTempPath()) 'netie-python-embed'
    New-Item -ItemType Directory -Path $cacheDir -Force | Out-Null
    $zip = Join-Path $cacheDir $zipName
    if (Test-Path -LiteralPath $zip) {
        if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -eq $EmbedSha256) {
            Write-Host "[OK] $zipName from cache, SHA-256 matches"
            return $zip
        }
        Remove-Item -LiteralPath $zip -Force
    }
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    $partial = "$zip.partial"
    for ($attempt = 1; $attempt -le 3; $attempt++) {
        try {
            Invoke-WebRequest -Uri $url -OutFile $partial -UseBasicParsing
            break
        } catch {
            if ($attempt -eq 3) { throw "Download of $url failed: $($_.Exception.Message)" }
            Write-Host "[WARN] download attempt $attempt failed: $($_.Exception.Message)"
            Start-Sleep -Seconds 3
        }
    }
    $hash = (Get-FileHash -LiteralPath $partial -Algorithm SHA256).Hash
    if ($hash -ne $EmbedSha256) {
        Remove-Item -LiteralPath $partial -Force
        throw "SHA-256 mismatch for $zipName`: got $hash, pinned $EmbedSha256"
    }
    Move-Item -LiteralPath $partial -Destination $zip -Force
    Write-Host "[OK] Downloaded $zipName, SHA-256 matches"
    return $zip
}

# The licence list is written by the embedded interpreter itself, from the metadata pip installed.
$noticeCode = @'
import importlib.metadata as md
import sys
from pathlib import Path

notice, version, marker = Path(sys.argv[1]), sys.argv[2], sys.argv[3]
LICENCE_NAMES = ("LICENSE", "LICENCE", "COPYING", "NOTICE", "AUTHORS")


def licence(meta) -> str:
    expr = (meta.get("License-Expression") or "").strip()
    if expr:
        return expr
    text = (meta.get("License") or "").strip().splitlines()
    if text and len(text[0]) <= 60:
        return text[0]
    classifiers = [c.split("::")[-1].strip() for c in (meta.get_all("Classifier") or []) if c.startswith("License ::")]
    return "; ".join(classifiers) or "see the licence file"


def home(meta) -> str:
    for value in meta.get_all("Project-URL") or []:
        label, _, link = value.partition(",")
        if label.strip().lower() in {"homepage", "home", "source", "source code", "repository", "code"}:
            return link.strip()
    return (meta.get("Home-page") or "").strip()


rows = []
for dist in sorted(md.distributions(), key=lambda d: d.metadata["Name"].lower()):
    meta = dist.metadata
    files = sorted({str(f).replace("/", "\\") for f in (dist.files or [])
                    if "licenses" in f.parts or f.name.upper().startswith(LICENCE_NAMES)})
    rows.append((f"{meta['Name']} {meta['Version']}", licence(meta), home(meta), files))

lines = [marker, f"Python {version} (python.org embeddable package)   PSF-2.0",
         "    https://www.python.org/   licence text: python\\LICENSE.txt", ""]
for name, lic, url, files in rows:
    lines.append(f"  {name:<44}{lic}")
    if url:
        lines.append(f"      {url}")
    for f in files:
        lines.append(f"      python\\Lib\\site-packages\\{f}")
lines.append(f"\n{len(rows)} packages. Every licence above is the one the package declares in its metadata.")

old = notice.read_text(encoding="utf-8") if notice.exists() else ""
head = old.split(marker)[0].rstrip("\n")
notice.write_text((head + "\n\n" if head else "") + "\n".join(lines) + "\n", encoding="utf-8")
print(len(rows))
'@

$importCheck = "import sys, mammoth, markdownify, pdfminer.high_level, pdfplumber, pypdfium2, pikepdf, reportlab.pdfgen.canvas, svglib.svglib, PIL.Image, markdown, lxml.etree; " +
    "bad = [p for p in sys.path if 'netie-junk' in p]; " +
    "assert not bad, bad; assert sys.flags.isolated, 'not isolated'; " +
    "print(sys.version.split()[0])"

try {
    if (-not (Test-Path -LiteralPath $Dist -PathType Container)) { throw "Dist folder not found: $Dist" }
    if (-not (Test-Path -LiteralPath $lock)) { throw "requirements-ship.lock is missing: $lock" }
    $Dist = (Resolve-Path -LiteralPath $Dist).Path.TrimEnd('\')
    $py = Join-Path $Dist 'python'
    $pyExe = Join-Path $py 'python.exe'
    $site = Join-Path $py 'Lib\site-packages'
    $hostPy = Resolve-HostPython
    Write-Host "=== Python $PythonVersion runtime -> $py (pip from $hostPy) ==="

    # 1-2. Embeddable package and its path file.
    $zip = Get-Embed
    if (Test-Path -LiteralPath $py) { Remove-Item -LiteralPath $py -Recurse -Force }
    Expand-Archive -LiteralPath $zip -DestinationPath $py -Force
    $pth = Join-Path $py "python$tag._pth"
    if (-not (Test-Path -LiteralPath $pth)) { throw "python$tag._pth not in $zipName" }
    Set-Content -LiteralPath $pth -Encoding ASCII -Value @("python$tag.zip", '.', 'Lib\site-packages', 'import site')
    New-Item -ItemType Directory -Path $site -Force | Out-Null

    # 3. Locked wheels. --no-compile: step 4 compiles with the embedded interpreter instead.
    $pipArgs = @('-m', 'pip', 'install', '--only-binary=:all:', '--no-deps', '--require-hashes',
        '-r', $lock, '--target', $site, '--platform', 'win_amd64', '--python-version', $minor,
        '--implementation', 'cp', '--no-compile', '--disable-pip-version-check', '--no-warn-script-location', '-q')
    & $hostPy @pipArgs
    if ($LASTEXITCODE -ne 0) { throw "pip install exited with code $LASTEXITCODE" }
    # Console-script launchers point at the build machine's Python; the app never uses them.
    $bin = Join-Path $site 'bin'
    if (Test-Path -LiteralPath $bin) { Remove-Item -LiteralPath $bin -Recurse -Force }
    $count = @(Get-ChildItem -LiteralPath $site -Directory -Filter '*.dist-info').Count
    Write-Host "[OK] Installed $count packages from requirements-ship.lock"

    # 4. Bytecode, so the first conversion does not compile. Stale tools\__pycache__ goes first.
    $toolsDir = Join-Path $Dist 'tools'
    $targets = @($site)
    if (Test-Path -LiteralPath $toolsDir) {
        Get-ChildItem -LiteralPath $toolsDir -Recurse -Directory -Filter '__pycache__' -Force |
            Remove-Item -Recurse -Force
        $targets += $toolsDir
    }
    & $pyExe -m compileall -q -j 0 @targets | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "compileall exited with code $LASTEXITCODE" }
    Write-Host '[OK] Precompiled site-packages and tools'

    # 5. Licences.
    $notice = Join-Path $Dist 'THIRD-PARTY-NOTICES.txt'
    $marker = '[Package list generated by scripts/build-python-runtime.ps1]'
    $listed = $noticeCode | & $pyExe - $notice $PythonVersion $marker
    if ($LASTEXITCODE -ne 0) { throw "writing the licence list failed (exit $LASTEXITCODE)" }
    Write-Host "[OK] $listed packages listed in THIRD-PARTY-NOTICES.txt"

    # 6. Limits and isolation.
    $files = @(Get-ChildItem -LiteralPath $py -Recurse -File -Force)
    $bytes = ($files | Measure-Object -Property Length -Sum).Sum
    $mb = [math]::Round($bytes / 1MB, 1)
    if ($bytes -gt ($MaxMegabytes * 1MB)) { throw "python\ is $mb MB, over the $MaxMegabytes MB limit" }
    $long = @($files | Where-Object { ($_.FullName.Length - $Dist.Length - 1) -gt $MaxRelativePath })
    if ($long.Count -gt 0) {
        foreach ($f in $long | Select-Object -First 5) { Write-Host "LONG $($f.FullName.Substring($Dist.Length + 1))" }
        throw "$($long.Count) paths are longer than $MaxRelativePath characters from the package root"
    }

    $junk = Join-Path ([System.IO.Path]::GetTempPath()) ('netie-junk-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $junk -Force | Out-Null
    $savedHome = $env:PYTHONHOME; $savedPath = $env:PYTHONPATH
    try {
        $env:PYTHONHOME = $junk; $env:PYTHONPATH = $junk
        $seen = & $pyExe -c $importCheck
        $code = $LASTEXITCODE
    } finally {
        $env:PYTHONHOME = $savedHome; $env:PYTHONPATH = $savedPath
        Remove-Item -LiteralPath $junk -Recurse -Force -ErrorAction SilentlyContinue
    }
    if ($code -ne 0) { throw "the bundled packages do not import (exit $code)" }
    if ("$seen".Trim() -ne $PythonVersion) { throw "python.exe reports '$seen', expected $PythonVersion" }

    Write-Host "[OK] Python $PythonVersion, $count packages, $($files.Count) files, $mb MB; imports pass with junk PYTHONHOME / PYTHONPATH"
    exit 0
} catch {
    Write-Host "FAILED: $($_.Exception.Message)"
    exit 1
}
